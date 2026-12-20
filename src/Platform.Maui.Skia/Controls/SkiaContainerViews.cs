using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Controls;

/// <summary>
/// A Border: a stroke shape with a fill, clipping its content to the shape. Plain content views and pages use it
/// too, with no stroke.
/// </summary>
public class SkiaBorderView : SkiaView
{
	/// <summary>Borders, content views and pages draw the same with the pointer over them.</summary>
	protected internal override bool DrawsPointerState => false;

	IShape? _strokeShape;
	Paint? _stroke;
	double _strokeThickness;
	float[]? _dashPattern;
	float _dashOffset;
	LineCap _lineCap;
	LineJoin _lineJoin;
	float _miterLimit = 10;
	bool _clipContent;

	public IShape? StrokeShape { get => _strokeShape; set => SetRef(ref _strokeShape, value); }
	public Paint? Stroke { get => _stroke; set => SetRef(ref _stroke, value); }
	public double StrokeThickness { get => _strokeThickness; set => Set(ref _strokeThickness, value); }
	public float[]? StrokeDashPattern { get => _dashPattern; set => SetRef(ref _dashPattern, value); }
	public float StrokeDashOffset { get => _dashOffset; set => Set(ref _dashOffset, value); }
	public LineCap StrokeLineCap { get => _lineCap; set => Set(ref _lineCap, value); }
	public LineJoin StrokeLineJoin { get => _lineJoin; set => Set(ref _lineJoin, value); }
	public float StrokeMiterLimit { get => _miterLimit; set => Set(ref _miterLimit, value); }

	/// <summary>Clips the children to the shape (always for a Border; for other content views, IsClippedToBounds).</summary>
	public bool ClipContent { get => _clipContent; set => Set(ref _clipContent, value); }

	/// <summary>The outline inset by half the stroke, so the stroke lies inside the bounds as on the native backends.</summary>
	SKPath? ShapePath()
	{
		if (_strokeShape is null)
			return null;
		var inset = Math.Max(0, _strokeThickness) / 2;
		return SkiaPaints.ShapePath(_strokeShape, Bounds.Inflate(-inset, -inset));
	}

	protected override bool HitTestSelf(Point point) => base.HitTestSelf(point) || (_stroke is not null && _strokeThickness > 0);

	protected override void DrawBackground(SKCanvas canvas)
	{
		if (Background is null || Background.IsNullOrEmpty())
			return;
		using var path = ShapePath();
		if (path is null)
		{
			base.DrawBackground(canvas);
			return;
		}
		using var paint = SkiaPaints.Fill(Background, Bounds);
		if (paint is not null)
			canvas.DrawPath(path, paint);
	}

	protected override Rect? ChildClipBounds => _clipContent || ClipsToBounds ? Bounds : null;

	/// <summary>An opaque fill with the children clipped to the shape: the shape casts the shadow.</summary>
	protected override bool HasOpaqueShadowShape => (_clipContent || ClipsToBounds) && IsOpaque(Background) && (_stroke is null || _strokeThickness <= 0 || IsOpaque(_stroke));

	protected override void DrawShadowShape(SKCanvas canvas, SKPaint paint)
	{
		// The stroke is centred on the shape inset by half of it: its outer edge is the bounds.
		var outer = Bounds;
		switch (_strokeShape)
		{
			case Microsoft.Maui.Controls.Shapes.RoundRectangle round:
				// A round rect stays one: the GPU blurs it analytically.
				using (var rr = SkiaPaints.RoundRect(outer, round.CornerRadius))
					canvas.DrawRoundRect(rr, paint);
				return;
			case null or Microsoft.Maui.Controls.Shapes.Rectangle:
				canvas.DrawRect(outer.ToSKRect(), paint);
				return;
		}
		using var path = SkiaPaints.ShapePath(_strokeShape, outer);
		if (path is not null)
			canvas.DrawPath(path, paint);
	}

	protected override void ClipChildren(SKCanvas canvas)
	{
		if (_clipContent || ClipsToBounds)
		{
			using var path = ShapePath();
			if (path is not null)
				canvas.ClipPath(path, antialias: true);
			else
				canvas.ClipRect(Bounds.ToSKRect());
		}
	}

	protected override void OnDrawOverlay(SKCanvas canvas)
	{
		if (_stroke is null || _strokeThickness <= 0)
			return;
		using var path = ShapePath() ?? CreateRect();
		using var paint = new SKPaint
		{
			IsAntialias = true,
			Style = SKPaintStyle.Stroke,
			StrokeWidth = (float)_strokeThickness,
			StrokeCap = _lineCap switch { LineCap.Round => SKStrokeCap.Round, LineCap.Square => SKStrokeCap.Square, _ => SKStrokeCap.Butt },
			StrokeJoin = _lineJoin switch { LineJoin.Round => SKStrokeJoin.Round, LineJoin.Bevel => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter },
			StrokeMiter = _miterLimit,
		};
		if (!SkiaPaints.Apply(paint, _stroke, Bounds))
			return;
		if (_dashPattern is { Length: > 0 } dashes)
		{
			var scaled = dashes.Select(d => d * (float)_strokeThickness).ToArray();
			if (scaled.Length % 2 == 1)
				scaled = scaled.Concat(scaled).ToArray();
			paint.PathEffect = SKPathEffect.CreateDash(scaled, _dashOffset * (float)_strokeThickness);
		}
		canvas.DrawPath(path, paint);
	}

	SKPath CreateRect()
	{
		using var builder = new SKPathBuilder();
		var inset = (float)_strokeThickness / 2;
		builder.AddRect(Bounds.ToSKRect().Shrink(inset, inset));
		return builder.Detach();
	}
}

file static class RectExtensions
{
	public static SKRect Shrink(this SKRect rect, float dx, float dy) => new(rect.Left + dx, rect.Top + dy, rect.Right - dx, rect.Bottom - dy);
}

/// <summary>Draws a MAUI <see cref="IDrawable"/> through Microsoft.Maui.Graphics' Skia canvas (GraphicsView, shapes).</summary>
public class SkiaDrawableView : SkiaView
{
	IDrawable? _drawable;
	readonly SkiaGraphicsCanvas _canvas = new();

	public IDrawable? Drawable { get => _drawable; set => SetRef(ref _drawable, value); }

	/// <summary>
	/// An IDrawable isn't clipped to the rect it gets, and icons' strokes and animations (a bounce, a pulse) reach past
	/// it: a wider margin, so partial frames repaint all of it.
	/// </summary>
	protected override Rect PaintBounds => Bounds.Inflate(DrawableOverflow, DrawableOverflow);

	/// <summary>How far past its bounds a GraphicsView's drawing is assumed to reach, in device-independent units.</summary>
	public const double DrawableOverflow = 16;

	protected override void OnDraw(SKCanvas canvas)
	{
		if (_drawable is null || Width <= 0 || Height <= 0)
			return;
		var save = canvas.Save();
		_canvas.Canvas = canvas;
		try
		{
			_drawable.Draw(_canvas, new RectF(0, 0, (float)Width, (float)Height));
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("IDrawable.Draw", ex);
		}
		finally
		{
			_canvas.Canvas = null;
			canvas.RestoreToCount(save);
		}
	}
}

/// <summary>
/// Microsoft.Maui.Graphics' <see cref="SkiaCanvas"/>, with two of its transforms replaced.
/// <c>ConcatenateTransform</c> (an IDrawable's arbitrary transforms, used by gauges, diagrams and charts) built its
/// matrix in a way SkiaSharp 4 rejects ("The matrix array must have a length of 9"). <c>Scale</c> only scaled stroke
/// widths, font sizes and later translations, not the shapes: an icon drawn in a 24-unit box came out at that size
/// whatever the size of its view, off its center.
/// </summary>
public class SkiaGraphicsCanvas : SkiaCanvas
{
	protected override void PlatformConcatenateTransform(System.Numerics.Matrix3x2 transform)
		=> Canvas.Concat(new SKMatrix(transform.M11, transform.M21, transform.M31, transform.M12, transform.M22, transform.M32, 0, 0, 1));

	// The canvas' own scale covers strokes, text and translations too, so the state's stays at 1.
	protected override void PlatformScale(float xFactor, float yFactor) => Canvas.Scale(xFactor, yFactor);
}
