namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>
/// Replays a <see cref="RenderPicture"/> onto a Microsoft.Maui.Graphics <see cref="ICanvas"/>: the one place the backend
/// draws. Shapes, paths, solid colors, linear and radial gradients, strokes, clips, transforms, blend modes and drop
/// shadows go through <see cref="ICanvas"/>. Glyph runs, transparency layers and bitmaps use the platform's
/// <see cref="IMgPlatformCanvas"/> when there is one.
/// </summary>
/// <remarks>
/// What <see cref="ICanvas"/> can't do, approximated:
/// <list type="bullet">
/// <item>Without platform layers, a layer's opacity applies to each draw in it, and its shadow to each draw.</item>
/// <item>Blur filters and backdrop filters (frosted glass) draw nothing extra.</item>
/// <item>Sweep gradients are a solid color, two-point conical gradients a radial one; gradient strokes use the middle color.</item>
/// <item>Color filters are applied on the CPU: to solid colors as they're drawn, to images once (kept with the image).</item>
/// </list>
/// </remarks>
public sealed class MgCanvasPlayer
{
	const float Huge = 1e5f;

	enum FrameKind
	{
		Save,
		PlatformLayer,
		Layer,
		Picture,
	}

	readonly record struct Frame(FrameKind Kind, RenderMatrix Matrix, RenderMatrix Base, float Alpha, bool Shadowed);

	readonly ICanvas _canvas;
	readonly IMgPlatformCanvas? _platform;
	readonly List<Frame> _frames = new();
	RenderMatrix _matrix = RenderMatrix.Identity;
	RenderMatrix _base = RenderMatrix.Identity;
	float _alpha = 1;
	// A layer's shadow the platform couldn't take is on every draw in it (SetDeviceShadow).
	bool _shadowed;

	public MgCanvasPlayer(ICanvas canvas, IMgPlatformCanvas? platform = null)
	{
		_canvas = canvas;
		_platform = platform;
	}

	/// <summary>
	/// Where drawing can show, in the space the picture is played in (a tile of the window, clipped to it): recorded
	/// pictures (cached subtrees) that fall entirely outside it are skipped instead of played into the clip. Null plays
	/// everything.
	/// </summary>
	public RenderRect? Cull { get; init; }

	/// <summary>Draws the picture in the canvas' current transform and clip; the canvas state is as it was afterwards.</summary>
	public void Play(RenderPicture picture)
	{
		_canvas.SaveState();
		var depth = _frames.Count;
		PlayOps(picture.Ops);
		while (_frames.Count > depth)
			Restore();
		_canvas.RestoreState();
	}

	void PlayOps(DrawOp[] ops)
	{
		foreach (var op in ops)
			PlayOp(op);
	}

	void PlayOp(DrawOp op)
	{
		switch (op)
		{
			case SaveOp:
				_canvas.SaveState();
				_frames.Add(new Frame(FrameKind.Save, _matrix, _base, _alpha, _shadowed));
				break;
			case RestoreOp:
				Restore();
				break;
			case SaveLayerOp layer:
				SaveLayer(layer);
				break;
			case ConcatOp concat:
				Concat(concat.Matrix);
				break;
			case SetMatrixOp set:
				SetMatrix(_base.PreConcat(set.Matrix));
				break;
			case ClipOp clip:
				Clip(clip);
				break;
			case ClearOp clear:
				Clear(clear.Color);
				break;
			case ShapeOp shape:
				DrawShape(shape);
				break;
			case ImageOp image:
				DrawImage(image);
				break;
			case PictureOp picture:
				DrawPicture(picture.Picture);
				break;
			case GlyphsOp glyphs:
				DrawGlyphs(glyphs);
				break;
			case ElevationShadowOp shadow:
				DrawElevationShadow(shadow);
				break;
		}
	}

	// ── State ─────────────────────────────────────────────────────────────

	void SaveLayer(SaveLayerOp layer)
	{
		_canvas.SaveState();
		var paint = layer.Paint;
		var opacity = paint is null ? 1f : paint.Color.Alpha / 255f;
		var blend = paint?.BlendMode ?? RenderBlendMode.SrcOver;
		var shadow = paint?.ImageFilter is RenderDropShadowFilter filter ? ToDevice(filter) : null;
		var frame = new Frame(FrameKind.Layer, _matrix, _base, _alpha, _shadowed);
		var plain = opacity >= 1 && blend == RenderBlendMode.SrcOver && shadow is null;
		if (!plain && _platform is not null && _platform.BeginLayer(_canvas, layer.Bounds, opacity, blend, shadow))
		{
			_frames.Add(frame with { Kind = FrameKind.PlatformLayer });
			return;
		}
		_alpha *= opacity;
		if (shadow is not null)
		{
			SetDeviceShadow(shadow);
			_shadowed = true;
		}
		_frames.Add(frame);
	}

	void Restore()
	{
		if (_frames.Count == 0)
			return;
		var frame = _frames[^1];
		_frames.RemoveAt(_frames.Count - 1);
		if (frame.Kind == FrameKind.PlatformLayer)
			_platform!.EndLayer(_canvas);
		_canvas.RestoreState();
		_matrix = frame.Matrix;
		_base = frame.Base;
		_alpha = frame.Alpha;
		_shadowed = frame.Shadowed;
	}

	void Concat(RenderMatrix matrix)
	{
		if (matrix.IsIdentity)
			return;
		ConcatenateTransform(matrix.ToMatrix3x2());
		_matrix = _matrix.PreConcat(matrix);
	}

	void ConcatenateTransform(System.Numerics.Matrix3x2 matrix)
	{
		if (_platform is null || !_platform.ConcatenateTransform(_canvas, matrix))
			_canvas.ConcatenateTransform(matrix);
	}

	/// <summary>Sets the absolute transform: Maui.Graphics only concatenates, so this concatenates the difference.</summary>
	void SetMatrix(RenderMatrix target)
	{
		if (!_matrix.TryInvert(out var inverse))
			return;
		Concat(inverse.PreConcat(target));
		_matrix = target;
	}

	void Clip(ClipOp clip)
	{
		var r = clip.Rect;
		if (clip.Shape == ClipShape.Rect)
		{
			if (clip.Operation == RenderClipOperation.Intersect)
				_canvas.ClipRectangle(r.Left, r.Top, r.Width, r.Height);
			else
				_canvas.SubtractFromClip(r.Left, r.Top, r.Width, r.Height);
			return;
		}
		if (clip.Operation == RenderClipOperation.Intersect)
			_canvas.ClipPath(clip.Path!, clip.FillType.ToWindingMode());
		else
			_canvas.ClipPath(Outside(clip.Path!), WindingMode.EvenOdd);
	}

	/// <summary>Everything but <paramref name="path"/>: a huge rectangle around it, filled even-odd.</summary>
	static PathF Outside(PathF path)
	{
		var outside = new PathF(path);
		outside.AppendRectangle(-Huge, -Huge, 2 * Huge, 2 * Huge);
		return outside;
	}

	// ── Drawing ───────────────────────────────────────────────────────────

	void Clear(RenderColor color)
	{
		_canvas.SaveState();
		_canvas.BlendMode = BlendMode.Copy;
		_canvas.Alpha = 1;
		_canvas.FillColor = color.ToMauiColor();
		_canvas.FillRectangle(-Huge, -Huge, 2 * Huge, 2 * Huge);
		_canvas.RestoreState();
	}

	void DrawShape(ShapeOp op)
	{
		var paint = op.Paint;
		if (paint.IsInvisible)
			return;
		var shadow = paint.ImageFilter as RenderDropShadowFilter;
		if (shadow is { ShadowOnly: true })
		{
			DrawShadowOnly(ShapePath(op), op.FillType.ToWindingMode(), shadow.Color, shadow.Dx, shadow.Dy, ShadowBlur(shadow));
			return;
		}
		if (shadow is not null)
		{
			_canvas.SaveState();
			SetShadow(shadow);
		}
		_canvas.BlendMode = paint.BlendMode.ToMaui();
		_canvas.Antialias = paint.IsAntialias;
		if (paint.Style != RenderPaintStyle.Stroke && op.Kind != ShapeKind.Line)
			Fill(op, paint);
		if (paint.Style != RenderPaintStyle.Fill || op.Kind == ShapeKind.Line)
			Stroke(op, paint);
		if (shadow is not null)
			_canvas.RestoreState();
	}

	void Fill(ShapeOp op, RenderPaint paint)
	{
		if (paint.Shader is { } shader && ToMauiPaint(shader, paint.ColorFilter) is { } mauiPaint)
		{
			_canvas.Alpha = _alpha * paint.Color.Alpha / 255f;
			// Unit rect: Maui.Graphics maps gradient points as rect.X + p.X * rect.Width, so the points stay absolute.
			_canvas.SetFillPaint(mauiPaint, new RectF(0, 0, 1, 1));
		}
		else
		{
			_canvas.Alpha = _alpha;
			_canvas.FillColor = SolidColor(paint).ToMauiColor();
		}
		var r = op.Rect;
		switch (op.Kind)
		{
			case ShapeKind.Paint:
				_canvas.FillRectangle(-Huge, -Huge, 2 * Huge, 2 * Huge);
				break;
			case ShapeKind.Rect:
				_canvas.FillRectangle(r.Left, r.Top, r.Width, r.Height);
				break;
			case ShapeKind.RoundRect:
				_canvas.FillRoundedRectangle(r.Left, r.Top, r.Width, r.Height, op.Radius);
				break;
			case ShapeKind.Oval:
				_canvas.FillEllipse(r.Left, r.Top, r.Width, r.Height);
				break;
			case ShapeKind.Path:
				_canvas.FillPath(op.Path!, op.FillType.ToWindingMode());
				break;
		}
	}

	void Stroke(ShapeOp op, RenderPaint paint)
	{
		_canvas.Alpha = _alpha;
		_canvas.StrokeColor = SolidColor(paint).ToMauiColor();
		// Skia's hairline (width 0) is one device pixel wide; close enough at 1 unit on dense screens.
		_canvas.StrokeSize = paint.StrokeWidth > 0 ? paint.StrokeWidth : 1;
		_canvas.StrokeLineCap = paint.StrokeCap.ToMaui();
		_canvas.StrokeLineJoin = paint.StrokeJoin.ToMaui();
		_canvas.MiterLimit = paint.StrokeMiter;
		_canvas.StrokeDashPattern = null;
		var r = op.Rect;
		switch (op.Kind)
		{
			case ShapeKind.Rect:
				_canvas.DrawRectangle(r.Left, r.Top, r.Width, r.Height);
				break;
			case ShapeKind.RoundRect:
				_canvas.DrawRoundedRectangle(r.Left, r.Top, r.Width, r.Height, op.Radius);
				break;
			case ShapeKind.Oval:
				_canvas.DrawEllipse(r.Left, r.Top, r.Width, r.Height);
				break;
			case ShapeKind.Line:
				_canvas.DrawLine(op.P0.X, op.P0.Y, op.P1.X, op.P1.Y);
				break;
			case ShapeKind.Path:
				_canvas.DrawPath(op.Path!);
				break;
		}
	}

	/// <summary>The paint's color after its color filter; a shader stands in as its middle color (strokes, sweeps).</summary>
	static RenderColor SolidColor(RenderPaint paint)
	{
		var color = paint.Color;
		if (paint.Shader is { Colors.Length: > 0 } shader)
		{
			var middle = shader.Colors[shader.Colors.Length / 2];
			color = middle.WithAlpha((byte)(middle.Alpha * paint.Color.Alpha / 255));
		}
		return ColorFilters.Apply(color, paint.ColorFilter);
	}

	/// <summary>The gradient as a Maui.Graphics paint in absolute coordinates (see <see cref="Fill"/>), or null when it has no counterpart.</summary>
	static Paint? ToMauiPaint(RenderShader shader, RenderColorFilter? filter)
	{
		var count = shader.Colors.Length;
		if (count == 0)
			return null;
		var stops = new PaintGradientStop[count];
		for (var i = 0; i < count; i++)
		{
			var offset = shader.Positions is { } positions && i < positions.Length ? positions[i] : count == 1 ? 0 : i / (float)(count - 1);
			stops[i] = new PaintGradientStop(offset, ColorFilters.Apply(shader.Colors[i], filter).ToMauiColor());
		}
		var local = shader.LocalMatrix ?? RenderMatrix.Identity;
		switch (shader)
		{
			case RenderLinearGradient linear:
			{
				var start = local.MapPoint(linear.Start);
				var end = local.MapPoint(linear.End);
				return new LinearGradientPaint { GradientStops = stops, StartPoint = new Point(start.X, start.Y), EndPoint = new Point(end.X, end.Y) };
			}
			case RenderRadialGradient radial:
				return Radial(stops, local.MapPoint(radial.Center), radial.Radius * Scale(local));
			case RenderConicalGradient conical:
				return Radial(stops, local.MapPoint(conical.End), Math.Max(conical.EndRadius, conical.StartRadius) * Scale(local));
			default:
				return null;
		}
	}

	static RadialGradientPaint? Radial(PaintGradientStop[] stops, RenderPoint center, float radius)
		=> radius <= 0 ? null : new RadialGradientPaint { GradientStops = stops, Center = new Point(center.X, center.Y), Radius = radius };

	static float Scale(RenderMatrix m)
	{
		var x = m.MapVector(1, 0).Length;
		var y = m.MapVector(0, 1).Length;
		return (x + y) / 2;
	}

	void DrawImage(ImageOp op)
	{
		var image = op.Paint?.ColorFilter is { } filter
			? op.Image.GetFilteredPlatformImage(_platform, filter)
			: op.Image.GetPlatformImage(_platform);
		if (image is null)
			return;
		var paint = op.Paint;
		var shadow = paint?.ImageFilter as RenderDropShadowFilter;
		_canvas.SaveState();
		_canvas.Alpha = _alpha * (paint is null ? 1 : paint.Color.Alpha / 255f);
		_canvas.BlendMode = (paint?.BlendMode ?? RenderBlendMode.SrcOver).ToMaui();
		if (shadow is not null)
			SetShadow(shadow);
		var src = op.Source;
		var dst = op.Dest;
		var w = op.Image.Width;
		var h = op.Image.Height;
		if (src.Left == 0 && src.Top == 0 && src.Width == w && src.Height == h)
		{
			_canvas.DrawImage(image, dst.Left, dst.Top, dst.Width, dst.Height);
		}
		else
		{
			// A part of the image: the whole image scaled so the part lands on the destination, clipped to it.
			var sx = dst.Width / src.Width;
			var sy = dst.Height / src.Height;
			_canvas.ClipRectangle(dst.Left, dst.Top, dst.Width, dst.Height);
			_canvas.DrawImage(image, dst.Left - src.Left * sx, dst.Top - src.Top * sy, w * sx, h * sy);
		}
		_canvas.RestoreState();
	}

	void DrawPicture(RenderPicture picture)
	{
		// A picture's cull rect holds all it paints (its subtree and shadows, see MgView.RecordingBounds), as damage
		// tracking relies on: a pixel to spare for antialiasing.
		if (Cull is { } cull && !picture.CullRect.IsEmpty)
		{
			var bounds = _matrix.MapRect(picture.CullRect);
			if (bounds.Right + 1 < cull.Left || bounds.Left - 1 > cull.Right || bounds.Bottom + 1 < cull.Top || bounds.Top - 1 > cull.Bottom)
				return;
		}
		// A platform recording draws the same only where nothing of the player's state reaches into it.
		if (_platform is not null && _alpha >= 1 && !_shadowed && IsScaleTranslate(_matrix) && _platform.DrawPicture(_canvas, picture, _matrix))
			return;
		_canvas.SaveState();
		_frames.Add(new Frame(FrameKind.Picture, _matrix, _base, _alpha, _shadowed));
		var depth = _frames.Count;
		_base = _matrix;
		PlayOps(picture.Ops);
		while (_frames.Count > depth)
			Restore();
		Restore();
	}

	static bool IsScaleTranslate(in RenderMatrix m)
		=> m.ScaleX > 0 && m.ScaleY > 0 && m.SkewX == 0 && m.SkewY == 0 && m.Persp0 == 0 && m.Persp1 == 0 && m.Persp2 == 1;

	void DrawGlyphs(GlyphsOp op)
	{
		var paint = op.Paint;
		var color = ColorFilters.Apply(paint.Color, paint.ColorFilter);
		if (color.Alpha == 0)
			return;
		var shadow = paint.ImageFilter as RenderDropShadowFilter;
		_canvas.SaveState();
		_canvas.Alpha = _alpha;
		_canvas.BlendMode = paint.BlendMode.ToMaui();
		if (shadow is not null)
			SetShadow(shadow);
		var run = new MgGlyphRunDraw
		{
			Typeface = op.Typeface,
			Size = op.Size,
			SkewX = op.SkewX,
			Embolden = op.Embolden,
			Glyphs = op.Glyphs,
			Positions = op.Positions,
			X = op.X,
			Y = op.Y,
			Color = color,
		};
		if (_platform is null || !_platform.DrawGlyphs(_canvas, run))
			DrawGlyphOutlines(op, color);
		_canvas.RestoreState();
	}

	/// <summary>Glyphs as filled outlines (HarfBuzz reads them from the font): for platforms that can't draw a glyph run.</summary>
	void DrawGlyphOutlines(GlyphsOp op, RenderColor color)
	{
		var typeface = op.Typeface;
		var scale = op.Size / typeface.UnitsPerEm;
		_canvas.FillColor = color.ToMauiColor();
		_canvas.Antialias = true;
		var glyphs = Enumerable.Range(0, op.Glyphs.Length)
			.Select(i => (Outline: typeface.GetGlyphOutline(op.Glyphs[i]), Position: op.Positions[i]))
			.Where(g => g.Outline is not null);
		foreach (var (outline, p) in glyphs)
		{
			_canvas.SaveState();
			// Font units are y-up; the skew is synthetic oblique.
			ConcatenateTransform(System.Numerics.Matrix3x2.CreateScale(scale, -scale)
				* new System.Numerics.Matrix3x2(1, 0, op.SkewX, 1, 0, 0)
				* System.Numerics.Matrix3x2.CreateTranslation(op.X + p.X, op.Y + p.Y));
			_canvas.FillPath(outline!, WindingMode.NonZero);
			if (op.Embolden)
			{
				_canvas.StrokeColor = color.ToMauiColor();
				_canvas.StrokeSize = typeface.UnitsPerEm / 30f;
				_canvas.DrawPath(outline!);
			}
			_canvas.RestoreState();
		}
	}

	void DrawElevationShadow(ElevationShadowOp op)
		=> DrawShadowOnly(op.Path, WindingMode.NonZero, op.Color, 0, op.Elevation * 0.5f, op.Elevation * 1.5f);

	/// <summary>A shadow filter in the picture's device pixels: its offset and blur through the current transform (as Skia's filters are).</summary>
	RenderDropShadowFilter ToDevice(RenderDropShadowFilter shadow)
	{
		var offset = _matrix.MapVector(shadow.Dx, shadow.Dy);
		var scale = Scale(_matrix);
		return new RenderDropShadowFilter(offset.X, offset.Y, shadow.SigmaX * scale, shadow.SigmaY * scale, shadow.Color, shadow.ShadowOnly);
	}

	/// <summary>Only the shadow of a shape: the shape is filled with a shadow, clipped to everything outside it.</summary>
	void DrawShadowOnly(PathF path, WindingMode winding, RenderColor color, float dx, float dy, float blur)
	{
		if (color.Alpha == 0)
			return;
		_canvas.SaveState();
		_canvas.ClipPath(Outside(path), WindingMode.EvenOdd);
		_canvas.Alpha = _alpha;
		SetDeviceShadow(ToDevice(new RenderDropShadowFilter(dx, dy, blur / 2, blur / 2, color, true)));
		_canvas.FillColor = Colors.Black;
		_canvas.FillPath(path, winding);
		_canvas.RestoreState();
	}

	void SetShadow(RenderDropShadowFilter shadow) => SetDeviceShadow(ToDevice(shadow));

	void SetDeviceShadow(RenderDropShadowFilter shadow)
	{
		var blur = ShadowBlur(shadow);
		var (offset, platformBlur) = _platform?.ShadowParameters(_canvas, shadow.Dx, shadow.Dy, blur) ?? (new SizeF(shadow.Dx, shadow.Dy), blur);
		_canvas.SetShadow(offset, platformBlur, shadow.Color.ToMauiColor());
	}

	/// <summary>A Gaussian sigma as a CoreGraphics-style blur radius.</summary>
	static float ShadowBlur(RenderDropShadowFilter shadow) => 2 * Math.Max(shadow.SigmaX, shadow.SigmaY);

	static PathF ShapePath(ShapeOp op)
	{
		if (op.Path is { } path)
			return path;
		var r = op.Rect;
		var result = new PathF();
		switch (op.Kind)
		{
			case ShapeKind.Rect:
				result.AppendRectangle(r.Left, r.Top, r.Width, r.Height);
				break;
			case ShapeKind.RoundRect:
				result.AppendRoundedRectangle(r.Left, r.Top, r.Width, r.Height, op.Radius);
				break;
			case ShapeKind.Oval:
				result.AppendEllipse(r.Left, r.Top, r.Width, r.Height);
				break;
			case ShapeKind.Line:
				result.MoveTo(op.P0.X, op.P0.Y);
				result.LineTo(op.P1.X, op.P1.Y);
				break;
		}
		return result;
	}
}
