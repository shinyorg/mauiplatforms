using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// One MAUI drag and drop gesture inside the page: started by a view's <see cref="DragGestureRecognizer"/> (maui-web.js
/// shows a translucent copy of the view under the pointer), it raises DragOver / DragLeave on the
/// <see cref="DropGestureRecognizer"/>s of the view under the pointer (the nearest ancestor that allows drops), Drop on
/// release, and DropCompleted on the source.
/// </summary>
internal sealed class WebDragSession
{
	readonly DragGestureRecognizer _drag;
	readonly DataPackage _data;
	View? _target;

	WebDragSession(DragGestureRecognizer drag, DataPackage data)
	{
		_drag = drag;
		_data = data;
	}

	/// <summary>Raises DragStarting and, unless the app cancels it, starts the drag. Null when canceled.</summary>
	public static WebDragSession? Start(View source, DragGestureRecognizer drag, Point client)
	{
		if (!drag.CanDrag || !source.IsEnabled)
			return null;
		var args = drag.SendDragStarting(source, WebGesturePositions.From(client), null);
		return args.Cancel ? null : new WebDragSession(drag, args.Data);
	}

	public void Move(Point client)
	{
		var target = WebDropTargets.At(client);
		if (target != _target && _target is not null)
			WebDropTargets.Each(_target, drop => drop.SendDragLeave(NewDragEventArgs(_data, WebGesturePositions.From(client), null)));
		_target = target;
		if (target is not null)
			WebDropTargets.Each(target, drop => drop.SendDragOver(NewDragEventArgs(_data, WebGesturePositions.From(client), null)));
	}

	public async void Complete(Point client)
	{
		var target = WebDropTargets.At(client);
		try
		{
			if (target is not null)
			{
				var over = NewDragEventArgs(_data, WebGesturePositions.From(client), null);
				WebDropTargets.Each(target, drop => drop.SendDragOver(over));
				if (over.AcceptedOperation != DataPackageOperation.None)
				{
					foreach (var drop in WebDropTargets.Recognizers(target).ToList())
						await drop.SendDrop(NewDropEventArgs(_data.View, WebGesturePositions.From(client), null));
				}
			}
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-web] Drop failed: {ex}");
		}
		finally
		{
			_drag.SendDropCompleted(new DropCompletedEventArgs());
		}
	}

	public void Cancel()
	{
		if (_target is not null)
			WebDropTargets.Each(_target, drop => drop.SendDragLeave(new DragEventArgs(_data)));
		_target = null;
		_drag.SendDropCompleted(new DropCompletedEventArgs());
	}

	// MAUI's position-carrying constructors are internal; UnsafeAccessor binds them at compile time (no reflection).
	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	internal static extern DragEventArgs NewDragEventArgs(DataPackage data, Func<IElement?, Point?>? getPosition, PlatformDragEventArgs? platformArgs);

	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	internal static extern DropEventArgs NewDropEventArgs(DataPackageView? view, Func<IElement?, Point?>? getPosition, PlatformDropEventArgs? platformArgs);
}

/// <summary>The views with a <see cref="DropGestureRecognizer"/>, by the id their element carries in the DOM.</summary>
internal static class WebDropTargets
{
	static readonly Dictionary<int, View> Targets = new();
	static int _nextId = 1;

	public static int Register(View view, WebElement element)
	{
		var id = _nextId++;
		Targets[id] = view;
		Dom.SetDropTarget(element.Js, id);
		return id;
	}

	public static void Unregister(int id, WebElement element)
	{
		Targets.Remove(id);
		Dom.SetDropTarget(element.Js, 0);
	}

	/// <summary>The nearest view under the point (or an ancestor of it) whose DropGestureRecognizer allows drops.</summary>
	public static View? At(Point client)
		=> Dom.DropTargetsAt(client.X, client.Y)
			.Select(id => Targets.GetValueOrDefault(id))
			.FirstOrDefault(view => view is not null && view.IsEnabled && Recognizers(view).Any());

	public static IEnumerable<DropGestureRecognizer> Recognizers(View view)
		=> view.GestureRecognizers.OfType<DropGestureRecognizer>().Where(d => d.AllowDrop);

	public static void Each(View view, Action<DropGestureRecognizer> action)
	{
		foreach (var drop in Recognizers(view).ToList())
			action(drop);
	}
}

/// <summary>
/// Data dragged onto a view from outside the page: a file from the desktop, or text or a link from another app.
/// The drop's <see cref="DataPackageView"/> has the text in <see cref="DataPackageView.GetTextAsync"/> and the files
/// in its properties under <see cref="WebDroppedFile.PropertyKey"/>.
/// </summary>
internal sealed class WebExternalDrop
{
	readonly View _view;
	DataPackage? _over;

	public WebExternalDrop(View view) => _view = view;

	public bool OnEvent(int kind, double x, double y)
	{
		var client = new Point(x, y);
		switch (kind)
		{
			case 1:
				if (!_view.IsEnabled || !WebDropTargets.Recognizers(_view).Any())
					return false;
				_over ??= new DataPackage();
				var over = WebDragSession.NewDragEventArgs(_over, WebGesturePositions.From(client), null);
				WebDropTargets.Each(_view, drop => drop.SendDragOver(over));
				return over.AcceptedOperation != DataPackageOperation.None;
			case 2:
				if (_over is { } left)
					WebDropTargets.Each(_view, drop => drop.SendDragLeave(new DragEventArgs(left)));
				_over = null;
				return false;
			case 3:
				_over = null;
				Drop(client);
				return true;
		}
		return false;
	}

	async void Drop(Point client)
	{
		try
		{
			var json = Dom.TakeExternalDrop();
			var dropped = json is null ? null : WebDropPayload.Parse(json);
			var data = new DataPackage();
			if (dropped?.Text is { } text)
				data.Text = text;
			var files = dropped?.Files.Select(f => new WebDroppedFile(f.Id, f.Name ?? "", f.Type, f.Size)).ToList() ?? [];
			if (files.Count > 0)
				data.Properties[WebDroppedFile.PropertyKey] = files;
			foreach (var drop in WebDropTargets.Recognizers(_view).ToList())
				await drop.SendDrop(WebDragSession.NewDropEventArgs(data.View, WebGesturePositions.From(client), null));
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-web] Drop failed: {ex}");
		}
	}
}

/// <summary>
/// A file dropped onto a view with a <see cref="DropGestureRecognizer"/> from outside the page. The drop's
/// <c>e.Data.Properties[WebDroppedFile.PropertyKey]</c> holds an <see cref="IReadOnlyList{T}"/> of them. A browser
/// gives a dropped file no path: read it with <see cref="OpenReadAsync"/>.
/// </summary>
public sealed class WebDroppedFile
{
	/// <summary>The key of the dropped files in a drop's <see cref="DataPackageView.Properties"/>.</summary>
	public const string PropertyKey = "Files";

	readonly int _id;

	internal WebDroppedFile(int id, string name, string? contentType, long size)
	{
		_id = id;
		FileName = name;
		ContentType = contentType;
		Size = size;
	}

	/// <summary>The file's name, without a path.</summary>
	public string FileName { get; }

	/// <summary>The MIME type the browser gave the file, when it knows one.</summary>
	public string? ContentType { get; }

	/// <summary>The size in bytes.</summary>
	public long Size { get; }

	/// <summary>
	/// Always null: a browser gives a dropped file no path. It is here so app code reads a dropped file the same way on
	/// every platform (the drawn backends' dropped files have a path when the file is on disk).
	/// </summary>
	public string? FullPath => null;

	/// <summary>Reads the whole file.</summary>
	public async Task<Stream> OpenReadAsync()
	{
		var length = await Dom.ReadDroppedFile(_id);
		var bytes = new byte[length];
		Dom.CopyDroppedFile(_id, bytes);
		return new MemoryStream(bytes, writable: false);
	}

	/// <summary>Lets the page forget the file; it can't be read afterwards.</summary>
	public void Release() => Dom.ReleaseDroppedFile(_id);

	public override string ToString() => FileName;
}

/// <summary>What maui-web.js reads from an external drop: <c>{ text, files: [{ id, name, type, size }] }</c>, parsed with
/// JsonDocument (System.Text.Json's generated contexts carry reflection metadata).</summary>
internal sealed class WebDropPayload
{
	public string? Text { get; init; }

	public List<WebDropFilePayload> Files { get; } = [];

	public static WebDropPayload Parse(string json)
	{
		using var document = JsonDocument.Parse(json);
		var root = document.RootElement;
		var payload = new WebDropPayload
		{
			Text = root.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null,
		};
		if (root.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
		{
			payload.Files.AddRange(files.EnumerateArray()
				.Where(file => file.ValueKind == JsonValueKind.Object)
				.Select(file => new WebDropFilePayload(
					file.TryGetProperty("id", out var id) && id.TryGetInt32(out var number) ? number : 0,
					String(file, "name"),
					String(file, "type"),
					file.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0)));
		}
		return payload;
	}

	static string? String(JsonElement element, string name)
		=> element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

internal sealed record WebDropFilePayload(int Id, string? Name, string? Type, long Size);

/// <summary>GetPosition for MAUI gesture event args: null means the window (the viewport); a view means that view's coordinates.</summary>
internal static class WebGesturePositions
{
	public static Func<IElement?, Point?> From(Point client) => relativeTo => relativeTo switch
	{
		null => client,
		_ when relativeTo.Handler?.PlatformView is WebElement element => Relative(element, client),
		_ => null,
	};

	static Point Relative(WebElement element, Point client)
	{
		var rect = Dom.ElementRect(element.Js);
		return new Point(client.X - rect[0], client.Y - rect[1]);
	}
}
