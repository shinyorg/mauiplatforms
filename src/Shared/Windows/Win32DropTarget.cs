// Compiled into each drawn backend's Windows host (Skia, Impeller, Maui.Graphics) as an internal type.
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Maui.Controls;
using static Microsoft.Maui.Platform.Win32.OleDropAbi;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>
/// What a window host does with a drag from outside the app (Explorer, a browser, another app). Points are in the
/// window's client area, in pixels; the host turns them into its DIPs as it does pointer input.
/// </summary>
interface IWin32DropSink
{
	/// <summary>A drag entered the window, carrying <paramref name="text"/> and <paramref name="paths"/> (either may be empty).</summary>
	void DragEnter(string? text, IReadOnlyList<string> paths);

	/// <summary>The drag is over <paramref name="x"/>, <paramref name="y"/>: what the view there accepts.</summary>
	DataPackageOperation DragOver(int x, int y);

	/// <summary>The drag left the window or was canceled.</summary>
	void DragLeave();

	/// <summary>
	/// Released at <paramref name="x"/>, <paramref name="y"/> with the data handed over on release. When
	/// <paramref name="accept"/> is false the source doesn't allow what the view there accepts: no drop, just the leave.
	/// </summary>
	void Drop(int x, int y, string? text, IReadOnlyList<string> paths, bool accept);
}

/// <summary>OLE's IDropTarget, implemented by <see cref="Win32DropTarget"/> as a source-generated COM class.</summary>
[GeneratedComInterface]
[Guid("00000122-0000-0000-C000-000000000046")]
internal unsafe partial interface IOleDropTarget
{
	[PreserveSig]
	int DragEnter(nint dataObject, uint keyState, POINTL point, uint* effect);

	[PreserveSig]
	int DragOver(uint keyState, POINTL point, uint* effect);

	[PreserveSig]
	int DragLeave();

	[PreserveSig]
	int Drop(nint dataObject, uint keyState, POINTL point, uint* effect);
}

/// <summary>
/// A window's drop target for drags from outside the app: an OLE IDropTarget (RegisterDragDrop), so the cursor shows
/// whether the spot under it takes the drop (the DROPEFFECT from the view's DragOver), with files (CF_HDROP) and text
/// (CF_UNICODETEXT). When OLE can't be set up on the window's thread (it isn't an STA: Main has no [STAThread]), the
/// window takes dropped files the old way (DragAcceptFiles, WM_DROPFILES): files only, no cursor feedback.
/// </summary>
[GeneratedComClass]
sealed unsafe partial class Win32DropTarget : IOleDropTarget
{
	const int S_OK = 0;

	static readonly StrategyBasedComWrappers Wrappers = new();

	readonly nint _hwnd;
	readonly IWin32DropSink _sink;
	bool _oleInitialized;
	bool _registered;
	bool _acceptsFiles;

	Win32DropTarget(nint hwnd, IWin32DropSink sink)
	{
		_hwnd = hwnd;
		_sink = sink;
	}

	/// <summary>True when drops come through OLE (with cursor feedback); false when only WM_DROPFILES does.</summary>
	public bool IsOle => _registered;

	/// <summary>Makes <paramref name="hwnd"/> take drags from outside the app. Call on the window's (UI) thread.</summary>
	public static Win32DropTarget Attach(nint hwnd, IWin32DropSink sink)
	{
		var target = new Win32DropTarget(hwnd, sink);
		// S_OK, or S_FALSE when already initialized on this thread; RPC_E_CHANGED_MODE on an MTA thread.
		target._oleInitialized = OleInitialize(0) >= 0;
		if (target._oleInitialized)
		{
			var unknown = Wrappers.GetOrCreateComInterfaceForObject(target, CreateComInterfaceFlags.None);
			var hr = Marshal.QueryInterface(unknown, in IID_IDropTarget, out var dropTarget);
			Marshal.Release(unknown);
			if (hr == S_OK)
			{
				// RegisterDragDrop keeps its own reference until RevokeDragDrop.
				target._registered = RegisterDragDrop(hwnd, dropTarget) == S_OK;
				Marshal.Release(dropTarget);
			}
		}
		if (!target._registered)
		{
			DragAcceptFiles(hwnd, 1);
			target._acceptsFiles = true;
		}
		return target;
	}

	/// <summary>Stops taking drops (before the window is destroyed).</summary>
	public void Detach()
	{
		if (_registered)
			RevokeDragDrop(_hwnd);
		_registered = false;
		if (_acceptsFiles)
			DragAcceptFiles(_hwnd, 0);
		_acceptsFiles = false;
		if (_oleInitialized)
			OleUninitialize();
		_oleInitialized = false;
	}

	// ── IDropTarget ─────────────────────────────────────────────────────────

	int IOleDropTarget.DragEnter(nint dataObject, uint keyState, POINTL point, uint* effect)
	{
		try
		{
			_sink.DragEnter(ReadText(dataObject), ReadPaths(dataObject));
			*effect = Effect(_sink.DragOver(ClientX(point, out var y), y), *effect, keyState);
		}
		catch (Exception ex)
		{
			Report(ex);
			*effect = DROPEFFECT_NONE;
		}
		return S_OK;
	}

	int IOleDropTarget.DragOver(uint keyState, POINTL point, uint* effect)
	{
		try
		{
			*effect = Effect(_sink.DragOver(ClientX(point, out var y), y), *effect, keyState);
		}
		catch (Exception ex)
		{
			Report(ex);
			*effect = DROPEFFECT_NONE;
		}
		return S_OK;
	}

	int IOleDropTarget.DragLeave()
	{
		try
		{
			_sink.DragLeave();
		}
		catch (Exception ex)
		{
			Report(ex);
		}
		return S_OK;
	}

	int IOleDropTarget.Drop(nint dataObject, uint keyState, POINTL point, uint* effect)
	{
		try
		{
			var x = ClientX(point, out var y);
			var allowed = *effect;
			*effect = Effect(_sink.DragOver(x, y), allowed, keyState);
			_sink.Drop(x, y, ReadText(dataObject), ReadPaths(dataObject), *effect != DROPEFFECT_NONE);
		}
		catch (Exception ex)
		{
			Report(ex);
			*effect = DROPEFFECT_NONE;
		}
		return S_OK;
	}

	/// <summary>WM_DROPFILES (the fallback): the files, dropped at the point the message gives.</summary>
	public void OnDropFiles(nint hdrop)
	{
		try
		{
			var paths = Paths(hdrop);
			var point = new NativePoint();
			DragQueryPoint(hdrop, &point);
			_sink.DragEnter(null, paths);
			var accept = _sink.DragOver(point.X, point.Y) != DataPackageOperation.None;
			_sink.Drop(point.X, point.Y, null, paths, accept);
		}
		catch (Exception ex)
		{
			Report(ex);
		}
		finally
		{
			DragFinish(hdrop);
		}
	}

	int ClientX(POINTL screen, out int y)
	{
		var point = new NativePoint { X = screen.X, Y = screen.Y };
		ScreenToClient(_hwnd, &point);
		y = point.Y;
		return point.X;
	}

	static void Report(Exception ex) => Console.Error.WriteLine($"[drop] {ex}");

	// ── Reading the drag's data ─────────────────────────────────────────────

	static int GetData(nint dataObject, FORMATETC* format, STGMEDIUM* medium)
		=> ((delegate* unmanaged[Stdcall]<nint, FORMATETC*, STGMEDIUM*, int>)(*(void***)dataObject)[DataObject.GetData])(dataObject, format, medium);

	/// <summary>CF_UNICODETEXT, or null when the drag has none.</summary>
	static string? ReadText(nint dataObject)
	{
		if (dataObject == 0)
			return null;
		var format = Format(CF_UNICODETEXT);
		var medium = new STGMEDIUM();
		if (GetData(dataObject, &format, &medium) != S_OK)
			return null;
		try
		{
			if (medium.Tymed != TYMED_HGLOBAL || medium.Handle == 0)
				return null;
			var data = GlobalLock(medium.Handle);
			if (data == 0)
				return null;
			try
			{
				var length = (int)Math.Min((ulong)GlobalSize(medium.Handle) / 2, int.MaxValue);
				return Text(new ReadOnlySpan<char>((void*)data, length));
			}
			finally
			{
				GlobalUnlock(medium.Handle);
			}
		}
		finally
		{
			ReleaseStgMedium(&medium);
		}
	}

	/// <summary>CF_HDROP's paths, or none when the drag carries no files.</summary>
	static IReadOnlyList<string> ReadPaths(nint dataObject)
	{
		if (dataObject == 0)
			return [];
		var format = Format(CF_HDROP);
		var medium = new STGMEDIUM();
		if (GetData(dataObject, &format, &medium) != S_OK)
			return [];
		try
		{
			return medium.Tymed == TYMED_HGLOBAL && medium.Handle != 0 ? Paths(medium.Handle) : [];
		}
		finally
		{
			ReleaseStgMedium(&medium);
		}
	}

	/// <summary>Every path in an HDROP (DragQueryFileW).</summary>
	static List<string> Paths(nint hdrop)
	{
		var count = DragQueryFileW(hdrop, uint.MaxValue, null, 0);
		var paths = new List<string>((int)count);
		for (uint i = 0; i < count; i++)
		{
			var length = DragQueryFileW(hdrop, i, null, 0);
			var buffer = new char[length + 1];
			fixed (char* chars = buffer)
			{
				var copied = DragQueryFileW(hdrop, i, chars, length + 1);
				if (copied > 0)
					paths.Add(new string(chars, 0, (int)copied));
			}
		}
		return paths;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct NativePoint
	{
		public int X;
		public int Y;
	}

	[LibraryImport("ole32.dll")]
	private static partial int OleInitialize(nint reserved);

	[LibraryImport("ole32.dll")]
	private static partial void OleUninitialize();

	[LibraryImport("ole32.dll")]
	private static partial int RegisterDragDrop(nint hwnd, nint dropTarget);

	[LibraryImport("ole32.dll")]
	private static partial int RevokeDragDrop(nint hwnd);

	[LibraryImport("ole32.dll")]
	private static partial void ReleaseStgMedium(STGMEDIUM* medium);

	[LibraryImport("shell32.dll")]
	private static partial void DragAcceptFiles(nint hwnd, int accept);

	[LibraryImport("shell32.dll")]
	private static partial uint DragQueryFileW(nint hdrop, uint index, char* file, uint length);

	[LibraryImport("shell32.dll")]
	private static partial int DragQueryPoint(nint hdrop, NativePoint* point);

	[LibraryImport("shell32.dll")]
	private static partial void DragFinish(nint hdrop);

	[LibraryImport("user32.dll")]
	private static partial int ScreenToClient(nint hwnd, NativePoint* point);

	[LibraryImport("kernel32.dll")]
	private static partial nint GlobalLock(nint memory);

	[LibraryImport("kernel32.dll")]
	private static partial int GlobalUnlock(nint memory);

	[LibraryImport("kernel32.dll")]
	private static partial nuint GlobalSize(nint memory);
}
