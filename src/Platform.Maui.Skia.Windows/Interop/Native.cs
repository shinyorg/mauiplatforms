using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Skia.Windows.Interop;

static unsafe partial class Kernel32
{
	const string Lib = "kernel32.dll";

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint GetModuleHandleW(string? moduleName);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint LoadLibraryW(string fileName);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
	public static partial nint GetProcAddress(nint module, string procName);

	[LibraryImport(Lib)]
	public static partial nint GlobalAlloc(uint flags, nuint bytes);

	[LibraryImport(Lib)]
	public static partial nint GlobalFree(nint memory);

	[LibraryImport(Lib)]
	public static partial void* GlobalLock(nint memory);

	[LibraryImport(Lib)]
	public static partial int GlobalUnlock(nint memory);

	[LibraryImport(Lib)]
	public static partial nuint GlobalSize(nint memory);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint CreateEventW(nint attributes, int manualReset, int initialState, string? name);

	[LibraryImport(Lib)]
	public static partial uint WaitForSingleObject(nint handle, uint milliseconds);

	[LibraryImport(Lib)]
	public static partial int CloseHandle(nint handle);

	[LibraryImport(Lib)]
	public static partial uint GetCurrentThreadId();
}

static unsafe partial class Gdi32
{
	const string Lib = "gdi32.dll";

	[LibraryImport(Lib)]
	public static partial int SetDIBitsToDevice(nint hdc, int xDest, int yDest, uint width, uint height, int xSrc, int ySrc,
		uint startScan, uint lines, void* bits, BITMAPINFOHEADER* info, uint colorUse);

	[LibraryImport(Lib)]
	public static partial int ChoosePixelFormat(nint hdc, PIXELFORMATDESCRIPTOR* descriptor);

	[LibraryImport(Lib)]
	public static partial int SetPixelFormat(nint hdc, int format, PIXELFORMATDESCRIPTOR* descriptor);

	[LibraryImport(Lib)]
	public static partial int SwapBuffers(nint hdc);
}

static unsafe partial class OpenGl32
{
	public const string Lib = "opengl32.dll";

	[LibraryImport(Lib)]
	public static partial nint wglCreateContext(nint hdc);

	[LibraryImport(Lib)]
	public static partial int wglMakeCurrent(nint hdc, nint context);

	[LibraryImport(Lib)]
	public static partial int wglDeleteContext(nint context);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
	public static partial nint wglGetProcAddress(string name);
}

static unsafe partial class Imm32
{
	const string Lib = "imm32.dll";

	[LibraryImport(Lib)]
	public static partial nint ImmGetContext(nint hwnd);

	[LibraryImport(Lib)]
	public static partial int ImmReleaseContext(nint hwnd, nint context);

	[LibraryImport(Lib)]
	public static partial int ImmGetCompositionStringW(nint context, uint index, void* buffer, uint bufferBytes);

	[LibraryImport(Lib)]
	public static partial int ImmSetCompositionWindow(nint context, COMPOSITIONFORM* form);

	[LibraryImport(Lib)]
	public static partial int ImmSetCandidateWindow(nint context, CANDIDATEFORM* form);

	[LibraryImport(Lib)]
	public static partial int ImmAssociateContextEx(nint hwnd, nint context, uint flags);

	[LibraryImport(Lib)]
	public static partial int ImmNotifyIME(nint context, uint action, uint index, uint value);
}

static unsafe partial class Dwmapi
{
	const string Lib = "dwmapi.dll";

	[LibraryImport(Lib)]
	public static partial int DwmFlush();

	[LibraryImport(Lib)]
	public static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);
}

static unsafe partial class Shell32
{
	[LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint ShellExecuteW(nint hwnd, string? operation, string file, string? parameters, string? directory, int showCmd);

	[LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
	public static partial uint ExtractIconExW(string file, int index, nint* large, nint* small, uint count);
}

[StructLayout(LayoutKind.Sequential)]
struct BITMAPINFOHEADER
{
	public uint Size;
	public int Width;
	public int Height;
	public ushort Planes;
	public ushort BitCount;
	public uint Compression;
	public uint SizeImage;
	public int XPelsPerMeter;
	public int YPelsPerMeter;
	public uint ClrUsed;
	public uint ClrImportant;
}

[StructLayout(LayoutKind.Sequential)]
struct PIXELFORMATDESCRIPTOR
{
	public ushort Size;
	public ushort Version;
	public uint Flags;
	public byte PixelType;
	public byte ColorBits;
	public byte RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift;
	public byte AlphaBits, AlphaShift;
	public byte AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits;
	public byte DepthBits;
	public byte StencilBits;
	public byte AuxBuffers;
	public byte LayerType;
	public byte Reserved;
	public uint LayerMask;
	public uint VisibleMask;
	public uint DamageMask;
}

[StructLayout(LayoutKind.Sequential)]
struct COMPOSITIONFORM
{
	public uint Style;
	public POINT CurrentPos;
	public RECT Area;
}

[StructLayout(LayoutKind.Sequential)]
struct CANDIDATEFORM
{
	public uint Index;
	public uint Style;
	public POINT CurrentPos;
	public RECT Area;
}

/// <summary>The Win32 constants the host uses, named as in the Windows SDK headers.</summary>
static class WinApi
{
	// Window messages
	public const uint WM_CREATE = 0x0001;
	public const uint WM_DESTROY = 0x0002;
	public const uint WM_GETOBJECT = 0x003D;
	public const uint WM_MOVE = 0x0003;
	public const uint WM_SIZE = 0x0005;
	public const uint WM_ACTIVATE = 0x0006;
	public const uint WM_SETFOCUS = 0x0007;
	public const uint WM_KILLFOCUS = 0x0008;
	public const uint WM_PAINT = 0x000F;
	public const uint WM_CLOSE = 0x0010;
	public const uint WM_ERASEBKGND = 0x0014;
	public const uint WM_SETTINGCHANGE = 0x001A;
	public const uint WM_SETCURSOR = 0x0020;
	public const uint WM_GETMINMAXINFO = 0x0024;
	public const uint WM_KEYDOWN = 0x0100;
	public const uint WM_KEYUP = 0x0101;
	public const uint WM_CHAR = 0x0102;
	public const uint WM_SYSKEYDOWN = 0x0104;
	public const uint WM_SYSKEYUP = 0x0105;
	public const uint WM_SYSCHAR = 0x0106;
	public const uint WM_IME_STARTCOMPOSITION = 0x010D;
	public const uint WM_IME_ENDCOMPOSITION = 0x010E;
	public const uint WM_IME_COMPOSITION = 0x010F;
	public const uint WM_COMMAND = 0x0111;
	public const uint WM_SYSCOMMAND = 0x0112;
	public const long SC_KEYMENU = 0xF100;
	public const uint WM_TIMER = 0x0113;
	public const uint WM_MOUSEMOVE = 0x0200;
	public const uint WM_LBUTTONDOWN = 0x0201;
	public const uint WM_LBUTTONUP = 0x0202;
	public const uint WM_RBUTTONDOWN = 0x0204;
	public const uint WM_RBUTTONUP = 0x0205;
	public const uint WM_MBUTTONDOWN = 0x0207;
	public const uint WM_MBUTTONUP = 0x0208;
	public const uint WM_MOUSEWHEEL = 0x020A;
	public const uint WM_MOUSEHWHEEL = 0x020E;
	public const uint WM_POINTERUPDATE = 0x0245;
	public const uint WM_POINTERDOWN = 0x0246;
	public const uint WM_POINTERUP = 0x0247;
	public const uint WM_POINTERLEAVE = 0x024A;
	public const uint WM_POINTERCAPTURECHANGED = 0x024C;
	public const uint WM_POINTERWHEEL = 0x024E;
	public const uint WM_POINTERHWHEEL = 0x024F;
	public const uint WM_IME_SETCONTEXT = 0x0281;
	public const uint WM_MOUSELEAVE = 0x02A3;
	public const uint WM_DPICHANGED = 0x02E0;
	public const uint WM_APP = 0x8000;

	// Window styles
	public const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
	public const uint WS_POPUP = 0x80000000;
	public const uint WS_VISIBLE = 0x10000000;
	public const uint WS_CLIPCHILDREN = 0x02000000;
	public const uint WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
	public const int GWL_STYLE = -16;
	public const uint CS_VREDRAW = 0x0001;
	public const uint CS_HREDRAW = 0x0002;
	public const uint CS_OWNDC = 0x0020;
	public const int CW_USEDEFAULT = unchecked((int)0x80000000);
	public const nint HWND_MESSAGE = -3;

	public const int SW_HIDE = 0;
	public const int SW_SHOWNORMAL = 1;
	public const int SW_SHOW = 5;

	public const uint SWP_NOSIZE = 0x0001;
	public const uint SWP_NOMOVE = 0x0002;
	public const uint SWP_NOZORDER = 0x0004;
	public const uint SWP_NOACTIVATE = 0x0010;
	public const uint SWP_FRAMECHANGED = 0x0020;
	public const uint SWP_NOOWNERZORDER = 0x0200;

	public const uint MONITOR_DEFAULTTONEAREST = 2;

	public const int SIZE_MINIMIZED = 1;
	public const int WA_INACTIVE = 0;
	public const int HTCLIENT = 1;

	// DPI
	public const nint DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4;
	public const int SM_CXSCREEN = 0;
	public const int SM_CYSCREEN = 1;
	public const uint SPI_GETWHEELSCROLLLINES = 0x0068;
	public const uint SPI_GETWHEELSCROLLCHARS = 0x006C;

	// Pointer input
	public const uint PT_POINTER = 1;
	public const uint PT_TOUCH = 2;
	public const uint PT_PEN = 3;
	public const uint PT_MOUSE = 4;
	public const uint PT_TOUCHPAD = 5;
	public const uint POINTER_FLAG_INCONTACT = 0x00000004;
	public const uint POINTER_FLAG_FIRSTBUTTON = 0x00000010;
	public const uint POINTER_FLAG_SECONDBUTTON = 0x00000020;
	public const uint POINTER_FLAG_THIRDBUTTON = 0x00000040;
	public const uint POINTER_FLAG_CANCELED = 0x00008000;
	public const uint TME_LEAVE = 0x00000002;
	public const int WHEEL_DELTA = 120;

	// Virtual keys used for modifiers
	public const int VK_SHIFT = 0x10;
	public const int VK_CONTROL = 0x11;
	public const int VK_MENU = 0x12;
	public const int VK_CAPITAL = 0x14;
	public const int VK_LWIN = 0x5B;
	public const int VK_RWIN = 0x5C;

	// Cursors (MAKEINTRESOURCE ids)
	public const nint IDC_ARROW = 32512;
	public const nint IDC_IBEAM = 32513;
	public const nint IDC_SIZEWE = 32644;
	public const nint IDC_SIZENS = 32645;
	public const nint IDC_SIZEALL = 32646;
	public const nint IDC_NO = 32648;
	public const nint IDC_HAND = 32649;
	public const nint IDI_APPLICATION = 32512;

	// Menus
	public const uint MF_STRING = 0x0000;
	public const uint MF_GRAYED = 0x0001;
	public const uint MF_POPUP = 0x0010;
	public const uint MF_SEPARATOR = 0x0800;

	// Clipboard and global memory
	public const uint CF_UNICODETEXT = 13;
	public const uint GMEM_MOVEABLE = 0x0002;

	// IMM32
	public const uint GCS_COMPSTR = 0x0008;
	public const uint GCS_CURSORPOS = 0x0080;
	public const uint GCS_RESULTSTR = 0x0800;
	public const uint CFS_POINT = 0x0002;
	public const uint CFS_EXCLUDE = 0x0080;
	public const uint IACE_DEFAULT = 0x0010;
	public const long ISC_SHOWUICOMPOSITIONWINDOW = 0x80000000;
	public const uint NI_COMPOSITIONSTR = 0x0015;
	public const uint CPS_CANCEL = 0x0004;

	// GDI / WGL
	public const uint DIB_RGB_COLORS = 0;
	public const uint BI_RGB = 0;
	public const uint PFD_DOUBLEBUFFER = 0x00000001;
	public const uint PFD_DRAW_TO_WINDOW = 0x00000004;
	public const uint PFD_SUPPORT_OPENGL = 0x00000020;

	// DWM
	public const uint DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

	public const uint INFINITE = 0xFFFFFFFF;

	public static int LoWord(nint value) => (int)((long)value & 0xFFFF);

	public static int HiWord(nint value) => (int)(((long)value >> 16) & 0xFFFF);

	/// <summary>GET_X_LPARAM: the signed low word (coordinates can be negative on multi-monitor desktops).</summary>
	public static int SignedLoWord(nint value) => (short)((long)value & 0xFFFF);

	/// <summary>GET_Y_LPARAM / GET_WHEEL_DELTA_WPARAM: the signed high word.</summary>
	public static int SignedHiWord(nint value) => (short)(((long)value >> 16) & 0xFFFF);
}
