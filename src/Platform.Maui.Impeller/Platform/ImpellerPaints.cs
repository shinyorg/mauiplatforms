using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>Converts MAUI paints, colors, shapes and shadows to Impeller.</summary>
public static class ImpellerPaints
{
	public static RenderColor ToRender(this Color? color, RenderColor fallback = default)
		=> color is null ? fallback : new RenderColor((byte)(color.Red * 255), (byte)(color.Green * 255), (byte)(color.Blue * 255), (byte)(color.Alpha * 255));

	public static RenderColor WithOpacity(this RenderColor color, double opacity)
		=> color.WithAlpha((byte)Math.Clamp(color.Alpha * opacity, 0, 255));

	public static RenderRect ToSKRect(this Rect rect) => new((float)rect.Left, (float)rect.Top, (float)rect.Right, (float)rect.Bottom);

	public static RenderPoint ToSKPoint(this Point point) => new((float)point.X, (float)point.Y);

	/// <summary>The solid color of a paint, or null when it is a gradient or image.</summary>
	public static Color? SolidColor(this Paint? paint) => paint is SolidPaint solid ? solid.Color : null;

	/// <summary>A fill paint for <paramref name="paint"/> over <paramref name="bounds"/>, or null when there is nothing to draw.</summary>
	public static RenderPaint? Fill(Paint? paint, Rect bounds)
	{
		var result = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Fill };
		if (Apply(result, paint, bounds))
			return result;
		return null;
	}

	/// <summary>Sets <paramref name="target"/>'s color or shader from a MAUI paint. Returns false for an empty paint.</summary>
	public static bool Apply(RenderPaint target, Paint? paint, Rect bounds)
	{
		switch (paint)
		{
			case null:
				return false;
			case SolidPaint { Color: { } color }:
				target.Color = color.ToRender();
				target.Shader = null;
				return color.Alpha > 0;
			case LinearGradientPaint linear when linear.GradientStops is { Length: > 0 } stops:
			{
				var start = new RenderPoint((float)(bounds.X + linear.StartPoint.X * bounds.Width), (float)(bounds.Y + linear.StartPoint.Y * bounds.Height));
				var end = new RenderPoint((float)(bounds.X + linear.EndPoint.X * bounds.Width), (float)(bounds.Y + linear.EndPoint.Y * bounds.Height));
				var (colors, positions) = Stops(stops);
				target.IsDither = true;
				target.Color = RenderColors.Black;
				target.Shader = RenderShader.CreateLinearGradient(start, end, colors, positions, RenderShaderTileMode.Clamp);
				return true;
			}
			case RadialGradientPaint radial when radial.GradientStops is { Length: > 0 } stops:
			{
				var center = new RenderPoint((float)(bounds.X + radial.Center.X * bounds.Width), (float)(bounds.Y + radial.Center.Y * bounds.Height));
				var radius = (float)(radial.Radius * Math.Max(bounds.Width, bounds.Height));
				var (colors, positions) = Stops(stops);
				target.IsDither = true;
				target.Color = RenderColors.Black;
				target.Shader = RenderShader.CreateRadialGradient(center, Math.Max(radius, 0.01f), colors, positions, RenderShaderTileMode.Clamp);
				return true;
			}
			default:
				return paint.BackgroundColor is { } fallback && Apply(target, new SolidPaint(fallback), bounds);
		}
	}

	static (RenderColor[] Colors, float[] Positions) Stops(PaintGradientStop[] stops)
	{
		var ordered = stops.OrderBy(s => s.Offset).ToArray();
		return (ordered.Select(s => s.Color.ToRender()).ToArray(), ordered.Select(s => Math.Clamp(s.Offset, 0f, 1f)).ToArray());
	}

	/// <summary>The outline of a MAUI shape laid over <paramref name="bounds"/>, or null.</summary>
	public static RenderPath? ShapePath(IShape shape, Rect bounds)
	{
		// MAUI's shapes build their path at the origin, sized to the rect, and ignore where it is: move it there (a
		// Border's outline inset by half its stroke, which would otherwise straddle the top and left edges).
		var path = shape.PathForBounds(bounds);
		if (path is null)
			return null;
		if (bounds.X != 0 || bounds.Y != 0)
			path.Move((float)bounds.X, (float)bounds.Y);
		return RenderPath.FromPathF(path);
	}

	/// <summary>A drop shadow for a view and its children, or null when the shadow draws nothing.</summary>
	public static RenderImageFilter? CreateShadowFilter(IShadow shadow)
	{
		var color = shadow.Paint.SolidColor() ?? Colors.Black;
		var sk = color.ToRender().WithOpacity(shadow.Opacity);
		if (sk.Alpha == 0)
			return null;
		// MAUI's radius is a blur radius; Impeller wants a Gaussian sigma (about half of it).
		var sigma = Math.Max(0, shadow.Radius) / 2f;
		return RenderImageFilter.CreateDropShadow((float)shadow.Offset.X, (float)shadow.Offset.Y, sigma, sigma, sk);
	}

	/// <summary>A rounded rectangle from MAUI's per-corner radii.</summary>
	public static RenderRoundRect RoundRect(Rect bounds, CornerRadius radius)
	{
		var rr = new RenderRoundRect();
		var r = new RenderRect((float)bounds.Left, (float)bounds.Top, (float)bounds.Right, (float)bounds.Bottom);
		rr.SetRectRadii(r,
		[
			new RenderPoint((float)radius.TopLeft, (float)radius.TopLeft),
			new RenderPoint((float)radius.TopRight, (float)radius.TopRight),
			new RenderPoint((float)radius.BottomRight, (float)radius.BottomRight),
			new RenderPoint((float)radius.BottomLeft, (float)radius.BottomLeft),
		]);
		return rr;
	}

	public static RenderRoundRect RoundRect(Rect bounds, double radius) => RoundRect(bounds, new CornerRadius(radius));
}
