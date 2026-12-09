using System.Runtime.Versioning;

namespace Microsoft.Maui.Platform.MauiGraphics.Web;

/// <summary>
/// Draws a frame onto a canvas whose pixels may still be the last frame's: the bool says whether they are (false: draw
/// everything). Returns what was repainted.
/// </summary>
internal delegate MgFrameDamage WebFrameDraw(MgCanvas canvas, bool contentPreserved);

/// <summary>
/// Draws a window's scene into the page's canvas, one frame at a time: the scene records a picture, which
/// <see cref="MgCanvasPlayer"/> plays onto <see cref="WebCanvas2D"/> (Microsoft.Maui.Graphics' ICanvas over Canvas 2D).
/// The 2D canvas keeps its pixels between frames, so only the damage is drawn while the size stays the same.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class Canvas2DRenderer
{
	readonly WebCanvas2D _canvas = new();
	readonly WebPlatformCanvas _platform = new();
	int _width;
	int _height;

	public Canvas2DRenderer()
	{
		MgGraphics.Platform = _platform;
		MgGraphics.Rasterizer = Rasterize;
	}

	/// <summary><see cref="MgGraphics.Rasterizer"/>: the same player into an offscreen canvas (snapshots, exports).</summary>
	RenderBitmap? Rasterize(RenderPicture picture, int width, int height)
	{
		var canvas = new WebCanvas2D();
		canvas.Begin();
		new MgCanvasPlayer(canvas, _platform).Play(picture);
		return canvas.Rasterize(width, height);
	}

	public void Render(WebFrameDraw draw, int width, int height)
	{
		var preserved = width == _width && height == _height;
		_width = width;
		_height = height;
		using var recorder = new MgCanvas(RenderRect.Create(width, height));
		var damage = draw(recorder, preserved);
		var picture = recorder.EndRecording();
		if (damage.IsEmpty && preserved)
			return;
		_canvas.Begin();
		new MgCanvasPlayer(_canvas, _platform).Play(picture);
		_canvas.Flush(width, height);
	}
}

/// <summary>
/// What the 2D context does beyond <see cref="ICanvas"/>: glyph runs (each glyph's outline a cached Path2D, drawn in one
/// command per run), transparency layers (offscreen canvases composited with their opacity, blend mode and shadow) and
/// images (offscreen canvases holding the pixels).
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebPlatformCanvas : IMgPlatformCanvas
{
	readonly List<(int Id, float X, float Y)> _glyphs = new();

	public bool DrawGlyphs(ICanvas canvas, in MgGlyphRunDraw run)
	{
		if (canvas is not WebCanvas2D web)
			return false;
		var typeface = run.Typeface;
		_glyphs.Clear();
		// Outlines first: a glyph's Path2D is defined before the command that draws it.
		for (var i = 0; i < run.Glyphs.Length; i++)
		{
			if (typeface.GetGlyphOutline(run.Glyphs[i]) is { } outline)
				_glyphs.Add((web.PathId(outline), run.X + run.Positions[i].X, run.Y + run.Positions[i].Y));
		}
		if (_glyphs.Count == 0)
			return true;
		web.FillColor = run.Color.ToMauiColor();
		web.Write(WebCanvas2D.OpGlyphs, run.Size / typeface.UnitsPerEm, run.SkewX);
		web.Write(run.Embolden ? typeface.UnitsPerEm / 30f : 0, _glyphs.Count);
		foreach (var (id, x, y) in _glyphs)
			web.Write(id, x, y);
		return true;
	}

	public bool BeginLayer(ICanvas canvas, RenderRect? bounds, float opacity, RenderBlendMode blendMode, RenderDropShadowFilter? shadow)
	{
		if (canvas is not WebCanvas2D web)
			return false;
		var color = shadow?.Color ?? RenderColors.Empty;
		var blur = shadow is null ? 0 : 2 * Math.Max(shadow.SigmaX, shadow.SigmaY);
		web.Write(WebCanvas2D.OpBeginLayer, opacity, (int)blendMode.ToMaui());
		web.Write(shadow?.Dx ?? 0, shadow?.Dy ?? 0, blur, color.Red / 255f, color.Green / 255f);
		web.Write(color.Blue / 255f, color.Alpha / 255f);
		return true;
	}

	public void EndLayer(ICanvas canvas)
	{
		if (canvas is WebCanvas2D web)
			web.Write(WebCanvas2D.OpEndLayer);
	}

	public Microsoft.Maui.Graphics.IImage? CreateImage(RenderBitmap bitmap) => new WebImage(bitmap);
}
