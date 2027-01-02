using System.Runtime.InteropServices;
using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller.Windows.Rendering;

/// <summary>
/// The process's OpenGL ES context on ANGLE (libEGL.dll / libGLESv2.dll next to the executable) and the Impeller context
/// on it, shared by every window: one EGL display on Direct3D 11 (the hardware device, else WARP, Direct3D's CPU
/// rasterizer, which also covers VMs without a GPU driver), one ES 3 context that each window's EGL window surface is
/// made current with while it draws, and a 1×1 pbuffer that keeps it current when no window surface is (snapshots,
/// textures made before the first frame). Everything runs on the UI thread.
/// </summary>
internal static unsafe class WindowsAngle
{
	const int EGL_NONE = 0x3038;
	const int EGL_RED_SIZE = 0x3024;
	const int EGL_GREEN_SIZE = 0x3023;
	const int EGL_BLUE_SIZE = 0x3022;
	const int EGL_ALPHA_SIZE = 0x3021;
	const int EGL_DEPTH_SIZE = 0x3025;
	const int EGL_STENCIL_SIZE = 0x3026;
	const int EGL_SURFACE_TYPE = 0x3033;
	const int EGL_RENDERABLE_TYPE = 0x3040;
	const int EGL_WINDOW_BIT = 0x0004;
	const int EGL_PBUFFER_BIT = 0x0001;
	const int EGL_OPENGL_ES2_BIT = 0x0004;
	const int EGL_OPENGL_ES3_BIT = 0x0040;
	const int EGL_CONTEXT_CLIENT_VERSION = 0x3098;
	const int EGL_WIDTH = 0x3057;
	const int EGL_HEIGHT = 0x3056;
	const int EGL_VENDOR = 0x3053;
	const int EGL_VERSION = 0x3054;
	const int EGL_EXTENSIONS = 0x3055;

	// EGL_ANGLE_platform_angle(_d3d)
	const int EGL_PLATFORM_ANGLE_ANGLE = 0x3202;
	const int EGL_PLATFORM_ANGLE_TYPE_ANGLE = 0x3203;
	const int EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE = 0x3208;
	const int EGL_PLATFORM_ANGLE_DEVICE_TYPE_ANGLE = 0x3209;
	const int EGL_PLATFORM_ANGLE_DEVICE_TYPE_HARDWARE_ANGLE = 0x320A;
	const int EGL_PLATFORM_ANGLE_DEVICE_TYPE_D3D_WARP_ANGLE = 0x320B;
	// Lets ANGLE submit work and trim memory when the app is suspended (Flutter's Windows embedder sets it too).
	const int EGL_PLATFORM_ANGLE_ENABLE_AUTOMATIC_TRIM_ANGLE = 0x320F;

	static nint s_egl;
	static nint s_gles;
	static nint s_display;
	static nint s_config;
	static nint s_context;
	static nint s_pbuffer;
	static nint s_current;

	static delegate* unmanaged<byte*, nint> s_getProcAddress;
	static delegate* unmanaged<int, nint, int*, nint> s_getPlatformDisplayExt;
	static delegate* unmanaged<nint, int*, int*, int> s_initialize;
	static delegate* unmanaged<nint, int> s_terminate;
	static delegate* unmanaged<nint, int*, nint*, int, int*, int> s_chooseConfig;
	static delegate* unmanaged<nint, nint, nint, int*, nint> s_createContext;
	static delegate* unmanaged<nint, nint, int*, nint> s_createPbufferSurface;
	static delegate* unmanaged<nint, nint, nint, int*, nint> s_createWindowSurface;
	static delegate* unmanaged<nint, nint, int> s_destroySurface;
	static delegate* unmanaged<nint, nint, nint, nint, int> s_makeCurrent;
	static delegate* unmanaged<nint, nint, int> s_swapBuffers;
	static delegate* unmanaged<nint, int, int> s_swapInterval;
	static delegate* unmanaged<int> s_getError;
	static delegate* unmanaged<nint, int, byte*> s_queryString;

	/// <summary>Whether the EGL and Impeller contexts exist.</summary>
	public static bool IsReady => s_context != 0 && ImpellerGraphics.HasContext;

	/// <summary>"ANGLE (Direct3D 11, hardware): OpenGL ES 3.0.0 (ANGLE 2.1...)", for the log.</summary>
	public static string Description { get; private set; } = "";

	/// <summary>Why the context couldn't be made, or null.</summary>
	public static string? Failure { get; private set; }

	/// <summary>Makes the EGL display, the context and Impeller's GLES context on it, once; false when ANGLE can't.</summary>
	public static bool EnsureContext()
	{
		if (IsReady)
			return true;
		if (Failure is not null)
			return false;
		try
		{
			CreateContext();
			return true;
		}
		catch (Exception ex) when (ex is PlatformNotSupportedException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
		{
			Failure = ex.Message;
			return false;
		}
	}

	static void CreateContext()
	{
		var directory = AppContext.BaseDirectory;
		// libGLESv2.dll first: libEGL.dll imports it, and loading it by its full path keeps another copy on PATH out.
		s_gles = LoadLibrary(Path.Combine(directory, "libGLESv2.dll"), "libGLESv2.dll");
		s_egl = LoadLibrary(Path.Combine(directory, "libEGL.dll"), "libEGL.dll");
		s_getProcAddress = (delegate* unmanaged<byte*, nint>)Export(s_egl, "eglGetProcAddress");
		s_initialize = (delegate* unmanaged<nint, int*, int*, int>)Export(s_egl, "eglInitialize");
		s_terminate = (delegate* unmanaged<nint, int>)Export(s_egl, "eglTerminate");
		s_chooseConfig = (delegate* unmanaged<nint, int*, nint*, int, int*, int>)Export(s_egl, "eglChooseConfig");
		s_createContext = (delegate* unmanaged<nint, nint, nint, int*, nint>)Export(s_egl, "eglCreateContext");
		s_createPbufferSurface = (delegate* unmanaged<nint, nint, int*, nint>)Export(s_egl, "eglCreatePbufferSurface");
		s_createWindowSurface = (delegate* unmanaged<nint, nint, nint, int*, nint>)Export(s_egl, "eglCreateWindowSurface");
		s_destroySurface = (delegate* unmanaged<nint, nint, int>)Export(s_egl, "eglDestroySurface");
		s_makeCurrent = (delegate* unmanaged<nint, nint, nint, nint, int>)Export(s_egl, "eglMakeCurrent");
		s_swapBuffers = (delegate* unmanaged<nint, nint, int>)Export(s_egl, "eglSwapBuffers");
		s_swapInterval = (delegate* unmanaged<nint, int, int>)Export(s_egl, "eglSwapInterval");
		s_getError = (delegate* unmanaged<int>)Export(s_egl, "eglGetError");
		s_queryString = (delegate* unmanaged<nint, int, byte*>)Export(s_egl, "eglQueryString");
		s_getPlatformDisplayExt = (delegate* unmanaged<int, nint, int*, nint>)ProcAddress("eglGetPlatformDisplayEXT");
		if (s_getPlatformDisplayExt == null)
			throw new PlatformNotSupportedException("libEGL.dll has no eglGetPlatformDisplayEXT: it isn't ANGLE.");

		var forced = Environment.GetEnvironmentVariable("MAUI_IMPELLER_ANGLE")?.Trim().ToLowerInvariant();
		var devices = forced == "warp"
			? new[] { EGL_PLATFORM_ANGLE_DEVICE_TYPE_D3D_WARP_ANGLE }
			: [EGL_PLATFORM_ANGLE_DEVICE_TYPE_HARDWARE_ANGLE, EGL_PLATFORM_ANGLE_DEVICE_TYPE_D3D_WARP_ANGLE];
		var display = devices.Select(TryInitialize).FirstOrDefault(d => d.Display != 0);
		if (display.Display == 0)
			throw new PlatformNotSupportedException($"ANGLE couldn't start Direct3D 11 (EGL error 0x{s_getError():X4}).");
		s_display = display.Display;

		int* attributes = stackalloc int[]
		{
			EGL_RENDERABLE_TYPE, EGL_OPENGL_ES3_BIT,
			EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_ALPHA_SIZE, 8,
			EGL_DEPTH_SIZE, 0, EGL_STENCIL_SIZE, 8,
			EGL_SURFACE_TYPE, EGL_WINDOW_BIT | EGL_PBUFFER_BIT,
			EGL_NONE,
		};
		nint config;
		int count;
		if (s_chooseConfig(s_display, attributes, &config, 1, &count) == 0 || count == 0)
		{
			// Direct3D 11 below feature level 10 has no ES 3: ES 2 with extensions is enough for Impeller.
			attributes[1] = EGL_OPENGL_ES2_BIT;
			if (s_chooseConfig(s_display, attributes, &config, 1, &count) == 0 || count == 0)
				throw new PlatformNotSupportedException("ANGLE has no RGBA8888 configuration with a stencil buffer.");
		}
		s_config = config;

		int* contextAttributes = stackalloc int[] { EGL_CONTEXT_CLIENT_VERSION, 3, EGL_NONE };
		var context = s_createContext(s_display, s_config, 0, contextAttributes);
		if (context == 0)
		{
			contextAttributes[1] = 2;
			context = s_createContext(s_display, s_config, 0, contextAttributes);
		}
		if (context == 0)
			throw new PlatformNotSupportedException($"ANGLE couldn't create an OpenGL ES context (EGL error 0x{s_getError():X4}).");

		int* pbufferAttributes = stackalloc int[] { EGL_WIDTH, 1, EGL_HEIGHT, 1, EGL_NONE };
		var pbuffer = s_createPbufferSurface(s_display, s_config, pbufferAttributes);
		if (pbuffer == 0 || s_makeCurrent(s_display, pbuffer, pbuffer, context) == 0)
			throw new PlatformNotSupportedException($"ANGLE couldn't make its context current (EGL error 0x{s_getError():X4}).");
		s_context = context;
		s_pbuffer = pbuffer;
		s_current = pbuffer;

		ImpellerGraphics.EnsureCompatibleLibrary();
		var impeller = ImpellerContextCreateOpenGLESNew(ImpellerApi.Version, (nint)(delegate* unmanaged<byte*, void*, nint>)&GetProcAddress, 0);
		if (impeller.IsNull)
			throw new PlatformNotSupportedException("Impeller couldn't create an OpenGL ES context on ANGLE.");
		ImpellerGraphics.SetContext(impeller);
		ImpellerContextRelease(impeller);

		Description = $"ANGLE (Direct3D 11, {display.Kind}): {GlString(0x1F02)} ({GlString(0x1F01)})";
	}

	static (nint Display, string Kind) TryInitialize(int deviceType)
	{
		int* attributes = stackalloc int[]
		{
			EGL_PLATFORM_ANGLE_TYPE_ANGLE, EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE,
			EGL_PLATFORM_ANGLE_DEVICE_TYPE_ANGLE, deviceType,
			EGL_PLATFORM_ANGLE_ENABLE_AUTOMATIC_TRIM_ANGLE, 1,
			EGL_NONE,
		};
		var display = s_getPlatformDisplayExt(EGL_PLATFORM_ANGLE_ANGLE, 0, attributes);
		if (display == 0)
			return (0, "");
		int major, minor;
		if (s_initialize(display, &major, &minor) == 0)
			return (0, "");
		return (display, deviceType == EGL_PLATFORM_ANGLE_DEVICE_TYPE_D3D_WARP_ANGLE ? "WARP" : "hardware");
	}

	static nint LoadLibrary(string path, string name)
	{
		if (NativeLibrary.TryLoad(path, out var handle))
			return handle;
		if (NativeLibrary.TryLoad(name, out handle))
			return handle;
		throw new DllNotFoundException($"{name} (ANGLE) wasn't found next to the executable.");
	}

	static nint Export(nint library, string name)
		=> NativeLibrary.TryGetExport(library, name, out var address) ? address : throw new EntryPointNotFoundException($"{name} isn't exported by ANGLE.");

	static nint ProcAddress(string name)
	{
		var bytes = System.Text.Encoding.ASCII.GetBytes(name + "\0");
		fixed (byte* p = bytes)
			return s_getProcAddress(p);
	}

	static string GlString(int name)
	{
		if (!NativeLibrary.TryGetExport(s_gles, "glGetString", out var address))
			return "";
		var value = ((delegate* unmanaged<int, byte*>)address)(name);
		return value == null ? "" : Marshal.PtrToStringUTF8((nint)value) ?? "";
	}

	/// <summary>GL functions for Impeller: libGLESv2.dll's exports, else eglGetProcAddress (extensions).</summary>
	[UnmanagedCallersOnly]
	static nint GetProcAddress(byte* name, void* userData)
	{
		var symbol = Marshal.PtrToStringUTF8((nint)name);
		if (symbol is null)
			return 0;
		return NativeLibrary.TryGetExport(s_gles, symbol, out var address) ? address : s_getProcAddress(name);
	}

	/// <summary>An EGL window surface on <paramref name="hwnd"/>'s client area, or 0.</summary>
	public static nint CreateWindowSurface(nint hwnd)
	{
		if (!EnsureContext())
			return 0;
		int* attributes = stackalloc int[] { EGL_NONE };
		var surface = s_createWindowSurface(s_display, s_config, hwnd, attributes);
		if (surface == 0)
			WindowsRenderers.Log($"eglCreateWindowSurface failed (EGL error 0x{s_getError():X4}).");
		return surface;
	}

	public static void DestroySurface(nint surface)
	{
		if (surface == 0 || s_display == 0)
			return;
		if (s_current == surface)
			MakePbufferCurrent();
		s_destroySurface(s_display, surface);
	}

	/// <summary>Makes the context current on a window's surface, with vsync; false when EGL refuses (device lost).</summary>
	public static bool MakeCurrent(nint surface)
	{
		if (s_current == surface)
			return true;
		if (s_makeCurrent(s_display, surface, surface, s_context) == 0)
			return false;
		s_current = surface;
		s_swapInterval(s_display, 1);
		return true;
	}

	/// <summary>Keeps the context current without a window (a surface is going away, or work outside a frame).</summary>
	public static void MakePbufferCurrent()
	{
		if (s_display == 0 || s_pbuffer == 0 || s_current == s_pbuffer)
			return;
		s_makeCurrent(s_display, s_pbuffer, s_pbuffer, s_context);
		s_current = s_pbuffer;
	}

	/// <summary>Makes sure some surface is current (snapshots between frames: any surface will do for offscreen work).</summary>
	public static void EnsureCurrent()
	{
		if (s_current == 0)
			MakePbufferCurrent();
	}

	public static bool SwapBuffers(nint surface) => s_swapBuffers(s_display, surface) != 0;

	public static int LastError => s_getError == null ? 0 : s_getError();
}

/// <summary>
/// Draws one window: an EGL window surface on its HWND, and the window's last frame in a retained offscreen surface that
/// the scene repaints only its damage into before the whole frame is copied to the window (the swap chain's buffers
/// don't keep their contents). The host calls <see cref="Render"/> from WM_PAINT and <see cref="Resize"/> from WM_SIZE.
/// </summary>
sealed unsafe class WindowsImpellerRenderer : IDisposable
{
	readonly ImpellerRetainedSurface _retained = new();
	nint _surface;

	WindowsImpellerRenderer(nint surface) => _surface = surface;

	public static WindowsImpellerRenderer? TryCreate(nint hwnd)
	{
		var surface = WindowsAngle.CreateWindowSurface(hwnd);
		if (surface == 0)
		{
			if (WindowsAngle.Failure is { } failure)
				WindowsRenderers.Log($"{failure} This window can't be drawn: Impeller needs OpenGL ES (ANGLE's libEGL.dll and libGLESv2.dll next to the executable).");
			return null;
		}
		if (!s_logged)
		{
			s_logged = true;
			WindowsRenderers.Log($"Drawing with Impeller OpenGL ES on {WindowsAngle.Description}");
		}
		return new WindowsImpellerRenderer(surface);
	}

	static bool s_logged;

	/// <summary>The client area changed size; ANGLE resizes the swap chain itself at the next swap.</summary>
	public void Resize(int width, int height) => _retained.Invalidate();

	/// <summary>Draws a frame of <paramref name="root"/> and presents it; false when the surface stopped working.</summary>
	public bool Render(ImpellerRoot root, int width, int height)
	{
		if (_surface == 0 || width <= 0 || height <= 0)
			return _surface != 0;
		if (!WindowsAngle.MakeCurrent(_surface))
			return false;
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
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
		catch (Exception ex)
		{
			_retained.Invalidate();
			ImpellerDiagnostics.ReportUnhandled("frame", ex);
		}

		// Always presented: WM_PAINT also comes for exposure, and the swap chain's back buffer is undefined.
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
			else if (!displayList.IsNull)
				ImpellerSurfaceDrawDisplayList(surface, displayList);
		}
		finally
		{
			if (!displayList.IsNull)
				ImpellerDisplayListRelease(displayList);
			ImpellerSurfaceRelease(surface);
		}
		if (!WindowsAngle.SwapBuffers(_surface))
		{
			WindowsRenderers.Log($"eglSwapBuffers failed (EGL error 0x{WindowsAngle.LastError:X4}).");
			return false;
		}
		ImpellerFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
		return true;
	}

	public void Dispose()
	{
		if (_surface == 0)
			return;
		WindowsAngle.MakeCurrent(_surface);
		_retained.Dispose();
		WindowsAngle.DestroySurface(_surface);
		_surface = 0;
	}
}

static class WindowsRenderers
{
	public static void Log(string message) => Console.Error.WriteLine("[maui-impeller] " + message);
}
