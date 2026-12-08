using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// An offscreen surface that keeps a window's last frame, for hosts whose swap chain hands out buffers with undefined
/// contents (a CAMetalLayer's drawables, an EGL window surface, a WebGPU canvas texture). The scene repaints only its
/// damage into it (<see cref="SkiaRoot.RenderFrameRetained"/>), then the host copies the whole surface to the screen:
/// one textured rectangle on the GPU instead of drawing every node again.
/// </summary>
/// <example>
/// <code>
/// var offscreen = retained.Acquire(width, height, info => SKSurface.Create(grContext, true, info), out var preserved);
/// var damage = root.RenderFrameRetained(offscreen.Canvas, preserved);
/// if (!damage.IsEmpty) { retained.Present(screenSurface.Canvas); present(); }
/// </code>
/// </example>
public sealed class SkiaRetainedSurface : IDisposable
{
	SKSurface? _surface;
	int _width, _height;
	SKColorType _colorType;
	bool _valid;

	/// <summary>The color type new surfaces get (match the screen's, so the copy is a plain blit).</summary>
	public SKColorType ColorType { get; set; } = SKColorType.Rgba8888;

	/// <summary>Whether a surface exists whose pixels are a complete frame.</summary>
	public bool HasFrame => _surface is not null && _valid;

	/// <summary>
	/// The offscreen surface, <paramref name="width"/> by <paramref name="height"/> device pixels, made with
	/// <paramref name="create"/> when there is none or the size changed. <paramref name="contentPreserved"/> is false
	/// for a new surface or after <see cref="Invalidate"/>: the frame drawn into it must be whole. Null when the surface
	/// can't be made (the host then draws straight to the screen with <see cref="SkiaRoot.RenderFrame"/>).
	/// </summary>
	public SKSurface? Acquire(int width, int height, Func<SKImageInfo, SKSurface?> create, out bool contentPreserved)
	{
		if (_surface is null || _width != width || _height != height || _colorType != ColorType)
		{
			_surface?.Dispose();
			_surface = create(new SKImageInfo(Math.Max(1, width), Math.Max(1, height), ColorType, SKAlphaType.Premul));
			_width = width;
			_height = height;
			_colorType = ColorType;
			_valid = false;
		}
		contentPreserved = _surface is not null && _valid;
		// Valid again once the caller has drawn a frame into it; a throwing frame calls Invalidate.
		_valid = _surface is not null;
		return _surface;
	}

	/// <summary>The surface's pixels can't be trusted any more (a failed frame, something else drawn into it): the next frame is whole.</summary>
	public void Invalidate() => _valid = false;

	/// <summary>Copies the whole surface onto <paramref name="target"/> at its origin, 1:1 and opaque (whatever its matrix).</summary>
	public void Present(SKCanvas target)
	{
		if (_surface is null)
			return;
		var save = target.Save();
		target.ResetMatrix();
		using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
		target.DrawSurface(_surface, 0, 0, paint);
		target.RestoreToCount(save);
	}

	/// <summary>Drops the surface (its GPU context is going away); the next <see cref="Acquire"/> makes a new one.</summary>
	public void Dispose()
	{
		_surface?.Dispose();
		_surface = null;
		_valid = false;
	}
}
