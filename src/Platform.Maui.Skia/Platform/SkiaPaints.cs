using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>Converts MAUI paints, colors, shapes and shadows to Skia.</summary>
public static class SkiaPaints
{
	public static SKColor ToSK(this Color? color, SKColor fallback = default)
		=> color is null ? fallback : new SKColor((byte)(color.Red * 255), (byte)(color.Green * 255), (byte)(color.Blue * 255), (byte)(color.Alpha * 255));

	public static SKColor WithOpacity(this SKColor color, double opacity)
		=> color.WithAlpha((byte)Math.Clamp(color.Alpha * opacity, 0, 255));

	public static SKRect ToSKRect(this Rect rect) => new((float)rect.Left, (float)rect.Top, (float)rect.Right, (float)rect.Bottom);

	public static Rect ToRect(this SKRect rect) => new(rect.Left, rect.Top, rect.Width, rect.Height);

	public static Point ToPoint(this SKPoint point) => new(point.X, point.Y);

	public static SKPoint ToSKPoint(this Point point) => new((float)point.X, (float)point.Y);

	/// <summary>The solid color of a paint, or null when it is a gradient or image.</summary>
	public static Color? SolidColor(this Paint? paint) => paint is SolidPaint solid ? solid.Color : null;

	/// <summary>A fill paint for <paramref name="paint"/> over <paramref name="bounds"/>, or null when there is nothing to draw.</summary>
	public static SKPaint? Fill(Paint? paint, Rect bounds)
	{
		var result = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
		if (Apply(result, paint, bounds))
			return result;
		result.Dispose();
		return null;
	}

	/// <summary>Sets <paramref name="target"/>'s color or shader from a MAUI paint. Returns false for an empty paint.</summary>
	public static bool Apply(SKPaint target, Paint? paint, Rect bounds)
	{
		switch (paint)
		{
			case null:
				return false;
			case SolidPaint { Color: { } color }:
				target.Color = color.ToSK();
				target.Shader = null;
				return color.Alpha > 0;
			case LinearGradientPaint linear when linear.GradientStops is { Length: > 0 } stops:
			{
				var start = new SKPoint((float)(bounds.X + linear.StartPoint.X * bounds.Width), (float)(bounds.Y + linear.StartPoint.Y * bounds.Height));
				var end = new SKPoint((float)(bounds.X + linear.EndPoint.X * bounds.Width), (float)(bounds.Y + linear.EndPoint.Y * bounds.Height));
				var (colors, positions) = Stops(stops);
				target.IsDither = true;
				target.Color = SKColors.Black;
				target.Shader = SKShader.CreateLinearGradient(start, end, colors, positions, SKShaderTileMode.Clamp);
				return true;
			}
			case RadialGradientPaint radial when radial.GradientStops is { Length: > 0 } stops:
			{
				var center = new SKPoint((float)(bounds.X + radial.Center.X * bounds.Width), (float)(bounds.Y + radial.Center.Y * bounds.Height));
				var radius = (float)(radial.Radius * Math.Max(bounds.Width, bounds.Height));
				var (colors, positions) = Stops(stops);
				target.IsDither = true;
				target.Color = SKColors.Black;
				target.Shader = SKShader.CreateRadialGradient(center, Math.Max(radius, 0.01f), colors, positions, SKShaderTileMode.Clamp);
				return true;
			}
			default:
				return paint.BackgroundColor is { } fallback && Apply(target, new SolidPaint(fallback), bounds);
		}
	}

	static (SKColor[] Colors, float[] Positions) Stops(PaintGradientStop[] stops)
	{
		var ordered = stops.OrderBy(s => s.Offset).ToArray();
		return (ordered.Select(s => s.Color.ToSK()).ToArray(), ordered.Select(s => Math.Clamp(s.Offset, 0f, 1f)).ToArray());
	}

	/// <summary>The outline of a MAUI shape laid over <paramref name="bounds"/>, or null.</summary>
	public static SKPath? ShapePath(IShape shape, Rect bounds)
	{
		// MAUI's shapes build their path at the origin, sized to the rect, and ignore where it is: move it there (a
		// Border's outline inset by half its stroke, which would otherwise straddle the top and left edges).
		var path = shape.PathForBounds(bounds);
		if (path is null)
			return null;
		if (bounds.X != 0 || bounds.Y != 0)
			path.Move((float)bounds.X, (float)bounds.Y);
		return path.AsSkiaPath();
	}

	/// <summary>A drop shadow for a view and its children, or null when the shadow draws nothing.</summary>
	public static SKImageFilter? CreateShadowFilter(IShadow shadow)
	{
		var color = shadow.Paint.SolidColor() ?? Colors.Black;
		var sk = color.ToSK().WithOpacity(shadow.Opacity);
		if (sk.Alpha == 0)
			return null;
		// MAUI's radius is a blur radius; Skia wants a Gaussian sigma (about half of it).
		var sigma = Math.Max(0, shadow.Radius) / 2f;
		return SKImageFilter.CreateDropShadow((float)shadow.Offset.X, (float)shadow.Offset.Y, sigma, sigma, sk);
	}

	/// <summary>A rounded rectangle from MAUI's per-corner radii.</summary>
	public static SKRoundRect RoundRect(Rect bounds, CornerRadius radius)
	{
		var rr = new SKRoundRect();
		var r = new SKRect((float)bounds.Left, (float)bounds.Top, (float)bounds.Right, (float)bounds.Bottom);
		rr.SetRectRadii(r,
		[
			new SKPoint((float)radius.TopLeft, (float)radius.TopLeft),
			new SKPoint((float)radius.TopRight, (float)radius.TopRight),
			new SKPoint((float)radius.BottomRight, (float)radius.BottomRight),
			new SKPoint((float)radius.BottomLeft, (float)radius.BottomLeft),
		]);
		return rr;
	}

	public static SKRoundRect RoundRect(Rect bounds, double radius) => RoundRect(bounds, new CornerRadius(radius));
}
