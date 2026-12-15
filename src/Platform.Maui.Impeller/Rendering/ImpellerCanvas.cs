using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// What scene nodes draw on: an Impeller display list builder behind an immediate-mode API (save/restore, layers,
/// transforms, clips, shapes, paths, images, glyph runs, pictures). Paints, paths and images are the backend's own
/// managed descriptions; the canvas turns them into Impeller objects, keeping native paths and textures cached on the
/// objects they came from.
/// </summary>
/// <remarks>
/// Impeller has no drop-shadow image filter. A layer whose paint carries one (<see cref="RenderImageFilter.CreateDropShadow"/>)
/// records its content into a display list of its own; on restore the canvas draws that list twice, first tinted,
/// offset and blurred (the shadow), then as it is. A shape drawn with one gets the same two passes.
/// </remarks>
public sealed unsafe class ImpellerCanvas : IDisposable
{
	enum FrameKind
	{
		Save,
		Layer,
		ShadowLayer,
	}

	readonly record struct Frame(FrameKind Kind, ImpellerDisplayListBuilder Outer, RenderMatrix OuterBase, RenderPaint? Paint);

	readonly List<Frame> _frames = new();
	readonly bool _ownsBuilder;
	ImpellerDisplayListBuilder _builder;
	RenderMatrix _base = RenderMatrix.Identity;
	readonly RenderRect _cull;

	/// <summary>The bounds of a layer that has none: Impeller requires a rectangle and limits the layer to the clip anyway.</summary>
	static readonly ImpellerRect Unbounded = new() { x = -1e6f, y = -1e6f, width = 2e6f, height = 2e6f };

	/// <summary>A canvas that records into a display list of its own (a frame, a picture), culled to <paramref name="cullRect"/> when given.</summary>
	public ImpellerCanvas(RenderRect? cullRect = null)
	{
		if (cullRect is { } cull)
		{
			var rect = cull.ToImpeller();
			_builder = ImpellerDisplayListBuilderNew(&rect);
			_cull = cull;
		}
		else
		{
			_builder = ImpellerDisplayListBuilderNew(null);
		}
		_ownsBuilder = true;
	}

	/// <summary>Wraps a builder someone else owns.</summary>
	internal ImpellerCanvas(ImpellerDisplayListBuilder builder)
	{
		_builder = builder;
		_ownsBuilder = false;
	}

	/// <summary>Restores every save and layer, then hands the recording over as a display list the caller releases.</summary>
	internal ImpellerDisplayList TakeDisplayList()
	{
		RestoreToCount(1);
		return ImpellerDisplayListBuilderCreateDisplayListNew(_builder);
	}

	/// <summary>The recording as a picture to replay (with <see cref="DrawPicture(RenderPicture, RenderPaint?)"/>).</summary>
	public RenderPicture EndRecording() => new(TakeDisplayList(), _cull);

	public void Dispose()
	{
		// Shadow layers still open record into builders of their own, which are always ours.
		foreach (var frame in Enumerable.Reverse(_frames).Where(f => f.Kind == FrameKind.ShadowLayer))
		{
			ImpellerDisplayListBuilderRelease(_builder);
			_builder = frame.Outer;
		}
		if (_ownsBuilder && !_builder.IsNull)
			ImpellerDisplayListBuilderRelease(_builder);
		_builder = default;
		_frames.Clear();
	}

	// ── Save / restore ────────────────────────────────────────────────────

	/// <summary>The number of saves and layers open, plus one (as Skia counts).</summary>
	public int SaveCount => _frames.Count + 1;

	/// <summary>Saves the matrix and clip; returns the save count before the save (pass it to <see cref="RestoreToCount"/>).</summary>
	public int Save()
	{
		var count = SaveCount;
		ImpellerDisplayListBuilderSave(_builder);
		_frames.Add(new Frame(FrameKind.Save, default, default, null));
		return count;
	}

	public int SaveLayer() => SaveLayer(null, null);

	public int SaveLayer(RenderPaint? paint) => SaveLayer(null, paint);

	public int SaveLayer(RenderRect bounds, RenderPaint? paint) => SaveLayer((RenderRect?)bounds, paint);

	/// <summary>
	/// Draws what follows into a layer that is composited on restore with <paramref name="paint"/>'s alpha, blend mode,
	/// color filter and image filter (blur, or a drop shadow: see the remarks on the class).
	/// </summary>
	public int SaveLayer(RenderRect? bounds, RenderPaint? paint)
	{
		var count = SaveCount;
		if (paint?.ImageFilter is RenderDropShadowFilter)
		{
			_frames.Add(new Frame(FrameKind.ShadowLayer, _builder, _base, paint));
			_base = TotalMatrix;
			_builder = ImpellerDisplayListBuilderNew(null);
			return count;
		}

		var layerPaint = paint is null ? default : CreatePaint(paint, forLayer: true);
		if (bounds is { } b)
		{
			var rect = b.ToImpeller();
			ImpellerDisplayListBuilderSaveLayer(_builder, &rect, layerPaint, default);
		}
		else
		{
			var unbounded = Unbounded;
			ImpellerDisplayListBuilderSaveLayer(_builder, &unbounded, layerPaint, default);
		}
		if (!layerPaint.IsNull)
			ImpellerPaintRelease(layerPaint);
		_frames.Add(new Frame(FrameKind.Layer, default, default, paint));
		return count;
	}

	/// <summary>A layer whose backdrop (what was drawn under it) is filtered first: frosted glass.</summary>
	public int SaveLayerWithBackdrop(RenderRect? bounds, RenderImageFilter backdrop, RenderPaint? paint = null)
	{
		var count = SaveCount;
		var filter = CreateImageFilter(backdrop);
		var layerPaint = paint is null ? default : CreatePaint(paint, forLayer: true);
		if (bounds is { } b)
		{
			var rect = b.ToImpeller();
			ImpellerDisplayListBuilderSaveLayer(_builder, &rect, layerPaint, filter);
		}
		else
		{
			var unbounded = Unbounded;
			ImpellerDisplayListBuilderSaveLayer(_builder, &unbounded, layerPaint, filter);
		}
		if (!layerPaint.IsNull)
			ImpellerPaintRelease(layerPaint);
		if (!filter.IsNull)
			ImpellerImageFilterRelease(filter);
		_frames.Add(new Frame(FrameKind.Layer, default, default, paint));
		return count;
	}

	public void Restore()
	{
		if (_frames.Count == 0)
			return;
		var frame = _frames[^1];
		_frames.RemoveAt(_frames.Count - 1);
		if (frame.Kind != FrameKind.ShadowLayer)
		{
			ImpellerDisplayListBuilderRestore(_builder);
			return;
		}

		var content = ImpellerDisplayListBuilderCreateDisplayListNew(_builder);
		ImpellerDisplayListBuilderRelease(_builder);
		_builder = frame.Outer;
		_base = frame.OuterBase;
		var paint = frame.Paint!;
		var shadow = (RenderDropShadowFilter)paint.ImageFilter!;
		var opacity = paint.Color.Alpha / 255f;
		DrawShadowPass(shadow, opacity, () => ImpellerDisplayListBuilderDrawDisplayList(_builder, content, 1));
		if (!shadow.ShadowOnly)
		{
			var needsLayer = opacity < 1 || paint.BlendMode != RenderBlendMode.SrcOver || paint.ColorFilter is not null;
			if (needsLayer)
			{
				var plain = paint.Clone();
				plain.ImageFilter = null;
				var layerPaint = CreatePaint(plain, forLayer: true);
				var unbounded = Unbounded;
				ImpellerDisplayListBuilderSaveLayer(_builder, &unbounded, layerPaint, default);
				ImpellerPaintRelease(layerPaint);
				ImpellerDisplayListBuilderDrawDisplayList(_builder, content, 1);
				ImpellerDisplayListBuilderRestore(_builder);
			}
			else
			{
				ImpellerDisplayListBuilderDrawDisplayList(_builder, content, 1);
			}
		}
		ImpellerDisplayListRelease(content);
	}

	public void RestoreToCount(int count)
	{
		var target = Math.Max(1, count);
		while (SaveCount > target)
			Restore();
	}

	/// <summary>Draws the shadow of <paramref name="draw"/>'s output: offset, tinted to the shadow color, blurred.</summary>
	void DrawShadowPass(RenderDropShadowFilter shadow, float opacity, Action draw)
	{
		if (shadow.Color.Alpha == 0 || opacity <= 0)
			return;
		ImpellerDisplayListBuilderSave(_builder);
		ImpellerDisplayListBuilderTranslate(_builder, shadow.Dx, shadow.Dy);
		var layerPaint = ImpellerPaintNew();
		var alpha = new ImpellerColor { alpha = opacity, color_space = ImpellerColorSpace.SRGB };
		ImpellerPaintSetColor(layerPaint, &alpha);
		var tint = shadow.Color.ToImpeller();
		var colorFilter = ImpellerColorFilterCreateBlendNew(&tint, ImpellerBlendMode.SourceIn);
		ImpellerPaintSetColorFilter(layerPaint, colorFilter);
		ImpellerColorFilterRelease(colorFilter);
		var blur = shadow.SigmaX > 0 || shadow.SigmaY > 0
			? ImpellerImageFilterCreateBlurNew(Math.Max(0, shadow.SigmaX), Math.Max(0, shadow.SigmaY), ImpellerTileMode.Decal)
			: default;
		if (!blur.IsNull)
		{
			ImpellerPaintSetImageFilter(layerPaint, blur);
			ImpellerImageFilterRelease(blur);
		}
		var unbounded = Unbounded;
		ImpellerDisplayListBuilderSaveLayer(_builder, &unbounded, layerPaint, default);
		ImpellerPaintRelease(layerPaint);
		draw();
		ImpellerDisplayListBuilderRestore(_builder);
		ImpellerDisplayListBuilderRestore(_builder);
	}

	// ── Transforms ────────────────────────────────────────────────────────

	public void Translate(float dx, float dy)
	{
		if (dx != 0 || dy != 0)
			ImpellerDisplayListBuilderTranslate(_builder, dx, dy);
	}

	public void Translate(RenderPoint point) => Translate(point.X, point.Y);

	public void Scale(float s) => Scale(s, s);

	public void Scale(float sx, float sy)
	{
		if (sx != 1 || sy != 1)
			ImpellerDisplayListBuilderScale(_builder, sx, sy);
	}

	public void Scale(float sx, float sy, float px, float py)
	{
		Translate(px, py);
		Scale(sx, sy);
		Translate(-px, -py);
	}

	public void RotateDegrees(float degrees)
	{
		if (degrees != 0)
			ImpellerDisplayListBuilderRotate(_builder, degrees);
	}

	public void RotateDegrees(float degrees, float px, float py)
	{
		Translate(px, py);
		RotateDegrees(degrees);
		Translate(-px, -py);
	}

	public void Concat(RenderMatrix matrix)
	{
		if (matrix.IsIdentity)
			return;
		var m = matrix.ToImpeller();
		ImpellerDisplayListBuilderTransform(_builder, &m);
	}

	public void Concat(ref RenderMatrix matrix) => Concat(matrix);

	/// <summary>Replaces the whole transform (in this canvas' root coordinates).</summary>
	public void SetMatrix(RenderMatrix matrix)
	{
		var local = _base.IsIdentity ? matrix : _base.Invert().PreConcat(matrix);
		var m = local.ToImpeller();
		ImpellerDisplayListBuilderSetTransform(_builder, &m);
	}

	public void ResetMatrix() => SetMatrix(RenderMatrix.Identity);

	/// <summary>The transform from what's drawn now to the canvas' root coordinates.</summary>
	public RenderMatrix TotalMatrix
	{
		get
		{
			ImpellerMatrix m;
			ImpellerDisplayListBuilderGetTransform(_builder, &m);
			var local = m.ToRender();
			return _base.IsIdentity ? local : _base.PreConcat(local);
		}
	}

	// ── Clips ─────────────────────────────────────────────────────────────

	public void ClipRect(RenderRect rect, RenderClipOperation operation = RenderClipOperation.Intersect, bool antialias = false)
	{
		var r = rect.ToImpeller();
		ImpellerDisplayListBuilderClipRect(_builder, &r, operation.ToImpeller());
	}

	public void ClipRoundRect(RenderRoundRect rect, RenderClipOperation operation = RenderClipOperation.Intersect, bool antialias = false)
	{
		var r = rect.Rect.ToImpeller();
		var radii = rect.ToImpellerRadii();
		ImpellerDisplayListBuilderClipRoundedRect(_builder, &r, &radii, operation.ToImpeller());
	}

	public void ClipPath(RenderPath path, RenderClipOperation operation = RenderClipOperation.Intersect, bool antialias = false)
	{
		// An inverse fill type clips to the outside: the difference.
		var op = path.IsInverseFillType ? (operation == RenderClipOperation.Intersect ? RenderClipOperation.Difference : RenderClipOperation.Intersect) : operation;
		ImpellerDisplayListBuilderClipPath(_builder, NativePaths.Get(path), op.ToImpeller());
	}

	public void ClipOval(RenderRect oval, RenderClipOperation operation = RenderClipOperation.Intersect)
	{
		var r = oval.ToImpeller();
		ImpellerDisplayListBuilderClipOval(_builder, &r, operation.ToImpeller());
	}

	// ── Drawing ───────────────────────────────────────────────────────────

	/// <summary>Fills the clip with <paramref name="color"/>, replacing what's there.</summary>
	public void Clear(RenderColor color)
	{
		var paint = ImpellerPaintNew();
		var c = color.ToImpeller();
		ImpellerPaintSetColor(paint, &c);
		ImpellerPaintSetBlendMode(paint, ImpellerBlendMode.Source);
		ImpellerDisplayListBuilderDrawPaint(_builder, paint);
		ImpellerPaintRelease(paint);
	}

	public void Clear() => Clear(RenderColors.Empty);

	public void DrawPaint(RenderPaint paint) => DrawPrimitive(new Primitive(PrimitiveKind.Paint), paint);

	public void DrawColor(RenderColor color, RenderBlendMode mode = RenderBlendMode.SrcOver)
		=> DrawPaint(new RenderPaint { Color = color, BlendMode = mode });

	public void DrawRect(RenderRect rect, RenderPaint paint) => DrawPrimitive(new Primitive(PrimitiveKind.Rect) { Rect = rect }, paint);

	public void DrawRect(float x, float y, float width, float height, RenderPaint paint) => DrawRect(RenderRect.Create(x, y, width, height), paint);

	public void DrawRoundRect(RenderRect rect, float rx, float ry, RenderPaint paint)
	{
		if (rx <= 0 || ry <= 0)
		{
			DrawRect(rect, paint);
			return;
		}
		DrawPrimitive(new Primitive(PrimitiveKind.RoundRect) { Rect = rect, Radii = ImpellerInteropExtensions.Radii(rx, ry) }, paint);
	}

	public void DrawRoundRect(RenderRect rect, RenderSize radii, RenderPaint paint) => DrawRoundRect(rect, radii.Width, radii.Height, paint);

	public void DrawRoundRect(RenderRoundRect rect, RenderPaint paint)
	{
		if (rect.IsRect)
		{
			DrawRect(rect.Rect, paint);
			return;
		}
		DrawPrimitive(new Primitive(PrimitiveKind.RoundRect) { Rect = rect.Rect, Radii = rect.ToImpellerRadii() }, paint);
	}

	public void DrawOval(RenderRect oval, RenderPaint paint) => DrawPrimitive(new Primitive(PrimitiveKind.Oval) { Rect = oval }, paint);

	public void DrawCircle(float cx, float cy, float radius, RenderPaint paint)
		=> DrawOval(new RenderRect(cx - radius, cy - radius, cx + radius, cy + radius), paint);

	public void DrawCircle(RenderPoint center, float radius, RenderPaint paint) => DrawCircle(center.X, center.Y, radius, paint);

	/// <summary>A line is always stroked, whatever the paint's style (as in Skia).</summary>
	public void DrawLine(float x0, float y0, float x1, float y1, RenderPaint paint)
	{
		if (paint.Style != RenderPaintStyle.Stroke)
		{
			paint = paint.Clone();
			paint.Style = RenderPaintStyle.Stroke;
		}
		DrawPrimitive(new Primitive(PrimitiveKind.Line) { P0 = new RenderPoint(x0, y0), P1 = new RenderPoint(x1, y1) }, paint);
	}

	public void DrawLine(RenderPoint p0, RenderPoint p1, RenderPaint paint) => DrawLine(p0.X, p0.Y, p1.X, p1.Y, paint);

	public void DrawPath(RenderPath path, RenderPaint paint)
	{
		if (path.IsEmpty)
			return;
		DrawPrimitive(new Primitive(PrimitiveKind.Path) { Path = path }, paint);
	}

	public void DrawPoints(ReadOnlySpan<RenderPoint> points, RenderPaint paint)
	{
		var radius = Math.Max(0.5f, paint.StrokeWidth / 2);
		var dot = new RenderPaint { Color = paint.Color, IsAntialias = paint.IsAntialias, BlendMode = paint.BlendMode };
		foreach (var p in points)
		{
			if (paint.StrokeCap == RenderStrokeCap.Round)
				DrawCircle(p, radius, dot);
			else
				DrawRect(new RenderRect(p.X - radius, p.Y - radius, p.X + radius, p.Y + radius), dot);
		}
	}

	public void DrawImage(RenderImage image, float x, float y, RenderPaint? paint = null)
		=> DrawImage(image, RenderRect.Create(x, y, image.Width, image.Height), RenderSamplingOptions.Default, paint);

	public void DrawImage(RenderImage image, float x, float y, RenderSamplingOptions sampling, RenderPaint? paint = null)
		=> DrawImage(image, RenderRect.Create(x, y, image.Width, image.Height), sampling, paint);

	public void DrawImage(RenderImage image, RenderRect dest, RenderPaint? paint = null)
		=> DrawImage(image, dest, RenderSamplingOptions.Default, paint);

	public void DrawImage(RenderImage image, RenderRect dest, RenderSamplingOptions sampling, RenderPaint? paint = null)
		=> DrawImage(image, RenderRect.Create(0, 0, image.Width, image.Height), dest, sampling, paint);

	public void DrawImage(RenderImage image, RenderRect source, RenderRect dest, RenderSamplingOptions sampling, RenderPaint? paint = null)
	{
		if (image.Picture is { } picture)
		{
			DrawPictureImage(image, picture, source, dest, paint);
			return;
		}
		var texture = image.GetTexture();
		if (texture.IsNull || dest.Width == 0 || dest.Height == 0)
			return;
		var src = source.ToImpeller();
		var dst = dest.ToImpeller();
		if (paint?.ImageFilter is RenderDropShadowFilter shadow)
		{
			var plain = paint.Clone();
			plain.ImageFilter = null;
			DrawShadowPass(shadow, plain.Color.Alpha / 255f, () => DrawTexture(texture, src, dst, sampling, plain));
			if (shadow.ShadowOnly)
				return;
			paint = plain;
		}
		DrawTexture(texture, src, dst, sampling, paint);
	}

	/// <summary>A vector image: its picture mapped from the image-pixel <paramref name="source"/> rect onto <paramref name="dest"/>.</summary>
	void DrawPictureImage(RenderImage image, RenderPicture picture, RenderRect source, RenderRect dest, RenderPaint? paint)
	{
		var cull = picture.CullRect;
		if (cull.Width <= 0 || cull.Height <= 0 || source.Width <= 0 || source.Height <= 0 || dest.Width == 0 || dest.Height == 0)
			return;
		var save = Save();
		ClipRect(dest);
		Translate(dest.Left, dest.Top);
		Scale(dest.Width / source.Width, dest.Height / source.Height);
		Translate(-source.Left, -source.Top);
		// Image pixels to the picture's own units.
		Scale(image.Width / cull.Width, image.Height / cull.Height);
		Translate(-cull.Left, -cull.Top);
		DrawPicture(picture, paint);
		RestoreToCount(save);
	}

	void DrawTexture(ImpellerTexture texture, ImpellerRect src, ImpellerRect dst, RenderSamplingOptions sampling, RenderPaint? paint)
	{
		var native = paint is null ? default : CreatePaint(paint, forLayer: true);
		ImpellerDisplayListBuilderDrawTextureRect(_builder, texture, &src, &dst, sampling.ToImpeller(), native);
		if (!native.IsNull)
			ImpellerPaintRelease(native);
	}

	/// <summary>Replays a recording; a paint's alpha, blend mode and filters apply to it as one layer.</summary>
	public void DrawPicture(RenderPicture picture, RenderPaint? paint = null)
	{
		if (picture.DisplayList.IsNull)
			return;
		if (paint is null || (paint.Color.Alpha == 255 && paint.BlendMode == RenderBlendMode.SrcOver && paint.ColorFilter is null && paint.ImageFilter is null))
		{
			ImpellerDisplayListBuilderDrawDisplayList(_builder, picture.DisplayList, 1);
			return;
		}
		SaveLayer(paint);
		ImpellerDisplayListBuilderDrawDisplayList(_builder, picture.DisplayList, 1);
		Restore();
	}

	public void DrawPicture(RenderPicture picture, RenderMatrix matrix, RenderPaint? paint = null)
	{
		var save = Save();
		Concat(matrix);
		DrawPicture(picture, paint);
		RestoreToCount(save);
	}

	public void DrawPicture(RenderPicture picture, float x, float y, RenderPaint? paint = null)
		=> DrawPicture(picture, RenderMatrix.CreateTranslation(x, y), paint);

	/// <summary>Draws positioned glyphs (a laid-out run) with the baseline origin at (x, y).</summary>
	internal void DrawGlyphRun(NativeGlyphRun run, float x, float y, RenderPaint paint)
	{
		if (run.Handle.IsNull)
			return;
		var origin = new ImpellerPoint { x = x, y = y };
		if (paint.ImageFilter is RenderDropShadowFilter shadow)
		{
			var plain = paint.Clone();
			plain.ImageFilter = null;
			DrawShadowPass(shadow, 1, () => DrawGlyphRunCore(run, origin, plain));
			if (shadow.ShadowOnly)
				return;
			paint = plain;
		}
		DrawGlyphRunCore(run, origin, paint);
	}

	void DrawGlyphRunCore(NativeGlyphRun run, ImpellerPoint origin, RenderPaint paint)
	{
		var native = CreatePaint(paint, forLayer: false);
		ImpellerDisplayListBuilderDrawGlyphBlob(_builder, run.Handle, &origin, native);
		ImpellerPaintRelease(native);
	}

	/// <summary>Draws glyphs of <paramref name="font"/> at <paramref name="positions"/> (relative to the origin at x, y).</summary>
	public void DrawGlyphs(TextFont font, ushort[] glyphs, RenderPoint[] positions, float x, float y, RenderPaint paint)
	{
		if (glyphs.Length == 0)
			return;
		var run = new NativeGlyphRun(font, glyphs, positions);
		DrawGlyphRun(run, x, y, paint);
		GC.KeepAlive(run);
	}

	/// <summary>
	/// A shadow cast by a path, as material design elevation draws it (fast, analytic): what Impeller does for
	/// Flutter's PhysicalModel.
	/// </summary>
	public void DrawElevationShadow(RenderPath path, RenderColor color, float elevation, bool occluderIsTransparent, float devicePixelRatio)
	{
		var c = color.ToImpeller();
		ImpellerDisplayListBuilderDrawShadow(_builder, NativePaths.Get(path), &c, elevation, occluderIsTransparent, devicePixelRatio);
	}

	// ── Primitives ────────────────────────────────────────────────────────

	enum PrimitiveKind
	{
		Paint,
		Rect,
		RoundRect,
		Oval,
		Line,
		Path,
	}

	struct Primitive(PrimitiveKind kind)
	{
		public readonly PrimitiveKind Kind = kind;
		public RenderRect Rect;
		public ImpellerRoundingRadii Radii;
		public RenderPoint P0, P1;
		public RenderPath? Path;
	}

	void DrawPrimitive(in Primitive primitive, RenderPaint paint)
	{
		if (paint.ImageFilter is RenderDropShadowFilter shadow)
		{
			var plain = paint.Clone();
			plain.ImageFilter = null;
			var copy = primitive;
			DrawShadowPass(shadow, 1, () => DrawPrimitiveCore(copy, plain));
			if (!shadow.ShadowOnly)
				DrawPrimitiveCore(primitive, plain);
			return;
		}
		DrawPrimitiveCore(primitive, paint);
	}

	void DrawPrimitiveCore(in Primitive primitive, RenderPaint paint)
	{
		// A dashed stroke follows the dashes of the outline (Impeller dashes straight lines only).
		if (paint.PathEffect is { } effect && paint.Style != RenderPaintStyle.Fill && primitive.Kind != PrimitiveKind.Paint)
		{
			var plain = paint.Clone();
			plain.PathEffect = null;
			if (primitive.Kind == PrimitiveKind.Line && effect.Intervals.Length == 2 && effect.Phase == 0)
			{
				var lineNative = CreatePaint(plain, forLayer: false);
				var from = primitive.P0.ToImpeller();
				var to = primitive.P1.ToImpeller();
				ImpellerDisplayListBuilderDrawDashedLine(_builder, &from, &to, effect.Intervals[0], effect.Intervals[1], lineNative);
				ImpellerPaintRelease(lineNative);
				return;
			}
			var outline = Outline(primitive);
			var dashed = outline.Dash(effect.Intervals, effect.Phase);
			var dashedPath = NativePaths.Build(dashed);
			plain.Style = RenderPaintStyle.Stroke;
			var dashNative = CreatePaint(plain, forLayer: false);
			ImpellerDisplayListBuilderDrawPath(_builder, dashedPath, dashNative);
			ImpellerPaintRelease(dashNative);
			ImpellerPathRelease(dashedPath);
			return;
		}

		var native = CreatePaint(paint, forLayer: false);
		var rect = primitive.Rect.ToImpeller();
		switch (primitive.Kind)
		{
			case PrimitiveKind.Paint:
				ImpellerDisplayListBuilderDrawPaint(_builder, native);
				break;
			case PrimitiveKind.Rect:
				ImpellerDisplayListBuilderDrawRect(_builder, &rect, native);
				break;
			case PrimitiveKind.RoundRect:
			{
				var radii = primitive.Radii;
				ImpellerDisplayListBuilderDrawRoundedRect(_builder, &rect, &radii, native);
				break;
			}
			case PrimitiveKind.Oval:
				ImpellerDisplayListBuilderDrawOval(_builder, &rect, native);
				break;
			case PrimitiveKind.Line:
			{
				var from = primitive.P0.ToImpeller();
				var to = primitive.P1.ToImpeller();
				ImpellerDisplayListBuilderDrawLine(_builder, &from, &to, native);
				break;
			}
			case PrimitiveKind.Path:
				ImpellerDisplayListBuilderDrawPath(_builder, NativePaths.Get(primitive.Path!), native);
				break;
		}
		ImpellerPaintRelease(native);
	}

	static RenderPath Outline(in Primitive primitive)
	{
		var path = new RenderPath();
		switch (primitive.Kind)
		{
			case PrimitiveKind.Rect:
				path.AddRect(primitive.Rect);
				break;
			case PrimitiveKind.RoundRect:
			{
				var rr = new RenderRoundRect();
				var r = primitive.Radii;
				rr.SetRectRadii(primitive.Rect,
				[
					new RenderPoint(r.top_left.x, r.top_left.y),
					new RenderPoint(r.top_right.x, r.top_right.y),
					new RenderPoint(r.bottom_right.x, r.bottom_right.y),
					new RenderPoint(r.bottom_left.x, r.bottom_left.y),
				]);
				path.AddRoundRect(rr);
				break;
			}
			case PrimitiveKind.Oval:
				path.AddOval(primitive.Rect);
				break;
			case PrimitiveKind.Line:
				path.MoveTo(primitive.P0);
				path.LineTo(primitive.P1);
				break;
			case PrimitiveKind.Path:
				path.AddPath(primitive.Path!);
				break;
		}
		return path;
	}

	// ── Paints ────────────────────────────────────────────────────────────

	/// <summary>
	/// A native paint for <paramref name="paint"/> (the caller releases it). For a layer or an image only the alpha
	/// of the color matters, as in Skia.
	/// </summary>
	static ImpellerPaint CreatePaint(RenderPaint paint, bool forLayer)
	{
		var native = ImpellerPaintNew();
		var color = forLayer || paint.Shader is not null
			? new ImpellerColor { red = 0, green = 0, blue = 0, alpha = paint.Color.Alpha / 255f, color_space = ImpellerColorSpace.SRGB }
			: paint.Color.ToImpeller();
		ImpellerPaintSetColor(native, &color);
		if (paint.BlendMode != RenderBlendMode.SrcOver)
			ImpellerPaintSetBlendMode(native, paint.BlendMode.ToImpeller());
		if (!forLayer)
		{
			ImpellerPaintSetDrawStyle(native, (ImpellerDrawStyle)(int)paint.Style);
			if (paint.Style != RenderPaintStyle.Fill)
			{
				// Skia's hairline (width 0) is one device pixel wide; close enough at 1 unit on dense screens.
				ImpellerPaintSetStrokeWidth(native, paint.StrokeWidth > 0 ? paint.StrokeWidth : 1);
				ImpellerPaintSetStrokeCap(native, (ImpellerStrokeCap)(int)paint.StrokeCap);
				ImpellerPaintSetStrokeJoin(native, (ImpellerStrokeJoin)(int)paint.StrokeJoin);
				ImpellerPaintSetStrokeMiter(native, paint.StrokeMiter);
			}
		}
		if (paint.Shader is { } shader)
		{
			var source = CreateColorSource(shader);
			if (!source.IsNull)
			{
				ImpellerPaintSetColorSource(native, source);
				ImpellerColorSourceRelease(source);
			}
		}
		if (!forLayer && paint.BlurSigma > 0)
		{
			var mask = ImpellerMaskFilterCreateBlurNew(ImpellerBlurStyle.Normal, paint.BlurSigma);
			if (!mask.IsNull)
			{
				ImpellerPaintSetMaskFilter(native, mask);
				ImpellerMaskFilterRelease(mask);
			}
		}
		if (paint.ColorFilter is { } colorFilter)
		{
			var filter = CreateColorFilter(colorFilter);
			if (!filter.IsNull)
			{
				ImpellerPaintSetColorFilter(native, filter);
				ImpellerColorFilterRelease(filter);
			}
		}
		if (paint.ImageFilter is { } imageFilter and not RenderDropShadowFilter)
		{
			var filter = CreateImageFilter(imageFilter);
			if (!filter.IsNull)
			{
				ImpellerPaintSetImageFilter(native, filter);
				ImpellerImageFilterRelease(filter);
			}
		}
		return native;
	}

	static ImpellerColorSource CreateColorSource(RenderShader shader)
	{
		var count = shader.Colors.Length;
		if (count == 0)
			return default;
		var colors = stackalloc ImpellerColor[count];
		var stops = stackalloc float[count];
		for (var i = 0; i < count; i++)
		{
			colors[i] = shader.Colors[i].ToImpeller();
			stops[i] = shader.Positions is { } positions && i < positions.Length
				? positions[i]
				: count == 1 ? 0 : i / (float)(count - 1);
		}
		var matrix = shader.LocalMatrix is { } local ? local.ToImpeller() : default;
		var transform = shader.LocalMatrix is null ? null : &matrix;
		var tile = shader.TileMode.ToImpeller();
		switch (shader)
		{
			case RenderLinearGradient linear:
			{
				var start = linear.Start.ToImpeller();
				var end = linear.End.ToImpeller();
				return ImpellerColorSourceCreateLinearGradientNew(&start, &end, (uint)count, colors, stops, tile, transform);
			}
			case RenderRadialGradient radial:
			{
				var center = radial.Center.ToImpeller();
				return ImpellerColorSourceCreateRadialGradientNew(&center, radial.Radius, (uint)count, colors, stops, tile, transform);
			}
			case RenderConicalGradient conical:
			{
				var start = conical.Start.ToImpeller();
				var end = conical.End.ToImpeller();
				return ImpellerColorSourceCreateConicalGradientNew(&start, conical.StartRadius, &end, conical.EndRadius, (uint)count, colors, stops, tile, transform);
			}
			case RenderSweepGradient sweep:
			{
				var center = sweep.Center.ToImpeller();
				return ImpellerColorSourceCreateSweepGradientNew(&center, sweep.StartAngle, sweep.EndAngle, (uint)count, colors, stops, tile, transform);
			}
			default:
				return default;
		}
	}

	static ImpellerColorFilter CreateColorFilter(RenderColorFilter filter)
	{
		switch (filter)
		{
			case RenderBlendColorFilter blend:
			{
				var color = blend.Color.ToImpeller();
				return ImpellerColorFilterCreateBlendNew(&color, blend.Mode.ToImpeller());
			}
			case RenderMatrixColorFilter matrix:
			{
				var m = new ImpellerColorMatrix();
				for (var i = 0; i < 20; i++)
				{
					// Skia's offsets are 0..1, Impeller's 0..255.
					var isOffset = i % 5 == 4;
					m.m[i] = isOffset ? matrix.Matrix[i] * 255f : matrix.Matrix[i];
				}
				return ImpellerColorFilterCreateColorMatrixNew(&m);
			}
			default:
				return default;
		}
	}

	static ImpellerImageFilter CreateImageFilter(RenderImageFilter filter) => filter switch
	{
		RenderBlurFilter blur => ImpellerImageFilterCreateBlurNew(Math.Max(0, blur.SigmaX), Math.Max(0, blur.SigmaY), blur.TileMode.ToImpeller()),
		_ => default,
	};
}
