using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Shiny.Maui.Controls.Desktop.FileDrop;
using Shiny.Maui.Controls.Impeller.Web.Interop;

namespace Shiny.Maui.Controls.Impeller.Web;

/// <summary>
/// <see cref="IFileDropService"/> for the browser: files dragged from the desktop onto any part of the
/// page. The package's own service is built on per-platform drop targets and reports itself unsupported
/// in a browser; this one listens to the document's drag events instead and applies the same
/// <see cref="FileDropOptions"/> filtering, events and <see cref="IFileDropDelegate"/> hand-off.
/// </summary>
/// <remarks>
/// A browser only names the files on drop, so DragEnter and DragOver carry no files (the copy cursor is
/// shown and the drop is filtered when it lands, as on Mac Catalyst). Dropped files have no
/// <see cref="DroppedFile.FullPath"/>; their bytes come from <see cref="DroppedFile.OpenReadAsync"/>.
/// </remarks>
public sealed class ImpellerWebFileDropService : IFileDropService
{
	readonly IFileDropDelegate? handler;
	readonly ILogger<ImpellerWebFileDropService>? logger;
	bool listening;

	public ImpellerWebFileDropService(FileDropOptions options, IFileDropDelegate? handler = null, ILogger<ImpellerWebFileDropService>? logger = null)
	{
		Options = options;
		this.handler = handler;
		this.logger = logger;
		if (options.AutoAttachWindows)
			_ = StartAsync();
	}

	public bool IsSupported => OperatingSystem.IsBrowser();

	public bool IsEnabled { get; set; } = true;

	public FileDropOptions Options { get; }

	public event EventHandler<FileDragEventArgs>? DragEnter;
	public event EventHandler<FileDragEventArgs>? DragOver;
	public event EventHandler<FileDragEventArgs>? DragLeave;
	public event EventHandler<FileDropEventArgs>? Dropped;

	/// <summary>A browser page is one drop surface, so every window shares the document listener.</summary>
	public IDisposable AttachTo(Window window)
	{
		_ = StartAsync();
		return new Detach(this);
	}

	async Task StartAsync()
	{
		if (listening || !OperatingSystem.IsBrowser())
			return;
		listening = true;
		try
		{
			await ControlsJs.EnsureLoadedAsync();
			ControlsJs.ListenDrop(OnDrag, () => IsEnabled);
		}
		catch (Exception ex)
		{
			listening = false;
			logger?.LogError(ex, "Listening for file drops failed");
		}
	}

	void Stop()
	{
		if (!listening)
			return;
		listening = false;
		ControlsJs.StopDrop();
	}

	static Window? ActiveWindow => Application.Current?.Windows.LastOrDefault();

	void OnDrag(string kind, double x, double y)
	{
		if (!IsEnabled)
			return;

		var window = ActiveWindow;
		var position = new Point(x, y);
		switch (kind)
		{
			case "enter":
				Raise(DragEnter, position, window);
				break;
			case "over":
				Raise(DragOver, position, window);
				break;
			case "leave":
				Raise(DragLeave, Point.Zero, window);
				break;
			case "drop":
				OnDrop(Parse(ControlsJs.TakeDroppedFiles()), position, window);
				break;
		}
	}

	void Raise(EventHandler<FileDragEventArgs>? handler, Point position, Window? window)
	{
		try
		{
			handler?.Invoke(this, Access.NewDragArgs([], 0, position, window));
		}
		catch (Exception ex)
		{
			logger?.LogError(ex, "A file drag handler threw");
		}
	}

	void OnDrop(IReadOnlyList<DroppedFile> files, Point position, Window? window)
	{
		var accepted = new List<DroppedFile>();
		var rejected = 0;
		foreach (var file in files)
		{
			if (!Access.Accepts(Options, file) || (Options.MaxFiles > 0 && accepted.Count >= Options.MaxFiles))
				rejected++;
			else
				accepted.Add(file);
		}

		if (accepted.Count == 0)
		{
			// A refused drop still ends the drag; an overlay bound to it must come down.
			DragLeave?.Invoke(this, Access.NewDragArgs([], rejected, position, window));
			return;
		}

		var args = Access.NewDropArgs(accepted, rejected, position, window);
		_ = DeliverAsync(args);
	}

	async Task DeliverAsync(FileDropEventArgs args)
	{
		try
		{
			if (handler is not null)
			{
				var context = new FileDropContext(args);
				await handler.OnFilesDropped(context);
				if (context.Handled)
					return;
			}
			Dropped?.Invoke(this, args);
		}
		catch (Exception ex)
		{
			logger?.LogError(ex, "A file drop handler threw");
		}
	}

	static List<DroppedFile> Parse(string json)
	{
		var files = new List<DroppedFile>();
		using var doc = JsonDocument.Parse(json);
		foreach (var entry in doc.RootElement.EnumerateArray())
		{
			var id = entry.GetProperty("id").GetInt32();
			files.Add(Access.NewDroppedFile(
				entry.GetProperty("name").GetString() ?? "file",
				null,
				entry.GetProperty("size").GetInt64(),
				async _ => new MemoryStream(await ControlsJs.ReadFileBytes(id), writable: false)));
		}
		return files;
	}

	sealed class Detach(ImpellerWebFileDropService owner) : IDisposable
	{
		public void Dispose() => owner.Stop();
	}

	/// <summary>The package's internal constructors and filter, reached the trim-safe way.</summary>
	static class Access
	{
		[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
		public static extern DroppedFile NewDroppedFile(string fileName, string? fullPath, long length, Func<CancellationToken, Task<Stream>> open);

		[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
		public static extern FileDragEventArgs NewDragArgs(IReadOnlyList<DroppedFile> files, int rejectedCount, Point position, Window? window);

		[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
		public static extern FileDropEventArgs NewDropArgs(IReadOnlyList<DroppedFile> files, int rejectedCount, Point position, Window? window);

		[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Accepts")]
		public static extern bool Accepts(FileDropOptions options, DroppedFile file);
	}
}
