namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>
/// What scene nodes draw on: an immediate-mode API (save/restore, layers, transforms, clips, shapes, paths, images,
/// glyph runs, pictures) that records into a managed display list (<see cref="RenderPicture"/>). The host replays a
/// frame's list onto a Microsoft.Maui.Graphics <see cref="ICanvas"/> with <see cref="MgCanvasPlayer"/>.
/// </summary>
/// <remarks>
/// Paints, round rects and fonts are mutable and reused by their owners, so the canvas copies them as it records;
/// paths are recorded as the <see cref="PathF"/> of their current version.
/// </remarks>
public sealed class MgCanvas : IDisposable
{
	readonly List<DrawOp> _ops = new();
	readonly List<RenderMatrix> _matrices = new();
	readonly RenderRect _cull;
	RenderMatrix _matrix = RenderMatrix.Identity;

	/// <summary>A canvas that records a frame or a picture, culled to <paramref name="cullRect"/> when given.</summary>
	public MgCanvas(RenderRect? cullRect = null)
	{
		_cull = cullRect ?? RenderRect.Empty;
	}

	/// <summary>Restores every save and layer, then hands the recording over as a picture to replay.</summary>
	public RenderPicture EndRecording()
	{
		RestoreToCount(1);
		return new RenderPicture(_ops.ToArray(), _cull);
	}

	public void Dispose()
	{
		_ops.Clear();
		_matrices.Clear();
	}

	// ── Save / restore ────────────────────────────────────────────────────

	/// <summary>The number of saves and layers open, plus one (as Skia counts).</summary>
	public int SaveCount => _matrices.Count + 1;

	/// <summary>Saves the matrix and clip; returns the save count before the save (pass it to <see cref="RestoreToCount"/>).</summary>
	public int Save()
	{
		var count = SaveCount;
		_matrices.Add(_matrix);
		_ops.Add(SaveOp.Instance);
		return count;
	}

	public int SaveLayer() => SaveLayer(null, null);

	public int SaveLayer(RenderPaint? paint) => SaveLayer(null, paint);

	public int SaveLayer(RenderRect bounds, RenderPaint? paint) => SaveLayer((RenderRect?)bounds, paint);

	/// <summary>
	/// Draws what follows into a layer that is composited on restore with <paramref name="paint"/>'s alpha, blend mode
	/// and drop shadow (where the platform has layers: see <see cref="IMgPlatformCanvas.BeginLayer"/>).
	/// </summary>
	public int SaveLayer(RenderRect? bounds, RenderPaint? paint)
	{
		var count = SaveCount;
		_matrices.Add(_matrix);
		_ops.Add(new SaveLayerOp(bounds, paint?.Clone(), null));
		return count;
	}

	/// <summary>A layer whose backdrop is filtered first (frosted glass). Maui.Graphics can't read the backdrop: the layer is plain.</summary>
	public int SaveLayerWithBackdrop(RenderRect? bounds, RenderImageFilter backdrop, RenderPaint? paint = null)
	{
		var count = SaveCount;
		_matrices.Add(_matrix);
		_ops.Add(new SaveLayerOp(bounds, paint?.Clone(), backdrop));
		return count;
	}

	public void Restore()
	{
		if (_matrices.Count == 0)
			return;
		_matrix = _matrices[^1];
		_matrices.RemoveAt(_matrices.Count - 1);
		_ops.Add(RestoreOp.Instance);
	}

	public void RestoreToCount(int count)
	{
		var target = Math.Max(1, count);
		while (SaveCount > target)
			Restore();
	}

	// ── Transforms ────────────────────────────────────────────────────────

	public void Translate(float dx, float dy)
	{
		if (dx != 0 || dy != 0)
			Concat(RenderMatrix.CreateTranslation(dx, dy));
	}

	public void Translate(RenderPoint point) => Translate(point.X, point.Y);

	public void Scale(float s) => Scale(s, s);

	public void Scale(float sx, float sy)
	{
		if (sx != 1 || sy != 1)
			Concat(RenderMatrix.CreateScale(sx, sy));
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
			Concat(RenderMatrix.CreateRotationDegrees(degrees));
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
		_matrix = _matrix.PreConcat(matrix);
		_ops.Add(new ConcatOp(matrix));
	}

	public void Concat(ref RenderMatrix matrix) => Concat(matrix);

	/// <summary>Replaces the whole transform (in this canvas' root coordinates).</summary>
	public void SetMatrix(RenderMatrix matrix)
	{
		_matrix = matrix;
		_ops.Add(new SetMatrixOp(matrix));
	}

	public void ResetMatrix() => SetMatrix(RenderMatrix.Identity);

	/// <summary>The transform from what's drawn now to the canvas' root coordinates.</summary>
	public RenderMatrix TotalMatrix => _matrix;

	// ── Clips ─────────────────────────────────────────────────────────────

	public void ClipRect(RenderRect rect, RenderClipOperation operation = RenderClipOperation.Intersect, bool antialias = false)
		=> _ops.Add(new ClipOp(ClipShape.Rect, rect, null, RenderPathFillType.Winding, operation));

	public void ClipRoundRect(RenderRoundRect rect, RenderClipOperation operation = RenderClipOperation.Intersect, bool antialias = false)
	{
		if (rect.IsRect)
		{
			ClipRect(rect.Rect, operation, antialias);
			return;
		}
		var path = new RenderPath();
		path.AddRoundRect(rect);
		_ops.Add(new ClipOp(ClipShape.Path, rect.Rect, path.ToPathF(), RenderPathFillType.Winding, operation));
	}

	public void ClipPath(RenderPath path, RenderClipOperation operation = RenderClipOperation.Intersect, bool antialias = false)
	{
		// An inverse fill type clips to the outside: the difference.
		var op = path.IsInverseFillType ? (operation == RenderClipOperation.Intersect ? RenderClipOperation.Difference : RenderClipOperation.Intersect) : operation;
		_ops.Add(new ClipOp(ClipShape.Path, path.Bounds, PlatformPaths.Get(path), path.FillType, op));
	}

	public void ClipOval(RenderRect oval, RenderClipOperation operation = RenderClipOperation.Intersect)
	{
		var path = new RenderPath();
		path.AddOval(oval);
		_ops.Add(new ClipOp(ClipShape.Path, oval, path.ToPathF(), RenderPathFillType.Winding, operation));
	}

	// ── Drawing ───────────────────────────────────────────────────────────

	/// <summary>Fills the clip with <paramref name="color"/>, replacing what's there.</summary>
	public void Clear(RenderColor color) => _ops.Add(new ClearOp(color));

	public void Clear() => Clear(RenderColors.Empty);

	public void DrawPaint(RenderPaint paint) => Add(ShapeKind.Paint, default, default, null, default, default, paint);

	public void DrawColor(RenderColor color, RenderBlendMode mode = RenderBlendMode.SrcOver)
		=> DrawPaint(new RenderPaint { Color = color, BlendMode = mode });

	public void DrawRect(RenderRect rect, RenderPaint paint) => Add(ShapeKind.Rect, rect, default, null, default, default, paint);

	public void DrawRect(float x, float y, float width, float height, RenderPaint paint) => DrawRect(RenderRect.Create(x, y, width, height), paint);

	public void DrawRoundRect(RenderRect rect, float rx, float ry, RenderPaint paint)
	{
		if (rx <= 0 || ry <= 0)
		{
			DrawRect(rect, paint);
			return;
		}
		if (rx == ry)
		{
			Add(ShapeKind.RoundRect, rect, rx, null, default, default, paint);
			return;
		}
		var path = new RenderPath();
		path.AddRoundRect(rect, rx, ry);
		DrawPath(path, paint);
	}

	public void DrawRoundRect(RenderRect rect, RenderSize radii, RenderPaint paint) => DrawRoundRect(rect, radii.Width, radii.Height, paint);

	public void DrawRoundRect(RenderRoundRect rect, RenderPaint paint)
	{
		if (rect.IsRect)
		{
			DrawRect(rect.Rect, paint);
			return;
		}
		var r = rect.Radii[0];
		if (rect.IsSimple && r.X == r.Y)
		{
			Add(ShapeKind.RoundRect, rect.Rect, r.X, null, default, default, paint);
			return;
		}
		var path = new RenderPath();
		path.AddRoundRect(rect);
		DrawPath(path, paint);
	}

	public void DrawOval(RenderRect oval, RenderPaint paint) => Add(ShapeKind.Oval, oval, default, null, default, default, paint);

	public void DrawCircle(float cx, float cy, float radius, RenderPaint paint)
		=> DrawOval(new RenderRect(cx - radius, cy - radius, cx + radius, cy + radius), paint);

	public void DrawCircle(RenderPoint center, float radius, RenderPaint paint) => DrawCircle(center.X, center.Y, radius, paint);

	/// <summary>A line is always stroked, whatever the paint's style (as in Skia).</summary>
	public void DrawLine(float x0, float y0, float x1, float y1, RenderPaint paint)
	{
		var stroke = paint.Clone();
		stroke.Style = RenderPaintStyle.Stroke;
		AddOwned(ShapeKind.Line, default, default, null, new RenderPoint(x0, y0), new RenderPoint(x1, y1), stroke, null);
	}

	public void DrawLine(RenderPoint p0, RenderPoint p1, RenderPaint paint) => DrawLine(p0.X, p0.Y, p1.X, p1.Y, paint);

	public void DrawPath(RenderPath path, RenderPaint paint)
	{
		if (path.IsEmpty)
			return;
		Add(ShapeKind.Path, path.Bounds, default, path, default, default, paint);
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
		if (dest.Width == 0 || dest.Height == 0 || source.Width <= 0 || source.Height <= 0)
			return;
		if (image.Picture is { } picture)
		{
			DrawPictureImage(image, picture, source, dest, paint);
			return;
		}
		_ops.Add(new ImageOp(image, source, dest, sampling, paint?.Clone()));
	}

	/// <summary>A vector image: its picture mapped from the image-pixel <paramref name="source"/> rect onto <paramref name="dest"/>.</summary>
	void DrawPictureImage(RenderImage image, RenderPicture picture, RenderRect source, RenderRect dest, RenderPaint? paint)
	{
		var cull = picture.CullRect;
		if (cull.Width <= 0 || cull.Height <= 0)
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

	/// <summary>Replays a recording; a paint's alpha, blend mode and filters apply to it as one layer.</summary>
	public void DrawPicture(RenderPicture picture, RenderPaint? paint = null)
	{
		if (picture.Ops.Length == 0)
			return;
		if (paint is null || (paint.Color.Alpha == 255 && paint.BlendMode == RenderBlendMode.SrcOver && paint.ColorFilter is null && paint.ImageFilter is null))
		{
			_ops.Add(new PictureOp(picture));
			return;
		}
		SaveLayer(paint);
		_ops.Add(new PictureOp(picture));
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

	/// <summary>Draws glyphs of <paramref name="font"/> at <paramref name="positions"/> (relative to the origin at x, y).</summary>
	public void DrawGlyphs(TextFont font, ushort[] glyphs, RenderPoint[] positions, float x, float y, RenderPaint paint)
	{
		if (glyphs.Length == 0)
			return;
		_ops.Add(new GlyphsOp(font.Typeface, font.Size, font.SkewX, font.Embolden, glyphs, positions, x, y, paint.Clone()));
	}

	/// <summary>A shadow cast by a path, as material design elevation draws it: a blurred shadow outside the path only.</summary>
	public void DrawElevationShadow(RenderPath path, RenderColor color, float elevation, bool occluderIsTransparent, float devicePixelRatio)
	{
		if (path.IsEmpty || color.Alpha == 0 || elevation <= 0)
			return;
		_ops.Add(new ElevationShadowOp(PlatformPaths.Get(path), color, elevation));
	}

	// ── Recording ─────────────────────────────────────────────────────────

	void Add(ShapeKind kind, RenderRect rect, float radius, RenderPath? path, RenderPoint p0, RenderPoint p1, RenderPaint paint)
		=> AddOwned(kind, rect, radius, path, p0, p1, paint.Clone(), null);

	void AddOwned(ShapeKind kind, RenderRect rect, float radius, RenderPath? path, RenderPoint p0, RenderPoint p1, RenderPaint paint, PathF? dashed)
	{
		// A dashed stroke follows the dashes of the outline, made here: Maui.Graphics scales dash patterns by the stroke width.
		if (paint.PathEffect is { } effect && paint.Style != RenderPaintStyle.Fill && kind != ShapeKind.Paint)
		{
			var outline = Outline(kind, rect, radius, path, p0, p1);
			var dashes = outline.Dash(effect.Intervals, effect.Phase);
			paint.PathEffect = null;
			paint.Style = RenderPaintStyle.Stroke;
			_ops.Add(new ShapeOp(ShapeKind.Path, dashes.Bounds, 0, dashes.ToPathF(), RenderPathFillType.Winding, default, default, paint));
			return;
		}
		var pathF = path is null ? null : PlatformPaths.Get(path);
		_ops.Add(new ShapeOp(kind, rect, radius, pathF, path?.FillType ?? RenderPathFillType.Winding, p0, p1, paint));
	}

	static RenderPath Outline(ShapeKind kind, RenderRect rect, float radius, RenderPath? source, RenderPoint p0, RenderPoint p1)
	{
		var path = new RenderPath();
		switch (kind)
		{
			case ShapeKind.Rect:
				path.AddRect(rect);
				break;
			case ShapeKind.RoundRect:
				path.AddRoundRect(rect, radius, radius);
				break;
			case ShapeKind.Oval:
				path.AddOval(rect);
				break;
			case ShapeKind.Line:
				path.MoveTo(p0);
				path.LineTo(p1);
				break;
			case ShapeKind.Path:
				path.AddPath(source!);
				break;
		}
		return path;
	}
}

/// <summary>A recording made with <see cref="MgCanvas"/>: drawing operations replayed by <see cref="MgCanvasPlayer"/>.</summary>
public sealed class RenderPicture : IDisposable
{
	internal RenderPicture(DrawOp[] ops, RenderRect cullRect)
	{
		Ops = ops;
		CullRect = cullRect;
	}

	public RenderRect CullRect { get; }

	internal DrawOp[] Ops { get; }

	/// <summary>A platform's own recording of the picture (an Android RenderNode, see <see cref="IMgPlatformCanvas.DrawPicture"/>), released with it.</summary>
	internal IDisposable? PlatformCache { get; set; }

	public void Dispose()
	{
		PlatformCache?.Dispose();
		PlatformCache = null;
	}
}

enum ShapeKind
{
	Paint,
	Rect,
	RoundRect,
	Oval,
	Line,
	Path,
}

enum ClipShape
{
	Rect,
	Path,
}

abstract class DrawOp;

sealed class SaveOp : DrawOp
{
	public static readonly SaveOp Instance = new();
}

sealed class RestoreOp : DrawOp
{
	public static readonly RestoreOp Instance = new();
}

sealed class SaveLayerOp(RenderRect? bounds, RenderPaint? paint, RenderImageFilter? backdrop) : DrawOp
{
	public RenderRect? Bounds { get; } = bounds;
	public RenderPaint? Paint { get; } = paint;
	public RenderImageFilter? Backdrop { get; } = backdrop;
}

sealed class ConcatOp(RenderMatrix matrix) : DrawOp
{
	public RenderMatrix Matrix { get; } = matrix;
}

sealed class SetMatrixOp(RenderMatrix matrix) : DrawOp
{
	public RenderMatrix Matrix { get; } = matrix;
}

sealed class ClipOp(ClipShape shape, RenderRect rect, PathF? path, RenderPathFillType fillType, RenderClipOperation operation) : DrawOp
{
	public ClipShape Shape { get; } = shape;
	public RenderRect Rect { get; } = rect;
	public PathF? Path { get; } = path;
	public RenderPathFillType FillType { get; } = fillType;
	public RenderClipOperation Operation { get; } = operation;
}

sealed class ClearOp(RenderColor color) : DrawOp
{
	public RenderColor Color { get; } = color;
}

sealed class ShapeOp(ShapeKind kind, RenderRect rect, float radius, PathF? path, RenderPathFillType fillType, RenderPoint p0, RenderPoint p1, RenderPaint paint) : DrawOp
{
	public ShapeKind Kind { get; } = kind;
	public RenderRect Rect { get; } = rect;
	public float Radius { get; } = radius;
	public PathF? Path { get; } = path;
	public RenderPathFillType FillType { get; } = fillType;
	public RenderPoint P0 { get; } = p0;
	public RenderPoint P1 { get; } = p1;
	public RenderPaint Paint { get; } = paint;
}

sealed class ImageOp(RenderImage image, RenderRect source, RenderRect dest, RenderSamplingOptions sampling, RenderPaint? paint) : DrawOp
{
	public RenderImage Image { get; } = image;
	public RenderRect Source { get; } = source;
	public RenderRect Dest { get; } = dest;
	public RenderSamplingOptions Sampling { get; } = sampling;
	public RenderPaint? Paint { get; } = paint;
}

sealed class PictureOp(RenderPicture picture) : DrawOp
{
	public RenderPicture Picture { get; } = picture;
}

sealed class GlyphsOp(Typeface typeface, float size, float skewX, bool embolden, ushort[] glyphs, RenderPoint[] positions, float x, float y, RenderPaint paint) : DrawOp
{
	public Typeface Typeface { get; } = typeface;
	public float Size { get; } = size;
	public float SkewX { get; } = skewX;
	public bool Embolden { get; } = embolden;
	public ushort[] Glyphs { get; } = glyphs;
	public RenderPoint[] Positions { get; } = positions;
	public float X { get; } = x;
	public float Y { get; } = y;
	public RenderPaint Paint { get; } = paint;
}

sealed class ElevationShadowOp(PathF path, RenderColor color, float elevation) : DrawOp
{
	public PathF Path { get; } = path;
	public RenderColor Color { get; } = color;
	public float Elevation { get; } = elevation;
}
