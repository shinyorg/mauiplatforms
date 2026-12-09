using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// An offscreen Impeller surface that keeps a window's last frame, for hosts whose swap chain hands out buffers with
/// undefined contents (a CAMetalLayer's drawables, an EGL window surface). The scene repaints only its damage into it
/// (<see cref="ImpellerRoot.RenderFrameRetained"/>), then <see cref="Present"/> copies the whole surface to the
/// screen: one textured rectangle instead of drawing every node again.
/// </summary>
/// <example>
/// <code>
/// if (retained.Acquire(width, height, out var preserved))
/// {
///     using var canvas = new ImpellerCanvas(RenderRect.Create(width, height));
///     var damage = root.RenderFrameRetained(canvas, preserved);
///     retained.Draw(canvas);
///     if (!damage.IsEmpty) { retained.Present(screenSurface); present(); }
/// }
/// </code>
/// </example>
public sealed unsafe class ImpellerRetainedSurface : IDisposable
{
	ImpellerSurface _surface;
	ImpellerTexture _texture;
	int _width, _height;
	bool _valid;

	/// <summary>Whether a surface exists whose pixels are a complete frame.</summary>
	public bool HasFrame => !_surface.IsNull && _valid;

	/// <summary>
	/// Makes sure there is a surface <paramref name="width"/> by <paramref name="height"/> device pixels (a new one
	/// when the size changed). <paramref name="contentPreserved"/> is false for a new surface or after
	/// <see cref="Invalidate"/>: the frame drawn into it must be whole. False when no surface can be made (the host
	/// then draws whole frames straight to the screen).
	/// </summary>
	public bool Acquire(int width, int height, out bool contentPreserved)
	{
		width = Math.Max(1, width);
		height = Math.Max(1, height);
		if (_surface.IsNull || _width != width || _height != height)
		{
			Release();
			if (ImpellerGraphics.HasContext)
			{
				var size = new ImpellerISize { width = width, height = height };
				_surface = ImpellerSurfaceCreateOffscreenNew(ImpellerGraphics.Context, &size, true);
				_texture = _surface.IsNull ? default : ImpellerSurfaceGetTextureNew(_surface);
			}
			if (_texture.IsNull)
				Release();
			_width = width;
			_height = height;
			_valid = false;
		}
		contentPreserved = !_surface.IsNull && _valid;
		// Valid again once the caller has drawn a frame into it; a throwing frame calls Invalidate.
		_valid = !_surface.IsNull;
		return !_surface.IsNull;
	}

	/// <summary>Draws the recorded frame (or its damage) into the retained surface.</summary>
	public bool Draw(ImpellerCanvas canvas)
	{
		if (_surface.IsNull)
			return false;
		var displayList = canvas.TakeDisplayList();
		try
		{
			var drawn = ImpellerSurfaceDrawDisplayList(_surface, displayList);
			if (!drawn)
				_valid = false;
			return drawn;
		}
		finally
		{
			ImpellerDisplayListRelease(displayList);
		}
	}

	/// <summary>The surface's pixels can't be trusted any more (a failed frame): the next frame is whole.</summary>
	public void Invalidate() => _valid = false;

	/// <summary>Copies the whole retained frame onto <paramref name="target"/> at its origin, 1:1 and opaque.</summary>
	public bool Present(ImpellerSurface target)
	{
		if (_texture.IsNull || target.IsNull)
			return false;
		var builder = ImpellerDisplayListBuilderNew(null);
		var paint = ImpellerPaintNew();
		ImpellerPaintSetBlendMode(paint, ImpellerBlendMode.Source);
		var point = new ImpellerPoint();
		ImpellerDisplayListBuilderDrawTexture(builder, _texture, &point, ImpellerTextureSampling.NearestNeighbor, paint);
		var displayList = ImpellerDisplayListBuilderCreateDisplayListNew(builder);
		var drawn = ImpellerSurfaceDrawDisplayList(target, displayList);
		ImpellerDisplayListRelease(displayList);
		ImpellerPaintRelease(paint);
		ImpellerDisplayListBuilderRelease(builder);
		return drawn;
	}

	void Release()
	{
		if (!_texture.IsNull)
			ImpellerTextureRelease(_texture);
		if (!_surface.IsNull)
			ImpellerSurfaceRelease(_surface);
		_texture = default;
		_surface = default;
		_valid = false;
	}

	/// <summary>Drops the surface; the next <see cref="Acquire"/> makes a new one.</summary>
	public void Dispose() => Release();
}
