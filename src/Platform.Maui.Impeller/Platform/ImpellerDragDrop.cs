using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// One MAUI drag and drop gesture inside a window: started by a view's <see cref="DragGestureRecognizer"/>, it shows a
/// translucent snapshot of the source under the pointer, raises DragOver / DragLeave on the
/// <see cref="DropGestureRecognizer"/> of the view under the pointer (the nearest ancestor that allows drops), Drop on
/// release, and DropCompleted on the source.
/// </summary>
internal sealed class ImpellerDragSession
{
	readonly View _source;
	readonly DragGestureRecognizer _drag;
	readonly DataPackage _data;
	readonly ImpellerRoot _root;
	readonly ImpellerDragPreview _preview;
	View? _target;

	ImpellerDragSession(View source, DragGestureRecognizer drag, DataPackage data, ImpellerRoot root, ImpellerDragPreview preview)
	{
		_source = source;
		_drag = drag;
		_data = data;
		_root = root;
		_preview = preview;
	}

	/// <summary>Raises DragStarting and, unless the app cancels it, starts the drag. Null when canceled.</summary>
	public static ImpellerDragSession? Start(View source, ImpellerView node, DragGestureRecognizer drag, Point window, Point grabOffset)
	{
		if (node.Root is not { } root)
			return null;
		var args = drag.SendDragStarting(source, ImpellerGesturePositions.From(window), null);
		if (args.Cancel)
			return null;
		var preview = new ImpellerDragPreview(node.RecordPicture(), new Size(node.Width, node.Height), grabOffset);
		root.ShowOverlay(preview);
		var session = new ImpellerDragSession(source, drag, args.Data, root, preview);
		session.Move(window);
		return session;
	}

	public void Move(Point window)
	{
		_preview.MoveTo(window);
		var target = DropTargetAt(window);
		if (target != _target && _target is not null)
			Each(_target, drop => drop.SendDragLeave(NewDragEventArgs(_data, ImpellerGesturePositions.From(window), null)));
		_target = target;
		if (target is not null)
			Each(target, drop => drop.SendDragOver(NewDragEventArgs(_data, ImpellerGesturePositions.From(window), null)));
	}

	public async void Complete(Point window)
	{
		_root.HideOverlay(_preview);
		var target = DropTargetAt(window);
		try
		{
			if (target is not null)
			{
				var over = NewDragEventArgs(_data, ImpellerGesturePositions.From(window), null);
				Each(target, drop => drop.SendDragOver(over));
				if (over.AcceptedOperation != DataPackageOperation.None)
				{
					foreach (var drop in DropRecognizers(target))
						await drop.SendDrop(NewDropEventArgs(_data.View, ImpellerGesturePositions.From(window), null));
				}
			}
		}
		finally
		{
			_drag.SendDropCompleted(new DropCompletedEventArgs());
		}
	}

	public void Cancel()
	{
		_root.HideOverlay(_preview);
		if (_target is not null)
			Each(_target, drop => drop.SendDragLeave(new DragEventArgs(_data)));
		_drag.SendDropCompleted(new DropCompletedEventArgs());
	}

	/// <summary>The nearest view under the pointer (or an ancestor of it) whose DropGestureRecognizer allows drops.</summary>
	View? DropTargetAt(Point window)
	{
		for (var node = _root.HitTestWindow(window); node is not null; node = node.Parent)
		{
			if (node.VirtualView is View view && DropRecognizers(view).Any())
				return view;
		}
		return null;
	}

	static IEnumerable<DropGestureRecognizer> DropRecognizers(View view)
		=> view.GestureRecognizers.OfType<DropGestureRecognizer>().Where(d => d.AllowDrop);

	static void Each(View view, Action<DropGestureRecognizer> action)
	{
		foreach (var drop in DropRecognizers(view).ToList())
			action(drop);
	}

	// MAUI's position-carrying constructors are internal; UnsafeAccessor binds them at compile time (no reflection).
	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	static extern DragEventArgs NewDragEventArgs(DataPackage data, Func<IElement?, Point?>? getPosition, PlatformDragEventArgs? platformArgs);

	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	static extern DropEventArgs NewDropEventArgs(DataPackageView? view, Func<IElement?, Point?>? getPosition, PlatformDropEventArgs? platformArgs);
}

/// <summary>The dragged view's snapshot, under the pointer where it was grabbed, above everything and transparent to input.</summary>
internal sealed class ImpellerDragPreview : ImpellerOverlay
{
	readonly RenderPicture _picture;
	readonly Size _size;
	readonly Point _grab;
	Point _at;

	public ImpellerDragPreview(RenderPicture picture, Size size, Point grab)
	{
		_picture = picture;
		_size = size;
		_grab = grab;
		InputTransparent = true;
	}

	public override bool IsModal => false;

	public override ImpellerView? HitTest(Point point) => null;

	public override void Layout(Size windowSize) => Frame = new Rect(0, 0, windowSize.Width, windowSize.Height);

	public void MoveTo(Point window)
	{
		_at = window;
		Invalidate();
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var x = (float)(_at.X - _grab.X);
		var y = (float)(_at.Y - _grab.Y);
		var shadow = new RenderPaint { IsAntialias = true, ImageFilter = RenderImageFilter.CreateDropShadowOnly(0, 6, 12, 12, new RenderColor(0, 0, 0, 0x50)) };
		canvas.DrawRect(x, y, (float)_size.Width, (float)_size.Height, shadow);
		var paint = new RenderPaint { Color = RenderColors.Black.WithAlpha(0xC8) };
		canvas.Save();
		canvas.Translate(x, y);
		canvas.DrawPicture(_picture, paint);
		canvas.Restore();
	}

	protected override void OnDetached()
	{
		_picture.Dispose();
		base.OnDetached();
	}
}

/// <summary>GetPosition for MAUI gesture event args: null means the window; a view means that view's coordinates.</summary>
internal static class ImpellerGesturePositions
{
	public static Func<IElement?, Point?> From(Point window) => relativeTo => relativeTo switch
	{
		null => window,
		_ when relativeTo.Handler?.PlatformView is ImpellerView node => node.FromRoot(window),
		_ => null,
	};
}

/// <summary>
/// A file dragged onto a view with a <see cref="DropGestureRecognizer"/> from outside the app: from Finder, Explorer, a
/// Linux file manager, the Files app, another app, or the browser's desktop. The drop's
/// <c>e.Data.Properties[ImpellerDroppedFile.PropertyKey]</c> holds an <see cref="IReadOnlyList{T}"/> of them, the same key
/// and shape MAUI Web's <c>WebDroppedFile</c> uses. <see cref="FullPath"/> is there when the file is on disk; a browser
/// or another app's content gives none, so read it with <see cref="OpenReadAsync"/>.
/// </summary>
public sealed class ImpellerDroppedFile
{
	/// <summary>The key of the dropped files in a drop's <see cref="DataPackageView.Properties"/>.</summary>
	public const string PropertyKey = "Files";

	readonly Func<Task<Stream>> _open;

	/// <summary>A file the window host was given. <paramref name="open"/> reads it; it may be called more than once.</summary>
	public ImpellerDroppedFile(string fileName, string? contentType, long size, string? fullPath, Func<Task<Stream>> open)
	{
		FileName = fileName;
		ContentType = contentType;
		Size = size;
		FullPath = fullPath;
		_open = open;
	}

	/// <summary>A file on disk.</summary>
	public static ImpellerDroppedFile FromPath(string path, string? contentType = null)
	{
		var info = new FileInfo(path);
		return new ImpellerDroppedFile(info.Name, contentType, info.Exists ? info.Length : 0, info.FullName, () => Task.FromResult<Stream>(File.OpenRead(path)));
	}

	/// <summary>The file's name, without a path.</summary>
	public string FileName { get; }

	/// <summary>The MIME type the platform gave the file, when it knows one.</summary>
	public string? ContentType { get; }

	/// <summary>The size in bytes, or 0 when the platform doesn't say.</summary>
	public long Size { get; }

	/// <summary>Where the file is on disk, when it is on disk.</summary>
	public string? FullPath { get; }

	/// <summary>Reads the whole file.</summary>
	public Task<Stream> OpenReadAsync() => _open();

	public override string ToString() => FileName;
}

/// <summary>
/// One drag from outside the app over a window, driven by its window host from the platform's drag events. While it
/// moves, DragOver / DragLeave go to the <see cref="DropGestureRecognizer"/> of the view under the pointer (the nearest
/// ancestor that allows drops), as for a drag inside the app; the operation that view accepts is what the host shows
/// the platform (the cursor's badge). On release, Drop gets the text and files, which some platforms only hand over then.
/// </summary>
public sealed class ImpellerExternalDrag
{
	readonly ImpellerRoot _root;
	readonly DataPackage _over;
	View? _target;
	DataPackageOperation _accepted;

	/// <summary>
	/// Starts a drag the platform says has entered the window. What is known of it so far (file names, text) goes in
	/// <paramref name="text"/> and <paramref name="files"/>, so a drop target can decide whether to accept; either may
	/// be empty when the platform only tells on drop.
	/// </summary>
	public ImpellerExternalDrag(ImpellerRoot root, string? text = null, IReadOnlyList<ImpellerDroppedFile>? files = null)
	{
		_root = root;
		_over = Package(text, files);
	}

	/// <summary>The pointer moved to <paramref name="window"/> (window coordinates): what the view there accepts.</summary>
	public DataPackageOperation Over(Point window)
	{
		var target = DropTargetAt(window);
		if (target != _target && _target is not null)
			Each(_target, drop => drop.SendDragLeave(new DragEventArgs(_over)));
		_target = target;
		_accepted = DataPackageOperation.None;
		if (target is not null)
		{
			var args = NewDragEventArgs(_over, ImpellerGesturePositions.From(window), null);
			Each(target, drop => drop.SendDragOver(args));
			_accepted = args.AcceptedOperation;
		}
		return _accepted;
	}

	/// <summary>The drag left the window, or the platform canceled it.</summary>
	public void Leave()
	{
		if (_target is not null)
			Each(_target, drop => drop.SendDragLeave(new DragEventArgs(_over)));
		_target = null;
		_accepted = DataPackageOperation.None;
	}

	/// <summary>
	/// Released at <paramref name="window"/>. The text and files are those the platform handed over on release, or, when
	/// null, those known when the drag entered. False when no view there accepted it.
	/// </summary>
	public async Task<bool> Drop(Point window, string? text = null, IReadOnlyList<ImpellerDroppedFile>? files = null)
	{
		var accepted = Over(window);
		var target = _target;
		_target = null;
		if (target is null || accepted == DataPackageOperation.None)
		{
			if (target is not null)
				Each(target, drop => drop.SendDragLeave(new DragEventArgs(_over)));
			return false;
		}

		var data = text is null && files is null ? _over : Package(text, files);
		foreach (var drop in DropRecognizers(target).ToList())
			await drop.SendDrop(NewDropEventArgs(data.View, ImpellerGesturePositions.From(window), null));
		return true;
	}

	static DataPackage Package(string? text, IReadOnlyList<ImpellerDroppedFile>? files)
	{
		var data = new DataPackage();
		if (text is not null)
			data.Text = text;
		if (files is { Count: > 0 })
			data.Properties[ImpellerDroppedFile.PropertyKey] = files;
		return data;
	}

	View? DropTargetAt(Point window)
	{
		for (var node = _root.HitTestWindow(window); node is not null; node = node.Parent)
		{
			if (node.VirtualView is View view && DropRecognizers(view).Any())
				return view;
		}
		return null;
	}

	static IEnumerable<DropGestureRecognizer> DropRecognizers(View view)
		=> view.GestureRecognizers.OfType<DropGestureRecognizer>().Where(d => d.AllowDrop);

	static void Each(View view, Action<DropGestureRecognizer> action)
	{
		foreach (var drop in DropRecognizers(view).ToList())
			action(drop);
	}

	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	static extern DragEventArgs NewDragEventArgs(DataPackage data, Func<IElement?, Point?>? getPosition, PlatformDragEventArgs? platformArgs);

	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	static extern DropEventArgs NewDropEventArgs(DataPackageView? view, Func<IElement?, Point?>? getPosition, PlatformDropEventArgs? platformArgs);
}
