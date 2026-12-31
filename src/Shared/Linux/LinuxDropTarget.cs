// Compiled into each drawn backend's Linux host (Skia, Impeller, Maui.Graphics) as an internal type.
using System.Runtime.InteropServices;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.LinuxHost;

/// <summary>
/// What a window host does with a drag from outside the app (a file manager, a browser, another app). Points are the
/// drawing surface's, the same as its pointer input.
/// </summary>
interface ILinuxDropSink
{
	/// <summary>A drag entered the surface. GTK hands over its data only on release.</summary>
	void DragEnter();

	/// <summary>The drag is over <paramref name="x"/>, <paramref name="y"/>: what the view there accepts.</summary>
	DataPackageOperation DragOver(double x, double y);

	/// <summary>The drag left the surface, or ended.</summary>
	void DragLeave();

	/// <summary>Released at <paramref name="x"/>, <paramref name="y"/>: false when no view there takes it.</summary>
	bool Drop(double x, double y, string? text, IReadOnlyList<string> paths);
}

/// <summary>
/// A GTK 4 drop target on a window's drawing surface for drags from outside the app: files (GdkFileList, a file
/// manager's text/uri-list) and text (a string). The view under the pointer decides, through its DragOver, which
/// action GTK shows (copy, move, or none). Files that aren't on a local disk (no path, such as a browser's remote
/// image) are left out.
/// </summary>
static partial class LinuxDropTarget
{
	const string GtkLib = "libgtk-4.so.1";
	const string GLibLib = "libglib-2.0.so.0";
	const string GioLib = "libgio-2.0.so.0";
	const nuint GTypeString = 16 << 2;

	/// <summary>Makes <paramref name="surface"/> take drags from outside the app.</summary>
	public static Gtk.DropTarget Attach(Gtk.Widget surface, ILinuxDropSink sink)
	{
		var target = Gtk.DropTarget.New(Gdk.FileList.GetGType(), Gdk.DragAction.Copy | Gdk.DragAction.Move);
		// Files first: a file manager's drag also offers its paths as text.
		SetGtypes(target.Handle.DangerousGetHandle(), [FileListType(), GTypeString], 2);
		target.OnEnter += (_, args) =>
		{
			sink.DragEnter();
			return Action(sink.DragOver(args.X, args.Y));
		};
		target.OnMotion += (_, args) => Action(sink.DragOver(args.X, args.Y));
		target.OnLeave += (_, _) => sink.DragLeave();
		target.OnDrop += (_, args) =>
		{
			var (text, paths) = Read(args.Value);
			return sink.Drop(args.X, args.Y, text, paths);
		};
		surface.AddController(target);
		return target;
	}

	/// <summary>The one GdkDragAction GTK shows for what the view accepts: copy when it takes both.</summary>
	public static Gdk.DragAction Action(DataPackageOperation accepted)
		=> accepted.HasFlag(DataPackageOperation.Copy) ? Gdk.DragAction.Copy
			: accepted.HasFlag(DataPackageOperation.Move) ? Gdk.DragAction.Move
			: Gdk.DragAction.None;

	/// <summary>The drop's text or local paths, from the GValue GTK read for one of the target's types.</summary>
	static (string? Text, IReadOnlyList<string> Paths) Read(GObject.Value value)
	{
		var type = (nuint)Marshal.ReadIntPtr(value.Handle.DangerousGetHandle());
		if (type == GTypeString)
			return (value.GetString(), []);
		if (type == FileListType())
			return (null, Paths(value.GetBoxed()));
		return (null, []);
	}

	static List<string> Paths(nint fileList)
	{
		var paths = new List<string>();
		if (fileList == 0)
			return paths;
		var files = FileListGetFiles(fileList);
		for (var node = files; node != 0; node = Marshal.ReadIntPtr(node, nint.Size))
		{
			var path = FileGetPath(Marshal.ReadIntPtr(node));
			if (path != 0)
			{
				paths.Add(Marshal.PtrToStringUTF8(path) ?? "");
				Free(path);
			}
		}
		SListFree(files);
		return paths.Where(p => p.Length > 0).ToList();
	}

	[LibraryImport(GtkLib, EntryPoint = "gtk_drop_target_set_gtypes")]
	private static partial void SetGtypes(nint target, nuint[] types, nuint count);

	[LibraryImport(GtkLib, EntryPoint = "gdk_file_list_get_type")]
	private static partial nuint FileListType();

	/// <summary>The list's GFiles: a GSList the caller frees (not its files).</summary>
	[LibraryImport(GtkLib, EntryPoint = "gdk_file_list_get_files")]
	private static partial nint FileListGetFiles(nint fileList);

	/// <summary>The file's local path, which the caller frees, or null when it has none.</summary>
	[LibraryImport(GioLib, EntryPoint = "g_file_get_path")]
	private static partial nint FileGetPath(nint file);

	[LibraryImport(GLibLib, EntryPoint = "g_slist_free")]
	private static partial void SListFree(nint list);

	[LibraryImport(GLibLib, EntryPoint = "g_free")]
	private static partial void Free(nint memory);
}
