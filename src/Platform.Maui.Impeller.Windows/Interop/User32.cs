using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Impeller.Windows.Interop;

// Source-generated P/Invoke ([LibraryImport]): blittable signatures only, no runtime marshalling stubs, trim and AOT
// safe. Handles are nint; BOOL is int.

static unsafe partial class User32
{
	const string Lib = "user32.dll";

	// ── Window class, windows and the message loop ──────────────────────────

	[LibraryImport(Lib, SetLastError = true)]
	public static partial ushort RegisterClassExW(WNDCLASSEXW* wndClass);

	[LibraryImport(Lib, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint CreateWindowExW(uint exStyle, string className, string? windowName, uint style,
		int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

	[LibraryImport(Lib)]
	public static partial int DestroyWindow(nint hwnd);

	[LibraryImport(Lib)]
	public static partial nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);

	[LibraryImport(Lib)]
	public static partial int ShowWindow(nint hwnd, int command);

	[LibraryImport(Lib)]
	public static partial int UpdateWindow(nint hwnd);

	[LibraryImport(Lib)]
	public static partial int GetMessageW(MSG* msg, nint hwnd, uint filterMin, uint filterMax);

	[LibraryImport(Lib)]
	public static partial int TranslateMessage(MSG* msg);

	[LibraryImport(Lib)]
	public static partial nint DispatchMessageW(MSG* msg);

	[LibraryImport(Lib)]
	public static partial void PostQuitMessage(int exitCode);

	[LibraryImport(Lib)]
	public static partial int PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
	public static partial int SetWindowTextW(nint hwnd, string text);

	[LibraryImport(Lib)]
	public static partial int InvalidateRect(nint hwnd, RECT* rect, int erase);

	[LibraryImport(Lib)]
	public static partial nint BeginPaint(nint hwnd, PAINTSTRUCT* paint);

	[LibraryImport(Lib)]
	public static partial int EndPaint(nint hwnd, PAINTSTRUCT* paint);

	[LibraryImport(Lib)]
	public static partial nint GetDC(nint hwnd);

	[LibraryImport(Lib)]
	public static partial int ReleaseDC(nint hwnd, nint hdc);

	[LibraryImport(Lib)]
	public static partial int GetClientRect(nint hwnd, RECT* rect);

	[LibraryImport(Lib)]
	public static partial int GetWindowRect(nint hwnd, RECT* rect);

	[LibraryImport(Lib)]
	public static partial int ClientToScreen(nint hwnd, POINT* point);

	[LibraryImport(Lib)]
	public static partial int ScreenToClient(nint hwnd, POINT* point);

	[LibraryImport(Lib)]
	public static partial int SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

	[LibraryImport(Lib)]
	public static partial int GetWindowPlacement(nint hwnd, WINDOWPLACEMENT* placement);

	[LibraryImport(Lib)]
	public static partial int SetWindowPlacement(nint hwnd, WINDOWPLACEMENT* placement);

	// Window styles are 32-bit, so the non-Ptr forms work on every architecture (GetWindowLongPtrW is x64/ARM64 only).
	[LibraryImport(Lib)]
	public static partial int GetWindowLongW(nint hwnd, int index);

	[LibraryImport(Lib)]
	public static partial int SetWindowLongW(nint hwnd, int index, int value);

	[LibraryImport(Lib)]
	public static partial nint SetFocus(nint hwnd);

	[LibraryImport("user32.dll")]
	public static partial nint GetFocus();

	[LibraryImport(Lib)]
	public static partial int SetForegroundWindow(nint hwnd);

	[LibraryImport(Lib)]
	public static partial int IsZoomed(nint hwnd);

	[LibraryImport(Lib)]
	public static partial nint MonitorFromWindow(nint hwnd, uint flags);

	[LibraryImport(Lib)]
	public static partial int GetMonitorInfoW(nint monitor, MONITORINFO* info);

	[LibraryImport(Lib)]
	public static partial int GetSystemMetrics(int index);

	[LibraryImport(Lib)]
	public static partial int SystemParametersInfoW(uint action, uint param, void* value, uint winIni);

	// ── DPI (per-monitor v2) ─────────────────────────────────────────────────

	[LibraryImport(Lib)]
	public static partial int SetProcessDpiAwarenessContext(nint context);

	[LibraryImport(Lib)]
	public static partial int SetProcessDPIAware();

	[LibraryImport(Lib)]
	public static partial uint GetDpiForWindow(nint hwnd);

	[LibraryImport(Lib)]
	public static partial uint GetDpiForSystem();

	[LibraryImport(Lib)]
	public static partial int AdjustWindowRectExForDpi(RECT* rect, uint style, int menu, uint exStyle, uint dpi);

	// ── Input ────────────────────────────────────────────────────────────────

	[LibraryImport(Lib)]
	public static partial int EnableMouseInPointer(int enable);

	[LibraryImport(Lib)]
	public static partial int GetPointerInfo(uint pointerId, POINTER_INFO* info);

	[LibraryImport(Lib)]
	public static partial int GetPointerType(uint pointerId, uint* type);

	[LibraryImport(Lib)]
	public static partial int GetPointerPenInfo(uint pointerId, POINTER_PEN_INFO* info);

	[LibraryImport(Lib)]
	public static partial short GetKeyState(int virtualKey);

	[LibraryImport(Lib)]
	public static partial int GetKeyboardState(byte* state);

	[LibraryImport(Lib)]
	public static partial int ToUnicodeEx(uint virtualKey, uint scanCode, byte* keyState, char* buffer, int bufferSize, uint flags, nint layout);

	[LibraryImport(Lib)]
	public static partial nint GetKeyboardLayout(uint threadId);

	[LibraryImport(Lib)]
	public static partial nint SetCapture(nint hwnd);

	[LibraryImport(Lib)]
	public static partial int ReleaseCapture();

	[LibraryImport(Lib)]
	public static partial nint GetCapture();

	[LibraryImport(Lib)]
	public static partial int TrackMouseEvent(TRACKMOUSEEVENT* track);

	[LibraryImport(Lib)]
	public static partial nint LoadCursorW(nint instance, nint name);

	[LibraryImport(Lib)]
	public static partial nint SetCursor(nint cursor);

	[LibraryImport(Lib)]
	public static partial nint LoadIconW(nint instance, nint name);

	// ── Menus ────────────────────────────────────────────────────────────────

	[LibraryImport(Lib)]
	public static partial nint CreateMenu();

	[LibraryImport(Lib)]
	public static partial nint CreatePopupMenu();

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
	public static partial int AppendMenuW(nint menu, uint flags, nuint idOrSubmenu, string? text);

	[LibraryImport(Lib)]
	public static partial int DestroyMenu(nint menu);

	[LibraryImport(Lib)]
	public static partial int SetMenu(nint hwnd, nint menu);

	[LibraryImport(Lib)]
	public static partial int DrawMenuBar(nint hwnd);

	// ── Clipboard ────────────────────────────────────────────────────────────

	[LibraryImport(Lib)]
	public static partial int OpenClipboard(nint owner);

	[LibraryImport(Lib)]
	public static partial int CloseClipboard();

	[LibraryImport(Lib)]
	public static partial int EmptyClipboard();

	[LibraryImport(Lib)]
	public static partial nint GetClipboardData(uint format);

	[LibraryImport(Lib)]
	public static partial nint SetClipboardData(uint format, nint data);

	[LibraryImport(Lib)]
	public static partial int IsClipboardFormatAvailable(uint format);

	[LibraryImport(Lib)]
	public static partial uint GetClipboardSequenceNumber();
}

[StructLayout(LayoutKind.Sequential)]
struct POINT
{
	public int X;
	public int Y;
}

[StructLayout(LayoutKind.Sequential)]
struct RECT
{
	public int Left;
	public int Top;
	public int Right;
	public int Bottom;

	public readonly int Width => Right - Left;
	public readonly int Height => Bottom - Top;
}

[StructLayout(LayoutKind.Sequential)]
struct MSG
{
	public nint Hwnd;
	public uint Message;
	public nint WParam;
	public nint LParam;
	public uint Time;
	public POINT Point;
	public uint Private;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct WNDCLASSEXW
{
	public uint Size;
	public uint Style;
	public delegate* unmanaged<nint, uint, nint, nint, nint> WndProc;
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

[StructLayout(LayoutKind.Sequential)]
unsafe struct PAINTSTRUCT
{
	public nint Hdc;
	public int Erase;
	public RECT Paint;
	public int Restore;
	public int IncUpdate;
	public fixed byte Reserved[32];
}

[StructLayout(LayoutKind.Sequential)]
struct WINDOWPLACEMENT
{
	public uint Length;
	public uint Flags;
	public uint ShowCmd;
	public POINT MinPosition;
	public POINT MaxPosition;
	public RECT NormalPosition;
}

[StructLayout(LayoutKind.Sequential)]
struct MONITORINFO
{
	public uint Size;
	public RECT Monitor;
	public RECT Work;
	public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
struct MINMAXINFO
{
	public POINT Reserved;
	public POINT MaxSize;
	public POINT MaxPosition;
	public POINT MinTrackSize;
	public POINT MaxTrackSize;
}

[StructLayout(LayoutKind.Sequential)]
struct TRACKMOUSEEVENT
{
	public uint Size;
	public uint Flags;
	public nint HwndTrack;
	public uint HoverTime;
}

[StructLayout(LayoutKind.Sequential)]
struct POINTER_INFO
{
	public uint PointerType;
	public uint PointerId;
	public uint FrameId;
	public uint PointerFlags;
	public nint SourceDevice;
	public nint HwndTarget;
	public POINT PixelLocation;
	public POINT HimetricLocation;
	public POINT PixelLocationRaw;
	public POINT HimetricLocationRaw;
	public uint Time;
	public uint HistoryCount;
	public int InputData;
	public uint KeyStates;
	public ulong PerformanceCount;
	public int ButtonChangeType;
}

[StructLayout(LayoutKind.Sequential)]
struct POINTER_PEN_INFO
{
	public POINTER_INFO PointerInfo;
	public uint PenFlags;
	public uint PenMask;
	public uint Pressure;
	public uint Rotation;
	public int TiltX;
	public int TiltY;
}
