using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Maui.Platform.Skia.Media;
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

/// <summary>
/// Draws a frame onto a canvas whose pixels may still be the last frame's: the bool says whether they are (false: draw
/// everything). Returns what was repainted.
/// </summary>
internal delegate SkiaFrameDamage WebFrameDraw(SKCanvas canvas, bool contentPreserved);

/// <summary>Draws a window's scene into the page's canvas, one frame at a time.</summary>
[SupportedOSPlatform("browser")]
internal interface IWebRenderer : IDisposable
{
	WebRenderBackend Backend { get; }

	/// <summary>
	/// Draws a frame <paramref name="width"/> by <paramref name="height"/> device pixels with <paramref name="draw"/>,
	/// into a surface that keeps the last frame (the GPU paths copy it to the canvas afterwards). False when the
	/// backend failed.
	/// </summary>
	bool Render(WebFrameDraw draw, int width, int height);
}

/// <summary>
/// Graphite over WebGPU. The context and recorder live as long as the page (Dawn on WebAssembly can't wait for GPU
/// work from inside a managed call, so it can't be torn down with work in flight); each frame wraps the canvas's
/// current texture in a surface, records the scene into it, and submits without waiting.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuRenderer : IWebRenderer, ISkiaGpuFrame
{
	readonly SKGraphiteContext _context;
	readonly SKGraphiteRecorder _recorder;
	readonly SKGraphiteImageCache _images = new();
	readonly SKColorType _colorType;
	readonly List<Action> _completed = new();
	// The last frame: a canvas texture's contents don't survive the frame.
	readonly SkiaRetainedSurface _retained = new();
	// Validation errors are reported asynchronously, after the frame that caused them: each frame compares the device's
	// count with the last one seen, and gives up once enough frames have brought new errors.
	int _errorsSeen;
	int _failingFrames;
	const int MaxFailingFrames = 3;

	WebGpuRenderer(SKGraphiteContext context, SKColorType colorType)
	{
		_context = context;
		_colorType = colorType;
		_retained.ColorType = colorType;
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

	public bool Render(WebFrameDraw draw, int width, int height)
	{
		// The browser rejecting our command buffers (Safari does, on most frames, for Graphite's) drops those frames, and
		// the canvas blinks between them and empty ones: report the backend failed, and the host draws with the next.
		var errors = SkiaWebJs.WebGpuErrorCount();
		if (errors > _errorsSeen)
		{
			_errorsSeen = errors;
			if (++_failingFrames >= MaxFailingFrames)
				return false;
		}

		var offscreen = _retained.Acquire(width, height, info => SKSurface.Create(_recorder, info), out var preserved);
		if (offscreen is null)
			return false;
		SkiaFrameDamage damage;
		try
		{
			using (SkiaGpuFrame.Enter(this))
				damage = draw(offscreen.Canvas, preserved);
		}
		catch
		{
			_retained.Invalidate();
			throw;
		}
		if (damage.IsEmpty)
		{
			// Nothing changed: the canvas keeps showing the last presented texture.
			using var nothing = _recorder.Snap();
			if (nothing is not null)
				_context.InsertRecording(nothing);
			RunCompleted(_completed);
			return true;
		}

		var texture = SkiaWebJs.AcquireTexture();
		try
		{
			using var backendTexture = SKGraphiteBackendTexture.CreateDawn(texture);
			if (backendTexture is null || !backendTexture.IsValid)
				return false;
			using var surface = SKSurface.Create(_recorder, backendTexture, _colorType);
			if (surface is null)
				return false;
			_retained.Present(surface.Canvas);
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
			RunCompleted(_completed);
		}
	}

	public SkiaExternalTextureKind TextureKind => SkiaExternalTextureKind.Dawn;

	/// <summary>A WGPUTexture (imported into Dawn by the media module) as an image on this frame's recorder.</summary>
	public SKImage? Wrap(in SkiaExternalTexture texture)
	{
		if (texture.Kind != SkiaExternalTextureKind.Dawn || texture.Handle == 0)
			return null;
		using var backendTexture = SKGraphiteBackendTexture.CreateDawn(texture.Handle);
		if (backendTexture is not { IsValid: true })
			return null;
		return SKImage.FromTexture(_recorder, backendTexture, texture.ColorType, SKAlphaType.Premul);
	}

	// Dawn keeps what submitted work samples alive itself: releasing ours once the frame is submitted is safe.
	public void OnCompleted(Action release) => _completed.Add(release);

	internal static void RunCompleted(List<Action> completed)
	{
		if (completed.Count == 0)
			return;
		var actions = completed.ToArray();
		completed.Clear();
		foreach (var action in actions)
		{
			try
			{
				action();
			}
			catch (Exception ex)
			{
				SkiaDiagnostics.ReportUnhandled("GPU frame completion", ex);
			}
		}
	}

	public void Dispose()
	{
		// Kept for the page's lifetime: see the class remarks.
	}
}

/// <summary>Ganesh over WebGL2, the path SkiaSharp's Blazor views use.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGlRenderer : IWebRenderer, ISkiaGpuFrame
{
	readonly GRContext _context;
	readonly int _framebuffer;
	readonly int _stencil;
	readonly List<Action> _completed = new();
	// The last frame: the drawing buffer isn't preserved (preserveDrawingBuffer: false).
	readonly SkiaRetainedSurface _retained = new();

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

	public bool Render(WebFrameDraw draw, int width, int height)
	{
		SkiaWebJs.MakeGlCurrent();
		_context.ResetContext();
		var offscreen = _retained.Acquire(width, height, info => SKSurface.Create(_context, true, info, 0, GRSurfaceOrigin.BottomLeft), out var preserved);
		if (offscreen is null)
			return false;
		try
		{
			SkiaFrameDamage damage;
			try
			{
				using (SkiaGpuFrame.Enter(this))
					damage = draw(offscreen.Canvas, preserved);
			}
			catch
			{
				_retained.Invalidate();
				throw;
			}
			// The canvas shows the last frame until something draws into the drawing buffer again.
			if (!damage.IsEmpty)
			{
				using var target = new GRBackendRenderTarget(width, height, 0, _stencil, new GRGlFramebufferInfo((uint)_framebuffer, SKColorType.Rgba8888.ToGlSizedFormat()));
				using var surface = SKSurface.Create(_context, target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888);
				if (surface is null)
					return false;
				_retained.Present(surface.Canvas);
				surface.Flush();
			}
			_context.Flush();
		}
		finally
		{
			WebGpuRenderer.RunCompleted(_completed);
		}
		return true;
	}

	public SkiaExternalTextureKind TextureKind => SkiaExternalTextureKind.Gl;

	/// <summary>A GL texture name (uploaded by the media module, which changes GL state behind Skia's back) as an image.</summary>
	public SKImage? Wrap(in SkiaExternalTexture texture)
	{
		if (texture.Kind != SkiaExternalTextureKind.Gl || texture.Handle == 0 || texture.Width <= 0 || texture.Height <= 0)
			return null;
		_context.ResetContext();
		// GL_TEXTURE_2D, GL_RGBA8.
		using var backendTexture = new GRBackendTexture(texture.Width, texture.Height, false, new GRGlTextureInfo(0x0DE1, (uint)texture.Handle, 0x8058));
		return SKImage.FromTexture(_context, backendTexture, texture.Origin, texture.ColorType, SKAlphaType.Premul);
	}

	// WebGL runs commands in order: the texture can be reused for the next frame's upload.
	public void OnCompleted(Action release) => _completed.Add(release);

	public void Dispose()
	{
		_retained.Dispose();
		_context.Dispose();
	}
}

/// <summary>The CPU: always works, slowest at high resolutions.</summary>
[SupportedOSPlatform("browser")]
internal sealed class RasterRenderer : IWebRenderer
{
	SKSurface? _surface;
	SKImageInfo _info;

	public WebRenderBackend Backend => WebRenderBackend.Raster;

	bool _valid;

	public bool Render(WebFrameDraw draw, int width, int height)
	{
		if (_surface is null || _info.Width != width || _info.Height != height)
		{
			_surface?.Dispose();
			_info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
			_surface = SKSurface.Create(_info);
			_valid = false;
		}
		if (_surface is null)
			return false;
		// The bitmap keeps its pixels between frames, and so does the 2D canvas: only the damage is drawn and copied.
		SkiaFrameDamage damage;
		var preserved = _valid;
		_valid = false;
		damage = draw(_surface.Canvas, preserved);
		_valid = true;
		if (damage.IsEmpty)
			return true;
		using var pixmap = _surface.PeekPixels();
		var rows = damage.IsFull ? new SKRectI(0, 0, width, height) : SKRectI.Intersect(damage.Bounds, new SKRectI(0, 0, width, height));
		if (rows.IsEmpty)
			return true;
		unsafe
		{
			// Whole rows from the damage's top to its bottom; the canvas copies only the damaged columns of them.
			var start = (byte*)pixmap.GetPixels() + rows.Top * pixmap.RowBytes;
			var span = new Span<byte>(start, rows.Height * pixmap.RowBytes);
			SkiaWebJs.PresentRaster(span, width, height, rows.Left, rows.Top, rows.Width, rows.Height);
		}
		return true;
	}

	public void Dispose() => _surface?.Dispose();
}
