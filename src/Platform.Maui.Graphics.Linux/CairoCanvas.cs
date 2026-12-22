using System.Numerics;
using Cairo;
using Microsoft.Maui.Graphics.Text;
using Color = Microsoft.Maui.Graphics.Color;
using Context = Cairo.Context;
using Matrix = Cairo.Matrix;

namespace Microsoft.Maui.Platform.MauiGraphics.Linux;

/// <summary>
/// A Microsoft.Maui.Graphics <see cref="ICanvas"/> over a Cairo context (GTK 4's drawing areas draw with Cairo):
/// paths, fills and strokes, linear and radial gradients, clips, transforms, alpha and blend modes. Maui.Graphics ships
/// no Linux canvas; this is it. Cairo has no shadows: a shadow is drawn as an unblurred, half-transparent copy of the
/// shape under it. Text goes through the backend's glyph runs (hinted FreeType glyphs, <see cref="CairoGlyphRuns"/>), not <see cref="DrawString(string, float, float, HorizontalAlignment)"/>.
/// </summary>
public sealed class CairoCanvas : ICanvas
{
	struct State
	{
		public Color Fill;
		public Color Stroke;
		public float StrokeWidth;
		public float Alpha;
		public float[]? Dash;
		public float DashOffset;
		public SizeF ShadowOffset;
		public Color? ShadowColor;
		public Operator Operator;
	}

	readonly List<State> _states = new();
	State _state = Initial;
	Pattern? _fillPattern;

	static readonly State Initial = new() { Fill = Colors.Black, Stroke = Colors.Black, StrokeWidth = 1, Alpha = 1, Operator = Operator.Over };

	public CairoCanvas(Context context) => Context = context;

	/// <summary>The context drawn on (the drawing area's, or an image surface's for the rasterizer).</summary>
	public Context Context { get; set; }

	public float DisplayScale { get; set; } = 1;

	public float StrokeSize { set => _state.StrokeWidth = value; }

	public float MiterLimit { set => Context.MiterLimit = value; }

	public Color StrokeColor { set => _state.Stroke = value ?? Colors.Transparent; }

	public Microsoft.Maui.Graphics.LineCap StrokeLineCap
	{
		set => Context.LineCap = value switch
		{
			Microsoft.Maui.Graphics.LineCap.Round => Cairo.LineCap.Round,
			Microsoft.Maui.Graphics.LineCap.Square => Cairo.LineCap.Square,
			_ => Cairo.LineCap.Butt,
		};
	}

	public Microsoft.Maui.Graphics.LineJoin StrokeLineJoin
	{
		set => Context.LineJoin = value switch
		{
			Microsoft.Maui.Graphics.LineJoin.Round => Cairo.LineJoin.Round,
			Microsoft.Maui.Graphics.LineJoin.Bevel => Cairo.LineJoin.Bevel,
			_ => Cairo.LineJoin.Miter,
		};
	}

	public float[] StrokeDashPattern { set => _state.Dash = value; }

	public float StrokeDashOffset { set => _state.DashOffset = value; }

	public Color FillColor
	{
		set
		{
			_state.Fill = value ?? Colors.Transparent;
			_fillPattern = null;
		}
	}

	public Color FontColor { set { } }

	public IFont Font { set { } }

	public float FontSize { set { } }

	public float Alpha { set => _state.Alpha = value; }

	public bool Antialias { set => Context.Antialias = value ? Cairo.Antialias.Default : Cairo.Antialias.None; }

	public BlendMode BlendMode { set => _state.Operator = ToOperator(value); }

	public void SaveState()
	{
		_states.Add(_state);
		Context.Save();
	}

	public bool RestoreState()
	{
		if (_states.Count == 0)
			return false;
		_state = _states[^1];
		_states.RemoveAt(_states.Count - 1);
		Context.Restore();
		return true;
	}

	public void ResetState()
	{
		while (RestoreState())
		{
		}
	}

	public void SetShadow(SizeF offset, float blur, Color color)
	{
		_state.ShadowOffset = offset;
		_state.ShadowColor = color is null || color.Alpha <= 0 ? null : color;
	}

	public void SetFillPaint(Paint paint, RectF rectangle)
	{
		switch (paint)
		{
			case LinearGradientPaint linear:
			{
				var gradient = new LinearGradient(
					rectangle.X + linear.StartPoint.X * rectangle.Width, rectangle.Y + linear.StartPoint.Y * rectangle.Height,
					rectangle.X + linear.EndPoint.X * rectangle.Width, rectangle.Y + linear.EndPoint.Y * rectangle.Height);
				AddStops(gradient, linear.GradientStops);
				_fillPattern = gradient;
				break;
			}
			case RadialGradientPaint radial:
			{
				var cx = rectangle.X + radial.Center.X * rectangle.Width;
				var cy = rectangle.Y + radial.Center.Y * rectangle.Height;
				var radius = radial.Radius * Math.Max(rectangle.Width, rectangle.Height);
				var gradient = new RadialGradient(cx, cy, 0, cx, cy, Math.Max(0.001, radius));
				AddStops(gradient, radial.GradientStops);
				_fillPattern = gradient;
				break;
			}
			default:
				FillColor = paint?.ForegroundColor ?? Colors.Transparent;
				break;
		}
	}

	static void AddStops(Gradient gradient, PaintGradientStop[] stops)
	{
		gradient.Extend = Extend.Pad;
		foreach (var stop in stops)
		{
			var c = stop.Color ?? Colors.Transparent;
			gradient.AddColorStopRgba(Math.Clamp(stop.Offset, 0, 1), c.Red, c.Green, c.Blue, c.Alpha);
		}
	}

	// ── Transforms and clips ───────────────────────────────────────────────

	public void Rotate(float degrees, float x, float y)
	{
		Context.Translate(x, y);
		Context.Rotate(degrees * Math.PI / 180);
		Context.Translate(-x, -y);
	}

	public void Rotate(float degrees) => Context.Rotate(degrees * Math.PI / 180);

	public void Scale(float sx, float sy) => Context.Scale(sx, sy);

	public void Translate(float tx, float ty) => Context.Translate(tx, ty);

	public void ConcatenateTransform(Matrix3x2 m)
	{
		var matrix = new Matrix();
		matrix.Init(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);
		Context.Transform(matrix);
	}

	public void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
	{
		AppendPath(path);
		Context.FillRule = windingMode == WindingMode.EvenOdd ? FillRule.EvenOdd : FillRule.Winding;
		Context.Clip();
	}

	public void ClipRectangle(float x, float y, float width, float height)
	{
		Context.NewPath();
		Context.Rectangle(x, y, width, height);
		Context.Clip();
	}

	public void SubtractFromClip(float x, float y, float width, float height)
	{
		Context.NewPath();
		Context.Rectangle(-1e5, -1e5, 2e5, 2e5);
		Context.Rectangle(x, y, width, height);
		Context.FillRule = FillRule.EvenOdd;
		Context.Clip();
	}

	// ── Drawing ────────────────────────────────────────────────────────────

	public void FillPath(PathF path, WindingMode windingMode)
		=> FillShape(() => AppendPath(path), windingMode == WindingMode.EvenOdd);

	public void DrawPath(PathF path) => StrokeShape(() => AppendPath(path));

	public void DrawLine(float x1, float y1, float x2, float y2) => StrokeShape(() =>
	{
		Context.MoveTo(x1, y1);
		Context.LineTo(x2, y2);
	});

	public void DrawArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool closed)
	{
		var path = new PathF();
		path.AddArc(x, y, x + width, y + height, startAngle, endAngle, clockwise);
		if (closed)
			path.Close();
		DrawPath(path);
	}

	public void FillArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise)
	{
		var path = new PathF();
		path.AddArc(x, y, x + width, y + height, startAngle, endAngle, clockwise);
		path.Close();
		FillPath(path, WindingMode.NonZero);
	}

	public void DrawRectangle(float x, float y, float width, float height) => StrokeShape(() => Context.Rectangle(x, y, width, height));

	public void FillRectangle(float x, float y, float width, float height) => FillShape(() => Context.Rectangle(x, y, width, height), false);

	public void DrawRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		=> StrokeShape(() => RoundedRectangle(x, y, width, height, cornerRadius));

	public void FillRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		=> FillShape(() => RoundedRectangle(x, y, width, height, cornerRadius), false);

	public void DrawEllipse(float x, float y, float width, float height) => StrokeShape(() => Ellipse(x, y, width, height));

	public void FillEllipse(float x, float y, float width, float height) => FillShape(() => Ellipse(x, y, width, height), false);

	public void DrawString(string value, float x, float y, HorizontalAlignment horizontalAlignment)
	{
	}

	public void DrawString(string value, float x, float y, float width, float height, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment, TextFlow textFlow = TextFlow.ClipBounds, float lineSpacingAdjustment = 0)
	{
	}

	public void DrawText(IAttributedText value, float x, float y, float width, float height)
	{
	}

	public void DrawImage(Microsoft.Maui.Graphics.IImage image, float x, float y, float width, float height)
	{
		if (image is not CairoImage { Surface: { } surface } || width <= 0 || height <= 0)
			return;
		Context.Save();
		Context.Translate(x, y);
		Context.Scale(width / surface.Width, height / surface.Height);
		Context.SetSourceSurface(surface, 0, 0);
		Context.Operator = _state.Operator;
		Context.PaintWithAlpha(_state.Alpha);
		Context.Restore();
	}

	public SizeF GetStringSize(string value, IFont font, float fontSize) => new(value.Length * fontSize * 0.55f, fontSize * 1.2f);

	public SizeF GetStringSize(string value, IFont font, float fontSize, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment)
		=> GetStringSize(value, font, fontSize);

	/// <summary>A glyph run, hinted, with FreeType through cairo-ft (<see cref="CairoGlyphRuns"/>); false to fill its outlines instead.</summary>
	internal bool DrawGlyphRun(in MgGlyphRunDraw run)
	{
		Context.Operator = _state.Operator;
		return CairoGlyphRuns.Draw(Context, run, _state.Alpha, _state.ShadowOffset, _state.ShadowColor);
	}

	// ── Helpers ────────────────────────────────────────────────────────────

	void FillShape(Action shape, bool evenOdd)
	{
		Context.FillRule = evenOdd ? FillRule.EvenOdd : FillRule.Winding;
		Context.Operator = _state.Operator;
		if (_state.ShadowColor is { } shadow)
		{
			Context.Save();
			Context.Translate(_state.ShadowOffset.Width, _state.ShadowOffset.Height);
			Context.NewPath();
			shape();
			Context.SetSourceRgba(shadow.Red, shadow.Green, shadow.Blue, shadow.Alpha * 0.5 * _state.Alpha);
			Context.Fill();
			Context.Restore();
		}
		Context.NewPath();
		shape();
		if (_fillPattern is { } pattern)
		{
			Context.Save();
			Context.Clip();
			Context.SetSource(pattern);
			Context.PaintWithAlpha(_state.Alpha);
			Context.Restore();
			pattern.Dispose();
			_fillPattern = null;
			return;
		}
		var c = _state.Fill;
		Context.SetSourceRgba(c.Red, c.Green, c.Blue, c.Alpha * _state.Alpha);
		Context.Fill();
	}

	void StrokeShape(Action shape)
	{
		Context.Operator = _state.Operator;
		Context.LineWidth = _state.StrokeWidth;
		if (_state.Dash is { Length: > 0 } dash)
			Context.SetDash(dash.Select(d => (double)(d * _state.StrokeWidth)).ToArray(), _state.DashOffset * _state.StrokeWidth);
		else
			Context.SetDash([], 0);
		Context.NewPath();
		shape();
		var c = _state.Stroke;
		Context.SetSourceRgba(c.Red, c.Green, c.Blue, c.Alpha * _state.Alpha);
		Context.Stroke();
	}

	void AppendPath(PathF path)
	{
		Context.NewPath();
		var source = path.SegmentTypes.Any(t => t == PathOperation.Arc) ? path.GetFlattenedPath() : path;
		var points = source.Points.ToArray();
		var p = 0;
		var last = PointF.Zero;
		foreach (var type in source.SegmentTypes)
		{
			switch (type)
			{
				case PathOperation.Move when p < points.Length:
					last = points[p++];
					Context.MoveTo(last.X, last.Y);
					break;
				case PathOperation.Line when p < points.Length:
					last = points[p++];
					Context.LineTo(last.X, last.Y);
					break;
				case PathOperation.Quad when p + 1 < points.Length:
				{
					// Cairo has cubics only: the quadratic's control points, elevated.
					var c = points[p++];
					var end = points[p++];
					Context.CurveTo(last.X + 2f / 3 * (c.X - last.X), last.Y + 2f / 3 * (c.Y - last.Y),
						end.X + 2f / 3 * (c.X - end.X), end.Y + 2f / 3 * (c.Y - end.Y), end.X, end.Y);
					last = end;
					break;
				}
				case PathOperation.Cubic when p + 2 < points.Length:
				{
					var c1 = points[p++];
					var c2 = points[p++];
					last = points[p++];
					Context.CurveTo(c1.X, c1.Y, c2.X, c2.Y, last.X, last.Y);
					break;
				}
				case PathOperation.Close:
					Context.ClosePath();
					break;
			}
		}
	}

	void RoundedRectangle(float x, float y, float width, float height, float radius)
	{
		var r = Math.Max(0, Math.Min(radius, Math.Min(width, height) / 2));
		if (r <= 0)
		{
			Context.Rectangle(x, y, width, height);
			return;
		}
		Context.NewSubPath();
		Context.Arc(x + width - r, y + r, r, -Math.PI / 2, 0);
		Context.Arc(x + width - r, y + height - r, r, 0, Math.PI / 2);
		Context.Arc(x + r, y + height - r, r, Math.PI / 2, Math.PI);
		Context.Arc(x + r, y + r, r, Math.PI, Math.PI * 1.5);
		Context.ClosePath();
	}

	void Ellipse(float x, float y, float width, float height)
	{
		if (width <= 0 || height <= 0)
			return;
		Context.Save();
		Context.Translate(x + width / 2, y + height / 2);
		Context.Scale(width / 2, height / 2);
		Context.NewSubPath();
		Context.Arc(0, 0, 1, 0, Math.PI * 2);
		Context.Restore();
	}

	internal static Operator ToOperator(BlendMode mode) => mode switch
	{
		BlendMode.Multiply => Operator.Multiply,
		BlendMode.Screen => Operator.Screen,
		BlendMode.Overlay => Operator.Overlay,
		BlendMode.Darken => Operator.Darken,
		BlendMode.Lighten => Operator.Lighten,
		BlendMode.ColorDodge => Operator.ColorDodge,
		BlendMode.ColorBurn => Operator.ColorBurn,
		BlendMode.SoftLight => Operator.SoftLight,
		BlendMode.HardLight => Operator.HardLight,
		BlendMode.Difference => Operator.Difference,
		BlendMode.Exclusion => Operator.Exclusion,
		BlendMode.Hue => Operator.HslHue,
		BlendMode.Saturation => Operator.HslSaturation,
		BlendMode.Color => Operator.HslColor,
		BlendMode.Luminosity => Operator.HslLuminosity,
		BlendMode.Clear => Operator.Clear,
		BlendMode.Copy => Operator.Source,
		BlendMode.SourceIn => Operator.In,
		BlendMode.SourceOut => Operator.Out,
		BlendMode.SourceAtop => Operator.Atop,
		BlendMode.DestinationOver => Operator.DestOver,
		BlendMode.DestinationIn => Operator.DestIn,
		BlendMode.DestinationOut => Operator.DestOut,
		BlendMode.DestinationAtop => Operator.DestAtop,
		BlendMode.Xor => Operator.Xor,
		BlendMode.PlusDarker => Operator.Darken,
		BlendMode.PlusLighter => Operator.Add,
		_ => Operator.Over,
	};
}

/// <summary>A bitmap as a Cairo image surface (ARGB32: premultiplied BGRA in memory on little-endian machines).</summary>
public sealed class CairoImage : Microsoft.Maui.Graphics.IImage
{
	internal CairoImage(RenderBitmap bitmap)
	{
		Surface = new ImageSurface(Format.Argb32, bitmap.Width, bitmap.Height);
		var data = Surface.GetData();
		var stride = Surface.Stride;
		var src = bitmap.Pixels;
		for (var y = 0; y < bitmap.Height; y++)
		{
			var row = data.Slice(y * stride, bitmap.Width * 4);
			for (var x = 0; x < bitmap.Width; x++)
			{
				var i = (y * bitmap.Width + x) * 4;
				row[x * 4] = src[i + 2];
				row[x * 4 + 1] = src[i + 1];
				row[x * 4 + 2] = src[i];
				row[x * 4 + 3] = src[i + 3];
			}
		}
		Surface.MarkDirty();
		Width = bitmap.Width;
		Height = bitmap.Height;
	}

	internal ImageSurface? Surface { get; private set; }

	public float Width { get; }

	public float Height { get; }

	public Microsoft.Maui.Graphics.IImage Downsize(float maxWidthOrHeight, bool disposeOriginal = false) => this;

	public Microsoft.Maui.Graphics.IImage Downsize(float maxWidth, float maxHeight, bool disposeOriginal = false) => this;

	public Microsoft.Maui.Graphics.IImage Resize(float width, float height, ResizeMode resizeMode = ResizeMode.Fit, bool disposeOriginal = false) => this;

	public void Save(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1) => throw new NotSupportedException();

	public Task SaveAsync(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1) => throw new NotSupportedException();

	public Microsoft.Maui.Graphics.IImage ToPlatformImage() => this;

	public void Draw(ICanvas canvas, RectF dirtyRect) => canvas.DrawImage(this, dirtyRect.X, dirtyRect.Y, Width, Height);

	public void Dispose()
	{
		Surface?.Dispose();
		Surface = null;
	}
}

/// <summary>
/// What Cairo does beyond <see cref="ICanvas"/>: transparency layers (push_group / pop_group, painted with their alpha
/// and operator), images, and glyph runs drawn hinted by FreeType (<see cref="CairoGlyphRuns"/>; their outlines where
/// it can't).
/// </summary>
public sealed class LinuxCanvas : IMgPlatformCanvas
{
	readonly Stack<(float Opacity, Operator Operator)> _layers = new();

	public bool DrawGlyphs(ICanvas canvas, in MgGlyphRunDraw run) => canvas is CairoCanvas cairo && cairo.DrawGlyphRun(run);

	public bool BeginLayer(ICanvas canvas, RenderRect? bounds, float opacity, RenderBlendMode blendMode, RenderDropShadowFilter? shadow)
	{
		if (shadow is not null || canvas is not CairoCanvas cairo)
			return false;
		_layers.Push((opacity, CairoCanvas.ToOperator(blendMode.ToMaui())));
		cairo.Context.PushGroup();
		return true;
	}

	public void EndLayer(ICanvas canvas)
	{
		if (canvas is not CairoCanvas cairo || _layers.Count == 0)
			return;
		var (opacity, op) = _layers.Pop();
		cairo.Context.PopGroupToSource();
		cairo.Context.Save();
		cairo.Context.Operator = op;
		cairo.Context.PaintWithAlpha(opacity);
		cairo.Context.Restore();
	}

	public Microsoft.Maui.Graphics.IImage? CreateImage(RenderBitmap bitmap) => new CairoImage(bitmap);

	/// <summary><see cref="MgGraphics.Rasterizer"/>: the same player into a Cairo image surface.</summary>
	public static RenderBitmap? Rasterize(RenderPicture picture, int width, int height)
	{
		using var surface = new ImageSurface(Format.Argb32, width, height);
		using (var context = new Context(surface))
			new MgCanvasPlayer(new CairoCanvas(context), MgGraphics.Platform).Play(picture);
		surface.Flush();
		var data = surface.GetData();
		var stride = surface.Stride;
		var bitmap = new RenderBitmap(width, height);
		for (var y = 0; y < height; y++)
		{
			for (var x = 0; x < width; x++)
			{
				var s = y * stride + x * 4;
				var d = (y * width + x) * 4;
				bitmap.Pixels[d] = data[s + 2];
				bitmap.Pixels[d + 1] = data[s + 1];
				bitmap.Pixels[d + 2] = data[s];
				bitmap.Pixels[d + 3] = data[s + 3];
			}
		}
		return bitmap;
	}
}
