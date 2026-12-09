namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>
/// Color filters done on the CPU: Maui.Graphics has none, so a solid color is filtered before it's drawn and an image's
/// pixels are filtered once and kept (<see cref="RenderImage"/>).
/// </summary>
public static class ColorFilters
{
	/// <summary>A value that equals another filter's key when the two filter alike.</summary>
	internal static object Key(RenderColorFilter filter) => filter switch
	{
		RenderBlendColorFilter blend => (blend.Color, blend.Mode),
		RenderMatrixColorFilter matrix => string.Join(',', matrix.Matrix),
		_ => filter,
	};

	public static RenderColor Apply(RenderColor color, RenderColorFilter? filter)
	{
		if (filter is null)
			return color;
		Span<float> c = [color.Red / 255f, color.Green / 255f, color.Blue / 255f, color.Alpha / 255f];
		Filter(c, filter);
		return new RenderColor(ToByte(c[0]), ToByte(c[1]), ToByte(c[2]), ToByte(c[3]));
	}

	/// <summary>A filtered copy of premultiplied RGBA pixels.</summary>
	public static RenderBitmap Apply(RenderBitmap bitmap, RenderColorFilter filter)
	{
		var result = new RenderBitmap(bitmap.Width, bitmap.Height);
		var src = bitmap.Pixels;
		var dst = result.Pixels;
		Span<float> c = stackalloc float[4];
		for (var i = 0; i + 3 < src.Length; i += 4)
		{
			var a = src[i + 3] / 255f;
			c[3] = a;
			if (a > 0)
			{
				c[0] = src[i] / 255f / a;
				c[1] = src[i + 1] / 255f / a;
				c[2] = src[i + 2] / 255f / a;
			}
			else
			{
				c[0] = c[1] = c[2] = 0;
			}
			Filter(c, filter);
			var outA = Math.Clamp(c[3], 0, 1);
			dst[i] = ToByte(c[0] * outA);
			dst[i + 1] = ToByte(c[1] * outA);
			dst[i + 2] = ToByte(c[2] * outA);
			dst[i + 3] = ToByte(outA);
		}
		return result;
	}

	/// <summary>Filters one unpremultiplied RGBA color (0..1) in place.</summary>
	static void Filter(Span<float> c, RenderColorFilter filter)
	{
		switch (filter)
		{
			case RenderBlendColorFilter blend:
				Blend(c, blend.Color, blend.Mode);
				break;
			case RenderMatrixColorFilter matrix:
			{
				var m = matrix.Matrix;
				float r = c[0], g = c[1], b = c[2], a = c[3];
				for (var row = 0; row < 4; row++)
				{
					var o = row * 5;
					c[row] = Math.Clamp(m[o] * r + m[o + 1] * g + m[o + 2] * b + m[o + 3] * a + m[o + 4], 0, 1);
				}
				break;
			}
		}
	}

	/// <summary>The filter color (source) blended over the drawn color (destination), as Skia's blend color filter.</summary>
	static void Blend(Span<float> c, RenderColor color, RenderBlendMode mode)
	{
		float sr = color.Red / 255f, sg = color.Green / 255f, sb = color.Blue / 255f, sa = color.Alpha / 255f;
		float dr = c[0], dg = c[1], db = c[2], da = c[3];
		switch (mode)
		{
			case RenderBlendMode.Src:
				c[0] = sr; c[1] = sg; c[2] = sb; c[3] = sa;
				break;
			case RenderBlendMode.Dst:
				break;
			case RenderBlendMode.SrcIn:
				c[0] = sr; c[1] = sg; c[2] = sb; c[3] = sa * da;
				break;
			case RenderBlendMode.DstIn:
				c[3] = da * sa;
				break;
			case RenderBlendMode.SrcATop:
				// Premultiplied: s*da + d*(1-sa); alpha stays da.
				if (da > 0)
				{
					c[0] = (sr * sa * da + dr * da * (1 - sa)) / da;
					c[1] = (sg * sa * da + dg * da * (1 - sa)) / da;
					c[2] = (sb * sa * da + db * da * (1 - sa)) / da;
				}
				break;
			case RenderBlendMode.Modulate:
			case RenderBlendMode.Multiply:
				c[0] = sr * dr; c[1] = sg * dg; c[2] = sb * db; c[3] = sa * da;
				break;
			case RenderBlendMode.Screen:
				c[0] = sr + dr - sr * dr; c[1] = sg + dg - sg * dg; c[2] = sb + db - sb * db; c[3] = sa + da - sa * da;
				break;
			case RenderBlendMode.SrcOver:
			{
				var a = sa + da * (1 - sa);
				if (a > 0)
				{
					c[0] = (sr * sa + dr * da * (1 - sa)) / a;
					c[1] = (sg * sa + dg * da * (1 - sa)) / a;
					c[2] = (sb * sa + db * da * (1 - sa)) / a;
				}
				c[3] = a;
				break;
			}
			default:
				// The rest are rare on a color filter: treat them as a tint.
				c[0] = sr; c[1] = sg; c[2] = sb; c[3] = sa * da;
				break;
		}
	}

	static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
}
