using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>
/// A Border: a stroke shape with a fill, clipping its content to the shape. Plain content views and pages use it
/// too, with no stroke.
/// </summary>
public class ImpellerBorderView : ImpellerView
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
	RenderPath? ShapePath()
	{
		if (_strokeShape is null)
			return null;
		var inset = Math.Max(0, _strokeThickness) / 2;
		return ImpellerPaints.ShapePath(_strokeShape, Bounds.Inflate(-inset, -inset));
	}

	protected override bool HitTestSelf(Point point) => base.HitTestSelf(point) || (_stroke is not null && _strokeThickness > 0);

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		if (Background is null || Background.IsNullOrEmpty())
			return;
		var path = ShapePath();
		if (path is null)
		{
			base.DrawBackground(canvas);
			return;
		}
		var paint = ImpellerPaints.Fill(Background, Bounds);
		if (paint is not null)
			canvas.DrawPath(path, paint);
	}

	protected override Rect? ChildClipBounds => _clipContent || ClipsToBounds ? Bounds : null;

	/// <summary>An opaque fill with the children clipped to the shape: the shape casts the shadow.</summary>
	protected override bool HasOpaqueShadowShape => (_clipContent || ClipsToBounds) && IsOpaque(Background) && (_stroke is null || _strokeThickness <= 0 || IsOpaque(_stroke));

	protected override void DrawShadowShape(ImpellerCanvas canvas, RenderPaint paint)
	{
		// The stroke is centred on the shape inset by half of it: its outer edge is the bounds.
		var outer = Bounds;
		switch (_strokeShape)
		{
			case Microsoft.Maui.Controls.Shapes.RoundRectangle round:
				canvas.DrawRoundRect(ImpellerPaints.RoundRect(outer, round.CornerRadius), paint);
				return;
			case null or Microsoft.Maui.Controls.Shapes.Rectangle:
				canvas.DrawRect(outer.ToRenderRect(), paint);
				return;
		}
		var path = ImpellerPaints.ShapePath(_strokeShape, outer);
		if (path is not null)
			canvas.DrawPath(path, paint);
	}

	protected override void ClipChildren(ImpellerCanvas canvas)
	{
		if (_clipContent || ClipsToBounds)
		{
			var path = ShapePath();
			if (path is not null)
				canvas.ClipPath(path, antialias: true);
			else
				canvas.ClipRect(Bounds.ToRenderRect());
		}
	}

	protected override void OnDrawOverlay(ImpellerCanvas canvas)
	{
		if (_stroke is null || _strokeThickness <= 0)
			return;
		var path = ShapePath() ?? CreateRect();
		var paint = new RenderPaint
		{
			IsAntialias = true,
			Style = RenderPaintStyle.Stroke,
			StrokeWidth = (float)_strokeThickness,
			StrokeCap = _lineCap switch { LineCap.Round => RenderStrokeCap.Round, LineCap.Square => RenderStrokeCap.Square, _ => RenderStrokeCap.Butt },
			StrokeJoin = _lineJoin switch { LineJoin.Round => RenderStrokeJoin.Round, LineJoin.Bevel => RenderStrokeJoin.Bevel, _ => RenderStrokeJoin.Miter },
			StrokeMiter = _miterLimit,
		};
		if (!ImpellerPaints.Apply(paint, _stroke, Bounds))
			return;
		if (_dashPattern is { Length: > 0 } dashes)
		{
			var scaled = dashes.Select(d => d * (float)_strokeThickness).ToArray();
			if (scaled.Length % 2 == 1)
				scaled = scaled.Concat(scaled).ToArray();
			paint.PathEffect = RenderPathEffect.CreateDash(scaled, _dashOffset * (float)_strokeThickness);
		}
		canvas.DrawPath(path, paint);
	}

	RenderPath CreateRect()
	{
		var path = new RenderPath();
		var inset = (float)_strokeThickness / 2;
		path.AddRect(Bounds.ToRenderRect().Shrink(inset, inset));
		return path;
	}
}

file static class RectExtensions
{
	public static RenderRect Shrink(this RenderRect rect, float dx, float dy) => new(rect.Left + dx, rect.Top + dy, rect.Right - dx, rect.Bottom - dy);
}

/// <summary>Draws a MAUI <see cref="IDrawable"/> through Microsoft.Maui.Graphics' Impeller canvas (GraphicsView, shapes).</summary>
public class ImpellerDrawableView : ImpellerView
{
	IDrawable? _drawable;
	readonly ImpellerGraphicsCanvas _canvas = new();

	public IDrawable? Drawable { get => _drawable; set => SetRef(ref _drawable, value); }

	/// <summary>
	/// An IDrawable isn't clipped to the rect it gets, and icons' strokes and animations (a bounce, a pulse) reach past
	/// it: a wider margin, so partial frames repaint all of it.
	/// </summary>
	protected override Rect PaintBounds => Bounds.Inflate(DrawableOverflow, DrawableOverflow);

	/// <summary>How far past its bounds a GraphicsView's drawing is assumed to reach, in device-independent units.</summary>
	public const double DrawableOverflow = 16;

	protected override void OnDraw(ImpellerCanvas canvas)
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
			ImpellerDiagnostics.ReportUnhandled("IDrawable.Draw", ex);
		}
		finally
		{
			_canvas.Canvas = null;
			canvas.RestoreToCount(save);
		}
	}
}
