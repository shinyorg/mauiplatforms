// Compiled into each drawn backend's Windows host as an internal type.
using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Win32;

[StructLayout(LayoutKind.Sequential)]
struct NativeRect
{
	public int Left;
	public int Top;
	public int Right;
	public int Bottom;

	public NativeRect(int left, int top, int width, int height)
	{
		Left = left;
		Top = top;
		Right = left + width;
		Bottom = top + height;
	}
}

/// <summary>
/// Child windows for platform views over the canvas: a plain clipping window (DefWindowProc, no background) per view,
/// placed in the parent's client area in pixels.
/// </summary>
static unsafe partial class Win32Windows
{
	const string ClipClassName = "PlatformMauiNativeViewClip";
	const uint WS_CHILD = 0x40000000;
	const uint WS_CLIPCHILDREN = 0x02000000;
	const uint WS_CLIPSIBLINGS = 0x04000000;
	const uint SWP_NOZORDER = 0x0004;
	const uint SWP_NOACTIVATE = 0x0010;
	const uint SWP_SHOWWINDOW = 0x0040;
	const int SW_HIDE = 0;

	static bool s_registered;

	[StructLayout(LayoutKind.Sequential)]
	struct WNDCLASSEXW
	{
		public uint Size;
		public uint Style;
		public nint WndProc;
		public int ClassExtra;
		public int WindowExtra;
		public nint Instance;
		public nint Icon;
		public nint Cursor;
		public nint Background;
		public char* MenuName;
		public char* ClassName;
		public nint IconSmall;
	}

	/// <summary>A hidden child window of <paramref name="parent"/> that clips what's placed in it to its bounds.</summary>
	public static nint CreateClipWindow(nint parent)
	{
		var instance = GetModuleHandleW(null);
		if (!s_registered)
		{
			s_registered = true;
			// The class's window procedure is DefWindowProcW itself: the window only clips and hosts.
			var user32 = NativeLibrary.Load("user32.dll");
			fixed (char* className = ClipClassName)
			{
				var wc = new WNDCLASSEXW
				{
					Size = (uint)sizeof(WNDCLASSEXW),
					WndProc = NativeLibrary.GetExport(user32, "DefWindowProcW"),
					Instance = instance,
					Cursor = LoadCursorW(0, 32512),
					ClassName = className,
				};
				RegisterClassExW(&wc);
			}
		}
		return CreateWindowExW(0, ClipClassName, null, WS_CHILD | WS_CLIPCHILDREN | WS_CLIPSIBLINGS, 0, 0, 0, 0, parent, 0, instance, 0);
	}

	/// <summary>Shows <paramref name="hwnd"/> at <paramref name="rect"/> (parent client pixels).</summary>
	public static void Show(nint hwnd, NativeRect rect)
		=> SetWindowPos(hwnd, 0, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);

	public static void Hide(nint hwnd) => ShowWindow(hwnd, SW_HIDE);

	/// <summary>Moves <paramref name="hwnd"/> to <paramref name="rect"/> in its parent (pixels), without showing it.</summary>
	public static void Move(nint hwnd, NativeRect rect)
		=> SetWindowPos(hwnd, 0, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, SWP_NOZORDER | SWP_NOACTIVATE);

	/// <summary>Makes <paramref name="child"/> a child window of <paramref name="parent"/> (0: top-level again), returning the previous parent.</summary>
	public static nint Reparent(nint child, nint parent)
	{
		var style = GetWindowLongPtrW(child, GWL_STYLE);
		SetWindowLongPtrW(child, GWL_STYLE, parent == 0 ? style & ~(nint)WS_CHILD : style | (nint)WS_CHILD);
		return SetParent(child, parent);
	}

	public static void ShowNoActivate(nint hwnd) => ShowWindow(hwnd, 4);

	const int GWL_STYLE = -16;

	[LibraryImport("user32.dll")]
	private static partial nint SetParent(nint child, nint parent);

	[LibraryImport("user32.dll")]
	private static partial nint GetWindowLongPtrW(nint hwnd, int index);

	[LibraryImport("user32.dll")]
	private static partial nint SetWindowLongPtrW(nint hwnd, int index, nint value);

	public static void Destroy(nint hwnd)
	{
		if (hwnd != 0)
			DestroyWindow(hwnd);
	}

	[LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial nint GetModuleHandleW(string? name);

	[LibraryImport("user32.dll")]
	private static partial ushort RegisterClassExW(WNDCLASSEXW* wc);

	[LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial nint CreateWindowExW(uint exStyle, string className, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

	[LibraryImport("user32.dll")]
	private static partial int DestroyWindow(nint hwnd);

	[LibraryImport("user32.dll")]
	private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

	[LibraryImport("user32.dll")]
	private static partial int ShowWindow(nint hwnd, int command);

	[LibraryImport("user32.dll")]
	private static partial nint LoadCursorW(nint instance, nint name);
}
