using Microsoft.Maui.Platform.Skia.Windows.Interop;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Windows.Rendering;

/// <summary>
/// Skia Ganesh on desktop OpenGL through WGL: the window's own DC (the class has CS_OWNDC) gets a double-buffered RGBA
/// pixel format, a GL context of its own and a Skia context over it; each frame draws into the default framebuffer and
/// SwapBuffers presents it (vsynced through WGL_EXT_swap_control when the driver has it).
/// </summary>
sealed unsafe class WglRenderer : IWindowsRenderer
{
	const uint GlRgba8 = 0x8058;

	readonly nint _hwnd;
	readonly nint _hdc;
	nint _glContext;
	GRContext? _context;
	GRGlInterface? _interface;

	WglRenderer(nint hwnd, nint hdc, nint glContext, GRGlInterface glInterface, GRContext context)
	{
		_hwnd = hwnd;
		_hdc = hdc;
		_glContext = glContext;
		_interface = glInterface;
		_context = context;
	}

	public WindowsRendererKind Kind => WindowsRendererKind.OpenGl;

	public static WglRenderer? TryCreate(nint hwnd)
	{
		var hdc = User32.GetDC(hwnd);
		if (hdc == 0)
			return null;
		var descriptor = new PIXELFORMATDESCRIPTOR
		{
			Size = (ushort)sizeof(PIXELFORMATDESCRIPTOR),
			Version = 1,
			Flags = WinApi.PFD_DRAW_TO_WINDOW | WinApi.PFD_SUPPORT_OPENGL | WinApi.PFD_DOUBLEBUFFER,
			ColorBits = 32,
			AlphaBits = 8,
			StencilBits = 8,
		};
		var format = Gdi32.ChoosePixelFormat(hdc, &descriptor);
		// A window's pixel format can be set once; a window that tried Direct3D first never had one.
		if (format == 0 || Gdi32.SetPixelFormat(hdc, format, &descriptor) == 0)
			return Fail(hwnd, hdc, 0, "no OpenGL pixel format");

		var glContext = OpenGl32.wglCreateContext(hdc);
		if (glContext == 0 || OpenGl32.wglMakeCurrent(hdc, glContext) == 0)
			return Fail(hwnd, hdc, glContext, "wglCreateContext failed");

		// Skia's native interface loads GL 1.1 from opengl32 and the rest through wglGetProcAddress.
		var glInterface = GRGlInterface.Create() ?? GRGlInterface.CreateOpenGl(GetProcAddress);
		if (glInterface is null || !glInterface.Validate())
			return Fail(hwnd, hdc, glContext, "Skia could not load the OpenGL functions");
		var context = GRContext.CreateGl(glInterface);
		if (context is null)
			return Fail(hwnd, hdc, glContext, "Skia could not create an OpenGL context");

		return new WglRenderer(hwnd, hdc, glContext, glInterface, context) { _vsync = EnableVsync() };
	}

	static WglRenderer? Fail(nint hwnd, nint hdc, nint glContext, string reason)
	{
		WindowsRenderers.Log("OpenGL: " + reason + ".");
		if (glContext != 0)
		{
			OpenGl32.wglMakeCurrent(0, 0);
			OpenGl32.wglDeleteContext(glContext);
		}
		User32.ReleaseDC(hwnd, hdc);
		return null;
	}

	static nint s_opengl32;

	static nint GetProcAddress(string name)
	{
		var address = OpenGl32.wglGetProcAddress(name);
		// wglGetProcAddress returns 0, 1, 2, 3 or -1 for functions opengl32 exports itself (GL 1.1).
		if (address is >= -1 and <= 3)
		{
			if (s_opengl32 == 0)
				s_opengl32 = Kernel32.LoadLibraryW(OpenGl32.Lib);
			address = Kernel32.GetProcAddress(s_opengl32, name);
		}
		return address;
	}

	/// <summary>SwapBuffers waits for vblank when the driver has WGL_EXT_swap_control; otherwise frames are paced with DwmFlush.</summary>
	static bool EnableVsync()
	{
		var swapInterval = OpenGl32.wglGetProcAddress("wglSwapIntervalEXT");
		return swapInterval is not (>= -1 and <= 3) && ((delegate* unmanaged[Stdcall]<int, int>)swapInterval)(1) != 0;
	}

	bool _vsync;
	readonly SkiaRetainedSurface _retained = new();

	public void Resize(int width, int height)
	{
		// The default framebuffer follows the window; Skia only needs a render target of the new size next frame.
	}

	public bool Render(SkiaRoot root, nint hdc, int width, int height)
	{
		if (_context is null || width <= 0 || height <= 0)
			return true;
		if (OpenGl32.wglMakeCurrent(_hdc, _glContext) == 0)
			return false;
		// The scene repaints its damage into a texture that keeps the last frame, then the whole texture is drawn into
		// the back buffer, whose contents are undefined after a swap.
		var context = _context;
		var offscreen = _retained.Acquire(width, height, info => SKSurface.Create(context, true, info, 0, GRSurfaceOrigin.BottomLeft), out var preserved);
		if (offscreen is not null)
			WindowsRenderers.DrawRetained(root, _retained, offscreen, preserved);
		using var target = new GRBackendRenderTarget(width, height, 0, 8, new GRGlFramebufferInfo(0, GlRgba8));
		using var surface = SKSurface.Create(_context, target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888);
		if (surface is null)
			return false;
		if (offscreen is not null)
			_retained.Present(surface.Canvas);
		else
			root.RenderFrame(surface.Canvas);
		surface.Flush();
		_context.Flush();
		Gdi32.SwapBuffers(_hdc);
		if (!_vsync)
			Dwmapi.DwmFlush();
		return true;
	}

	public void Dispose()
	{
		if (_glContext == 0)
			return;
		OpenGl32.wglMakeCurrent(_hdc, _glContext);
		// With the GL context current, so Skia frees its GPU resources.
		_retained.Dispose();
		_context?.Dispose();
		_context = null;
		_interface?.Dispose();
		_interface = null;
		OpenGl32.wglMakeCurrent(0, 0);
		OpenGl32.wglDeleteContext(_glContext);
		_glContext = 0;
		User32.ReleaseDC(_hwnd, _hdc);
	}
}
