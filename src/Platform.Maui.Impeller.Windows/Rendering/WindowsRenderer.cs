using System.Runtime.InteropServices;
using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller.Windows.Rendering;

/// <summary>How a window's scene reaches the screen.</summary>
public enum WindowsRendererKind
{
	/// <summary>Impeller's OpenGL ES backend on ANGLE (OpenGL ES over Direct3D 11), as Flutter draws on Windows.</summary>
	OpenGlEs,
}

/// <summary>
/// Draws one window: the host calls <see cref="Render"/> from WM_PAINT and <see cref="Resize"/> from WM_SIZE (both on
/// the UI thread). Returns false when the GPU stopped working (device lost).
/// </summary>
interface IWindowsRenderer : IDisposable
{
	WindowsRendererKind Kind { get; }

	/// <summary>The client area changed size, in pixels (never zero: a minimized window is not resized).</summary>
	void Resize(int width, int height);

	/// <summary>Draws a frame of <paramref name="root"/> over the whole client area and presents it.</summary>
	bool Render(ImpellerRoot root, nint hdc, int width, int height);
}

static class WindowsRenderers
{
	/// <summary>The renderer for a new window: Impeller on ANGLE. Impeller has no CPU renderer, so there is no fallback.</summary>
	public static IWindowsRenderer? Create(nint hwnd, int width, int height)
	{
		try
		{
			var renderer = AngleRenderer.TryCreate(hwnd);
			if (renderer is not null && !s_logged)
			{
				s_logged = true;
				Log($"Drawing with Impeller OpenGL ES on ANGLE: {Angle.Describe()}.");
			}
			return renderer;
		}
		catch (Exception ex)
		{
			Log($"OpenGL ES (ANGLE) is unavailable: {ex.Message}. Impeller can't draw this window.");
			return null;
		}
	}

	static bool s_logged;

	public static void Log(string message) => Console.Error.WriteLine("[maui-impeller] " + message);
}

/// <summary>
/// Google's ANGLE (libEGL.dll and libGLESv2.dll, built from Flutter's own source tree with Impeller and shipped in
/// Platform.Maui.Impeller.Native.Windows) on its Direct3D 11 backend, and the process's Impeller context on it: one EGL context shared by every window, made current
/// with a window's EGL surface while it draws and with a 1×1 pbuffer otherwise (snapshots, textures made between frames).
/// </summary>
static unsafe class Angle
{
	const int EGL_NONE = 0x3038;
	const int EGL_PLATFORM_ANGLE_ANGLE = 0x3202;
	const int EGL_PLATFORM_ANGLE_TYPE_ANGLE = 0x3203;
	const int EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE = 0x3208;
	const int EGL_RED_SIZE = 0x3024, EGL_GREEN_SIZE = 0x3023, EGL_BLUE_SIZE = 0x3022, EGL_ALPHA_SIZE = 0x3021;
	const int EGL_DEPTH_SIZE = 0x3025, EGL_STENCIL_SIZE = 0x3026;
	const int EGL_SURFACE_TYPE = 0x3033, EGL_WINDOW_BIT = 0x4, EGL_PBUFFER_BIT = 0x1;
	const int EGL_RENDERABLE_TYPE = 0x3040, EGL_OPENGL_ES3_BIT = 0x40;
	const int EGL_CONTEXT_CLIENT_VERSION = 0x3098;
	const int EGL_WIDTH = 0x3057, EGL_HEIGHT = 0x3056;

	static nint s_library, s_gles;

	static nint Load(string name)
		=> NativeLibrary.TryLoad(Path.Combine(AppContext.BaseDirectory, name), out var handle) || NativeLibrary.TryLoad(name, out handle)
			? handle
			: throw new DllNotFoundException($"{name} (ANGLE) wasn't found next to the app.");
	static nint s_display, s_config, s_context, s_pbuffer;

	static delegate* unmanaged<int, nint, int*, nint> s_getPlatformDisplay;
	static delegate* unmanaged<nint, int*, int*, int> s_initialize;
	static delegate* unmanaged<nint, int*, nint*, int, int*, int> s_chooseConfig;
	static delegate* unmanaged<nint, nint, nint, int*, nint> s_createContext;
	static delegate* unmanaged<nint, nint, int*, nint> s_createPbufferSurface;
	static delegate* unmanaged<nint, nint, nint, int*, nint> s_createWindowSurface;
	static delegate* unmanaged<nint, nint, int> s_destroySurface;
	static delegate* unmanaged<nint, nint, nint, nint, int> s_makeCurrent;
	static delegate* unmanaged<nint, nint, int> s_swapBuffers;
	static delegate* unmanaged<nint, int, int> s_swapInterval;
	static delegate* unmanaged<byte*, nint> s_getProcAddress;
	static delegate* unmanaged<int> s_getError;

	public static nint Display => s_display;

	/// <summary>Loads ANGLE, makes the EGL context and Impeller's on it (once); current on the pbuffer afterwards.</summary>
	public static void EnsureContext()
	{
		if (s_context != 0)
			return;
		s_gles = Load("libGLESv2.dll");
		s_library = Load("libEGL.dll");
		s_getPlatformDisplay = (delegate* unmanaged<int, nint, int*, nint>)Export("eglGetPlatformDisplayEXT");
		s_initialize = (delegate* unmanaged<nint, int*, int*, int>)Export("eglInitialize");
		s_chooseConfig = (delegate* unmanaged<nint, int*, nint*, int, int*, int>)Export("eglChooseConfig");
		s_createContext = (delegate* unmanaged<nint, nint, nint, int*, nint>)Export("eglCreateContext");
		s_createPbufferSurface = (delegate* unmanaged<nint, nint, int*, nint>)Export("eglCreatePbufferSurface");
		s_createWindowSurface = (delegate* unmanaged<nint, nint, nint, int*, nint>)Export("eglCreateWindowSurface");
		s_destroySurface = (delegate* unmanaged<nint, nint, int>)Export("eglDestroySurface");
		s_makeCurrent = (delegate* unmanaged<nint, nint, nint, nint, int>)Export("eglMakeCurrent");
		s_swapBuffers = (delegate* unmanaged<nint, nint, int>)Export("eglSwapBuffers");
		s_swapInterval = (delegate* unmanaged<nint, int, int>)Export("eglSwapInterval");
		s_getProcAddress = (delegate* unmanaged<byte*, nint>)Export("eglGetProcAddress");
		s_getError = (delegate* unmanaged<int>)Export("eglGetError");

		int* displayAttributes = stackalloc int[] { EGL_PLATFORM_ANGLE_TYPE_ANGLE, EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE, EGL_NONE };
		var display = s_getPlatformDisplay(EGL_PLATFORM_ANGLE_ANGLE, 0, displayAttributes);
		int major, minor;
		if (display == 0 || s_initialize(display, &major, &minor) == 0)
			throw new PlatformNotSupportedException($"ANGLE couldn't initialize Direct3D 11 (EGL error 0x{s_getError():x}).");

		int* configAttributes = stackalloc int[]
		{
			EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_ALPHA_SIZE, 8, EGL_DEPTH_SIZE, 0, EGL_STENCIL_SIZE, 8,
			EGL_SURFACE_TYPE, EGL_WINDOW_BIT | EGL_PBUFFER_BIT, EGL_RENDERABLE_TYPE, EGL_OPENGL_ES3_BIT, EGL_NONE,
		};
		nint config;
		int count;
		if (s_chooseConfig(display, configAttributes, &config, 1, &count) == 0 || count == 0)
			throw new PlatformNotSupportedException("ANGLE has no RGBA8888 OpenGL ES 3 configuration.");

		int* contextAttributes = stackalloc int[] { EGL_CONTEXT_CLIENT_VERSION, 3, EGL_NONE };
		var context = s_createContext(display, config, 0, contextAttributes);
		if (context == 0)
			throw new PlatformNotSupportedException($"ANGLE couldn't create an OpenGL ES 3 context (EGL error 0x{s_getError():x}).");
		int* pbufferAttributes = stackalloc int[] { EGL_WIDTH, 1, EGL_HEIGHT, 1, EGL_NONE };
		var pbuffer = s_createPbufferSurface(display, config, pbufferAttributes);
		if (pbuffer == 0 || s_makeCurrent(display, pbuffer, pbuffer, context) == 0)
			throw new PlatformNotSupportedException("ANGLE couldn't make its context current.");

		ImpellerGraphics.EnsureCompatibleLibrary();
		var impeller = ImpellerContextCreateOpenGLESNew(ImpellerApi.Version, (nint)(delegate* unmanaged<byte*, void*, nint>)&GetProcAddress, 0);
		if (impeller.IsNull)
			throw new PlatformNotSupportedException("Impeller couldn't create an OpenGL ES context on ANGLE.");

		s_display = display;
		s_config = config;
		s_context = context;
		s_pbuffer = pbuffer;
		ImpellerGraphics.SetContext(impeller);
	}

	static nint Export(string name)
		=> NativeLibrary.TryGetExport(s_library, name, out var address) ? address : throw new EntryPointNotFoundException($"ANGLE lacks {name}.");

	[UnmanagedCallersOnly]
	static nint GetProcAddress(byte* name, void* userData)
	{
		var symbol = Marshal.PtrToStringUTF8((nint)name);
		if (symbol is null)
			return 0;
		return NativeLibrary.TryGetExport(s_gles, symbol, out var address) ? address : s_getProcAddress(name);
	}

	public static nint CreateWindowSurface(nint hwnd)
	{
		int* attributes = stackalloc int[] { EGL_NONE };
		return s_createWindowSurface(s_display, s_config, hwnd, attributes);
	}

	public static bool MakeCurrent(nint surface) => s_makeCurrent(s_display, surface, surface, s_context) != 0;

	public static void MakePbufferCurrent() => s_makeCurrent(s_display, s_pbuffer, s_pbuffer, s_context);

	public static bool SwapBuffers(nint surface) => s_swapBuffers(s_display, surface) != 0;

	public static void SwapInterval(int interval) => s_swapInterval(s_display, interval);

	public static void DestroySurface(nint surface) => s_destroySurface(s_display, surface);

	/// <summary>"OpenGL ES 3.0.0 (ANGLE ...)" and the GPU, for the log.</summary>
	public static string Describe()
	{
		var getString = (delegate* unmanaged<int, byte*>)(NativeLibrary.TryGetExport(s_gles, "glGetString", out var address) ? address : 0);
		if (getString == null)
			return "unknown";
		return $"{Marshal.PtrToStringUTF8((nint)getString(0x1F02))} ({Marshal.PtrToStringUTF8((nint)getString(0x1F01))})";
	}
}

/// <summary>
/// One window on ANGLE: an EGL window surface over the HWND (ANGLE's Direct3D 11 swap chain follows its client area).
/// The scene repaints its damage into a retained offscreen surface, whose whole frame is then drawn into the window's
/// back buffer (its contents are undefined after a swap) and presented, vsynced.
/// </summary>
sealed unsafe class AngleRenderer : IWindowsRenderer
{
	readonly ImpellerRetainedSurface _retained = new();
	nint _surface;

	AngleRenderer(nint surface) => _surface = surface;

	public WindowsRendererKind Kind => WindowsRendererKind.OpenGlEs;

	public static AngleRenderer? TryCreate(nint hwnd)
	{
		Angle.EnsureContext();
		var surface = Angle.CreateWindowSurface(hwnd);
		if (surface == 0)
		{
			WindowsRenderers.Log("ANGLE couldn't make a surface for the window.");
			return null;
		}
		Angle.MakeCurrent(surface);
		Angle.SwapInterval(1);
		return new AngleRenderer(surface);
	}

	public void Resize(int width, int height)
	{
		// ANGLE resizes the swap chain itself on the next frame; the retained surface follows the size it's given.
	}

	public bool Render(ImpellerRoot root, nint hdc, int width, int height)
	{
		if (_surface == 0 || width <= 0 || height <= 0)
			return true;
		if (!Angle.MakeCurrent(_surface))
			return false;
		var retained = _retained.Acquire(width, height, out var preserved);
		var displayList = default(ImpellerDisplayList);
		try
		{
			using var canvas = new ImpellerCanvas(RenderRect.Create(width, height));
			root.RenderFrameRetained(canvas, retained && preserved);
			if (retained)
				_retained.Draw(canvas);
			else
				displayList = canvas.TakeDisplayList();
		}
		catch
		{
			_retained.Invalidate();
			throw;
		}
		var size = new ImpellerISize { width = width, height = height };
		var surface = ImpellerSurfaceCreateWrappedFBONew(ImpellerGraphics.Context, 0, ImpellerPixelFormat.RGBA8888, &size);
		if (surface.IsNull)
		{
			if (!displayList.IsNull)
				ImpellerDisplayListRelease(displayList);
			return false;
		}
		try
		{
			if (retained)
				_retained.Present(surface);
			else
				ImpellerSurfaceDrawDisplayList(surface, displayList);
		}
		finally
		{
			if (!displayList.IsNull)
				ImpellerDisplayListRelease(displayList);
			ImpellerSurfaceRelease(surface);
		}
		return Angle.SwapBuffers(_surface);
	}

	public void Dispose()
	{
		if (_surface == 0)
			return;
		Angle.MakeCurrent(_surface);
		_retained.Dispose();
		Angle.MakePbufferCurrent();
		Angle.DestroySurface(_surface);
		_surface = 0;
	}
}
