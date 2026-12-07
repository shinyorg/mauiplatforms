using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Maui.Platform.Skia.Web.Interop;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Web;

/// <summary>Which GPU path (if any) draws the canvas.</summary>
public enum WebRenderBackend
{
	/// <summary>Skia's Graphite over WebGPU (Dawn's emdawnwebgpu port).</summary>
	WebGpu,
	/// <summary>Skia's Ganesh over WebGL2.</summary>
	WebGl,
	/// <summary>Skia on the CPU, copied onto a 2D canvas each frame.</summary>
	Raster,
}

/// <summary>Draws a window's scene into the page's canvas, one frame at a time.</summary>
[SupportedOSPlatform("browser")]
internal interface IWebRenderer : IDisposable
{
	WebRenderBackend Backend { get; }

	/// <summary>Draws a frame <paramref name="width"/> by <paramref name="height"/> device pixels with <paramref name="draw"/>. False when the backend failed.</summary>
	bool Render(Action<SKCanvas> draw, int width, int height);
}

/// <summary>
/// Graphite over WebGPU. The context and recorder live as long as the page (Dawn on WebAssembly can't wait for GPU
/// work from inside a managed call, so it can't be torn down with work in flight); each frame wraps the canvas's
/// current texture in a surface, records the scene into it, and submits without waiting.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuRenderer : IWebRenderer
{
	readonly SKGraphiteContext _context;
	readonly SKGraphiteRecorder _recorder;
	readonly SKGraphiteImageCache _images = new();
	readonly SKColorType _colorType;

	WebGpuRenderer(SKGraphiteContext context, SKColorType colorType)
	{
		_context = context;
		_colorType = colorType;
		// Raster images (decoded bitmaps, glyph images) upload to GPU textures the first time they're drawn.
		_recorder = context.CreateRecorder(-1, (recorder, image, mipmapped) => _images.FindOrCreate(recorder, image, mipmapped), null)
			?? throw new InvalidOperationException("SKGraphiteContext.CreateRecorder returned null.");
	}

	public WebRenderBackend Backend => WebRenderBackend.WebGpu;

	public static async Task<WebGpuRenderer?> CreateAsync()
	{
		using var handles = await SkiaWebJs.InitWebGpu();
		if (handles is null)
			return null;
		using var backend = new SKGraphiteDawnBackendContext
		{
			WgpuInstance = handles.GetPropertyAsInt32("instance"),
			WgpuDevice = handles.GetPropertyAsInt32("device"),
			WgpuQueue = handles.GetPropertyAsInt32("queue"),
		};
		var context = SKGraphiteContext.CreateDawn(backend);
		if (context is null)
			return null;
		return new WebGpuRenderer(context, handles.GetPropertyAsBoolean("bgra") ? SKColorType.Bgra8888 : SKColorType.Rgba8888);
	}

	public bool Render(Action<SKCanvas> draw, int width, int height)
	{
		var texture = SkiaWebJs.AcquireTexture();
		try
		{
			using var backendTexture = SKGraphiteBackendTexture.CreateDawn(texture);
			if (backendTexture is null || !backendTexture.IsValid)
				return false;
			using var surface = SKSurface.Create(_recorder, backendTexture, _colorType);
			if (surface is null)
				return false;
			draw(surface.Canvas);
			using var recording = _recorder.Snap();
			if (recording is null || _context.InsertRecording(recording) != SKGraphiteInsertStatus.Success)
				return false;
			_context.Submit(new SKGraphiteSubmitInfo { Sync = false });
			_context.CheckAsyncWorkCompletion();
			return true;
		}
		finally
		{
			SkiaWebJs.ReleaseTexture(texture);
		}
	}

	public void Dispose()
	{
		// Kept for the page's lifetime: see the class remarks.
	}
}

/// <summary>Ganesh over WebGL2, the path SkiaSharp's Blazor views use.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGlRenderer : IWebRenderer
{
	readonly GRContext _context;
	readonly int _framebuffer;
	readonly int _stencil;

	WebGlRenderer(GRContext context, int framebuffer, int stencil)
	{
		_context = context;
		_framebuffer = framebuffer;
		_stencil = stencil;
	}

	public WebRenderBackend Backend => WebRenderBackend.WebGl;

	public static WebGlRenderer? Create()
	{
		using var info = SkiaWebJs.InitWebGl();
		if (info is null)
			return null;
		using var glInterface = GRGlInterface.Create();
		if (glInterface is null)
			return null;
		var context = GRContext.CreateGl(glInterface);
		return context is null ? null : new WebGlRenderer(context, info.GetPropertyAsInt32("fbo"), info.GetPropertyAsInt32("stencil"));
	}

	public bool Render(Action<SKCanvas> draw, int width, int height)
	{
		SkiaWebJs.MakeGlCurrent();
		_context.ResetContext();
		using var target = new GRBackendRenderTarget(width, height, 0, _stencil, new GRGlFramebufferInfo((uint)_framebuffer, SKColorType.Rgba8888.ToGlSizedFormat()));
		using var surface = SKSurface.Create(_context, target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888);
		if (surface is null)
			return false;
		draw(surface.Canvas);
		surface.Flush();
		_context.Flush();
		return true;
	}

	public void Dispose() => _context.Dispose();
}

/// <summary>The CPU: always works, slowest at high resolutions.</summary>
[SupportedOSPlatform("browser")]
internal sealed class RasterRenderer : IWebRenderer
{
	SKSurface? _surface;
	SKImageInfo _info;

	public WebRenderBackend Backend => WebRenderBackend.Raster;

	public bool Render(Action<SKCanvas> draw, int width, int height)
	{
		if (_surface is null || _info.Width != width || _info.Height != height)
		{
			_surface?.Dispose();
			_info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
			_surface = SKSurface.Create(_info);
		}
		if (_surface is null)
			return false;
		draw(_surface.Canvas);
		using var pixmap = _surface.PeekPixels();
		unsafe
		{
			var span = new Span<byte>((void*)pixmap.GetPixels(), pixmap.BytesSize);
			SkiaWebJs.PresentRaster(span, width, height);
		}
		return true;
	}

	public void Dispose() => _surface?.Dispose();
}
