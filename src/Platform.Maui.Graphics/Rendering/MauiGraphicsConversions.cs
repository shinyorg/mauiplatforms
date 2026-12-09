using System.Numerics;
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>Conversions between the backend's drawing types and Microsoft.Maui.Graphics.</summary>
public static class MauiGraphicsConversions
{
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Color ToMauiColor(this RenderColor c) => new(c.Red / 255f, c.Green / 255f, c.Blue / 255f, c.Alpha / 255f);

	public static Color ToMauiColor(this RenderColor c, float opacity) => new(c.Red / 255f, c.Green / 255f, c.Blue / 255f, c.Alpha / 255f * opacity);

	/// <summary>An affine transform as a <see cref="Matrix3x2"/> (perspective is dropped: Maui.Graphics has none).</summary>
	public static Matrix3x2 ToMatrix3x2(this RenderMatrix m) => new(m.ScaleX, m.SkewY, m.SkewX, m.ScaleY, m.TransX, m.TransY);

	public static BlendMode ToMaui(this RenderBlendMode mode) => mode switch
	{
		RenderBlendMode.Clear => BlendMode.Clear,
		RenderBlendMode.Src => BlendMode.Copy,
		RenderBlendMode.DstOver => BlendMode.DestinationOver,
		RenderBlendMode.SrcIn => BlendMode.SourceIn,
		RenderBlendMode.DstIn => BlendMode.DestinationIn,
		RenderBlendMode.SrcOut => BlendMode.SourceOut,
		RenderBlendMode.DstOut => BlendMode.DestinationOut,
		RenderBlendMode.SrcATop => BlendMode.SourceAtop,
		RenderBlendMode.DstATop => BlendMode.DestinationAtop,
		RenderBlendMode.Xor => BlendMode.Xor,
		RenderBlendMode.Plus => BlendMode.PlusLighter,
		RenderBlendMode.Modulate => BlendMode.Multiply,
		RenderBlendMode.Screen => BlendMode.Screen,
		RenderBlendMode.Overlay => BlendMode.Overlay,
		RenderBlendMode.Darken => BlendMode.Darken,
		RenderBlendMode.Lighten => BlendMode.Lighten,
		RenderBlendMode.ColorDodge => BlendMode.ColorDodge,
		RenderBlendMode.ColorBurn => BlendMode.ColorBurn,
		RenderBlendMode.HardLight => BlendMode.HardLight,
		RenderBlendMode.SoftLight => BlendMode.SoftLight,
		RenderBlendMode.Difference => BlendMode.Difference,
		RenderBlendMode.Exclusion => BlendMode.Exclusion,
		RenderBlendMode.Multiply => BlendMode.Multiply,
		RenderBlendMode.Hue => BlendMode.Hue,
		RenderBlendMode.Saturation => BlendMode.Saturation,
		RenderBlendMode.Color => BlendMode.Color,
		RenderBlendMode.Luminosity => BlendMode.Luminosity,
		_ => BlendMode.Normal,
	};

	public static LineCap ToMaui(this RenderStrokeCap cap) => cap switch
	{
		RenderStrokeCap.Round => LineCap.Round,
		RenderStrokeCap.Square => LineCap.Square,
		_ => LineCap.Butt,
	};

	public static LineJoin ToMaui(this RenderStrokeJoin join) => join switch
	{
		RenderStrokeJoin.Round => LineJoin.Round,
		RenderStrokeJoin.Bevel => LineJoin.Bevel,
		_ => LineJoin.Miter,
	};

	public static WindingMode ToWindingMode(this RenderPathFillType fillType)
		=> fillType is RenderPathFillType.EvenOdd or RenderPathFillType.InverseEvenOdd ? WindingMode.EvenOdd : WindingMode.NonZero;

	/// <summary>A new <see cref="PathF"/> with the same outline (conics become cubics: Maui.Graphics has none).</summary>
	public static PathF ToPathF(this RenderPath path)
	{
		var result = new PathF();
		foreach (var s in path.Segments())
		{
			switch (s.Verb)
			{
				case RenderPathVerb.Move:
					result.MoveTo(s.P0.X, s.P0.Y);
					break;
				case RenderPathVerb.Line:
					result.LineTo(s.P1.X, s.P1.Y);
					break;
				case RenderPathVerb.Quad:
					result.QuadTo(s.P1.X, s.P1.Y, s.P2.X, s.P2.Y);
					break;
				case RenderPathVerb.Conic:
				{
					var (c1, c2) = RenderPath.ConicToCubic(s.P0, s.P1, s.P2, s.Weight);
					result.CurveTo(c1.X, c1.Y, c2.X, c2.Y, s.P2.X, s.P2.Y);
					break;
				}
				case RenderPathVerb.Cubic:
					result.CurveTo(s.P1.X, s.P1.Y, s.P2.X, s.P2.Y, s.P3.X, s.P3.Y);
					break;
				case RenderPathVerb.Close:
					result.Close();
					break;
			}
		}
		return result;
	}
}

/// <summary>
/// <see cref="PathF"/>s for <see cref="RenderPath"/>s, made on first draw and kept while the path is unchanged. A
/// changed path gets a new one: recorded frames keep the outline the path had when it was drawn.
/// </summary>
static class PlatformPaths
{
	sealed class Entry
	{
		public int Version = -1;
		public PathF? Path;
	}

	static readonly ConditionalWeakTable<RenderPath, Entry> Cache = new();

	public static PathF Get(RenderPath path)
	{
		var entry = Cache.GetOrCreateValue(path);
		lock (entry)
		{
			if (entry.Version == path.Version && entry.Path is { } cached)
				return cached;
			entry.Path = path.ToPathF();
			entry.Version = path.Version;
			return entry.Path;
		}
	}
}
