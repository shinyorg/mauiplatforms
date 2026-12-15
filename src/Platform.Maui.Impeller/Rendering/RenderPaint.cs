namespace Microsoft.Maui.Platform.Impeller;

public enum RenderPaintStyle
{
	Fill,
	Stroke,
	StrokeAndFill,
}

public enum RenderStrokeCap
{
	Butt,
	Round,
	Square,
}

public enum RenderStrokeJoin
{
	Miter,
	Round,
	Bevel,
}

/// <summary>Porter-Duff and separable/non-separable blend modes, in Skia's (and Impeller's) order.</summary>
public enum RenderBlendMode
{
	Clear,
	Src,
	Dst,
	SrcOver,
	DstOver,
	SrcIn,
	DstIn,
	SrcOut,
	DstOut,
	SrcATop,
	DstATop,
	Xor,
	Plus,
	Modulate,
	Screen,
	Overlay,
	Darken,
	Lighten,
	ColorDodge,
	ColorBurn,
	HardLight,
	SoftLight,
	Difference,
	Exclusion,
	Multiply,
	Hue,
	Saturation,
	Color,
	Luminosity,
}

public enum RenderClipOperation
{
	Difference,
	Intersect,
}

public enum RenderShaderTileMode
{
	Clamp,
	Repeat,
	Mirror,
	Decal,
}

public enum RenderFilterMode
{
	Nearest,
	Linear,
}

public enum RenderMipmapMode
{
	None,
	Nearest,
	Linear,
}

public enum RenderTextAlign
{
	Left,
	Center,
	Right,
}

/// <summary>How an image is sampled when drawn scaled.</summary>
public readonly record struct RenderSamplingOptions(RenderFilterMode Filter, RenderMipmapMode Mipmap = RenderMipmapMode.None)
{
	public static readonly RenderSamplingOptions Default = new(RenderFilterMode.Nearest);
}

/// <summary>A paint's color source other than its solid color: a gradient.</summary>
public abstract class RenderShader
{
	private protected RenderShader(RenderColor[] colors, float[]? positions, RenderShaderTileMode tileMode, RenderMatrix? localMatrix)
	{
		Colors = colors;
		Positions = positions;
		TileMode = tileMode;
		LocalMatrix = localMatrix;
	}

	public RenderColor[] Colors { get; }

	/// <summary>Stop offsets from 0 to 1, one per color; null spaces the colors evenly.</summary>
	public float[]? Positions { get; }

	public RenderShaderTileMode TileMode { get; }

	/// <summary>Maps the gradient's own coordinates into the canvas's (null: none).</summary>
	public RenderMatrix? LocalMatrix { get; }

	public static RenderShader CreateLinearGradient(RenderPoint start, RenderPoint end, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode)
		=> new RenderLinearGradient(start, end, colors, positions, mode, null);

	public static RenderShader CreateLinearGradient(RenderPoint start, RenderPoint end, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, RenderMatrix localMatrix)
		=> new RenderLinearGradient(start, end, colors, positions, mode, localMatrix);

	public static RenderShader CreateRadialGradient(RenderPoint center, float radius, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode)
		=> new RenderRadialGradient(center, radius, colors, positions, mode, null);

	public static RenderShader CreateRadialGradient(RenderPoint center, float radius, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, RenderMatrix localMatrix)
		=> new RenderRadialGradient(center, radius, colors, positions, mode, localMatrix);

	public static RenderShader CreateTwoPointConicalGradient(RenderPoint start, float startRadius, RenderPoint end, float endRadius, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode)
		=> new RenderConicalGradient(start, startRadius, end, endRadius, colors, positions, mode, null);

	public static RenderShader CreateTwoPointConicalGradient(RenderPoint start, float startRadius, RenderPoint end, float endRadius, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, RenderMatrix localMatrix)
		=> new RenderConicalGradient(start, startRadius, end, endRadius, colors, positions, mode, localMatrix);

	public static RenderShader CreateSweepGradient(RenderPoint center, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, float startAngle, float endAngle)
		=> new RenderSweepGradient(center, startAngle, endAngle, colors, positions, mode, null);
}

public sealed class RenderLinearGradient : RenderShader
{
	internal RenderLinearGradient(RenderPoint start, RenderPoint end, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, RenderMatrix? localMatrix)
		: base(colors, positions, mode, localMatrix)
	{
		Start = start;
		End = end;
	}

	public RenderPoint Start { get; }
	public RenderPoint End { get; }
}

public sealed class RenderRadialGradient : RenderShader
{
	internal RenderRadialGradient(RenderPoint center, float radius, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, RenderMatrix? localMatrix)
		: base(colors, positions, mode, localMatrix)
	{
		Center = center;
		Radius = radius;
	}

	public RenderPoint Center { get; }
	public float Radius { get; }
}

public sealed class RenderConicalGradient : RenderShader
{
	internal RenderConicalGradient(RenderPoint start, float startRadius, RenderPoint end, float endRadius, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, RenderMatrix? localMatrix)
		: base(colors, positions, mode, localMatrix)
	{
		Start = start;
		StartRadius = startRadius;
		End = end;
		EndRadius = endRadius;
	}

	public RenderPoint Start { get; }
	public float StartRadius { get; }
	public RenderPoint End { get; }
	public float EndRadius { get; }
}

public sealed class RenderSweepGradient : RenderShader
{
	internal RenderSweepGradient(RenderPoint center, float startAngle, float endAngle, RenderColor[] colors, float[]? positions, RenderShaderTileMode mode, RenderMatrix? localMatrix)
		: base(colors, positions, mode, localMatrix)
	{
		Center = center;
		StartAngle = startAngle;
		EndAngle = endAngle;
	}

	public RenderPoint Center { get; }
	public float StartAngle { get; }
	public float EndAngle { get; }
}

/// <summary>Changes the colors a paint draws: a tint (blend with a color) or a 4×5 color matrix.</summary>
public abstract class RenderColorFilter
{
	private protected RenderColorFilter()
	{
	}

	public static RenderColorFilter CreateBlendMode(RenderColor color, RenderBlendMode mode) => new RenderBlendColorFilter(color, mode);

	/// <summary>A row-major 4×5 matrix (20 values) applied to unpremultiplied RGBA in 0..1 (the offsets column too).</summary>
	public static RenderColorFilter CreateColorMatrix(float[] matrix)
	{
		if (matrix.Length != 20)
			throw new ArgumentException("A color matrix has 20 values.", nameof(matrix));
		return new RenderMatrixColorFilter((float[])matrix.Clone());
	}
}

public sealed class RenderBlendColorFilter : RenderColorFilter
{
	internal RenderBlendColorFilter(RenderColor color, RenderBlendMode mode)
	{
		Color = color;
		Mode = mode;
	}

	public RenderColor Color { get; }
	public RenderBlendMode Mode { get; }
}

public sealed class RenderMatrixColorFilter : RenderColorFilter
{
	internal RenderMatrixColorFilter(float[] matrix) => Matrix = matrix;

	public float[] Matrix { get; }
}

/// <summary>An effect on what a layer or a draw produced: a drop shadow or a blur.</summary>
public abstract class RenderImageFilter
{
	private protected RenderImageFilter()
	{
	}

	/// <summary>The content with a blurred, offset, colored copy of its alpha under it.</summary>
	public static RenderImageFilter CreateDropShadow(float dx, float dy, float sigmaX, float sigmaY, RenderColor color)
		=> new RenderDropShadowFilter(dx, dy, sigmaX, sigmaY, color, shadowOnly: false);

	/// <summary>Only the shadow, not the content.</summary>
	public static RenderImageFilter CreateDropShadowOnly(float dx, float dy, float sigmaX, float sigmaY, RenderColor color)
		=> new RenderDropShadowFilter(dx, dy, sigmaX, sigmaY, color, shadowOnly: true);

	public static RenderImageFilter CreateBlur(float sigmaX, float sigmaY, RenderShaderTileMode tileMode = RenderShaderTileMode.Decal)
		=> new RenderBlurFilter(sigmaX, sigmaY, tileMode);
}

public sealed class RenderDropShadowFilter : RenderImageFilter
{
	internal RenderDropShadowFilter(float dx, float dy, float sigmaX, float sigmaY, RenderColor color, bool shadowOnly)
	{
		Dx = dx;
		Dy = dy;
		SigmaX = sigmaX;
		SigmaY = sigmaY;
		Color = color;
		ShadowOnly = shadowOnly;
	}

	public float Dx { get; }
	public float Dy { get; }
	public float SigmaX { get; }
	public float SigmaY { get; }
	public RenderColor Color { get; }
	public bool ShadowOnly { get; }
}

public sealed class RenderBlurFilter : RenderImageFilter
{
	internal RenderBlurFilter(float sigmaX, float sigmaY, RenderShaderTileMode tileMode)
	{
		SigmaX = sigmaX;
		SigmaY = sigmaY;
		TileMode = tileMode;
	}

	public float SigmaX { get; }
	public float SigmaY { get; }
	public RenderShaderTileMode TileMode { get; }
}

/// <summary>Changes the geometry a stroke follows. Only dashing exists; renderers dash with <see cref="RenderPath.Dash"/>.</summary>
public sealed class RenderPathEffect
{
	RenderPathEffect(float[] intervals, float phase)
	{
		Intervals = intervals;
		Phase = phase;
	}

	/// <summary>On/off lengths, an even number of them.</summary>
	public float[] Intervals { get; }

	public float Phase { get; }

	public static RenderPathEffect CreateDash(float[] intervals, float phase)
	{
		if (intervals.Length < 2 || intervals.Length % 2 != 0)
			throw new ArgumentException("Dash intervals come in on/off pairs.", nameof(intervals));
		return new RenderPathEffect((float[])intervals.Clone(), phase);
	}
}

/// <summary>
/// How a shape, image or glyph run is drawn: a plain description (no native resources), so nodes create paints freely
/// and renderers translate and cache them. Defaults match Skia's paint: black, filled, not antialiased.
/// </summary>
public sealed class RenderPaint
{
	public RenderColor Color { get; set; } = RenderColors.Black;
	public bool IsAntialias { get; set; }
	public bool IsDither { get; set; }
	public RenderPaintStyle Style { get; set; }
	public float StrokeWidth { get; set; }
	public float StrokeMiter { get; set; } = 4;
	public RenderStrokeCap StrokeCap { get; set; }
	public RenderStrokeJoin StrokeJoin { get; set; }
	public RenderBlendMode BlendMode { get; set; } = RenderBlendMode.SrcOver;
	public RenderShader? Shader { get; set; }
	public RenderColorFilter? ColorFilter { get; set; }
	public RenderImageFilter? ImageFilter { get; set; }
	public RenderPathEffect? PathEffect { get; set; }

	/// <summary>A Gaussian blur of what the paint draws (a mask filter), in local units; 0: none. A blurred round rect is analytic.</summary>
	public float BlurSigma { get; set; }

	public RenderPaint Clone() => (RenderPaint)MemberwiseClone();

	/// <summary>True when drawing with the paint changes nothing (no color, no shader, no filters, source-over).</summary>
	public bool IsInvisible => Color.Alpha == 0 && Shader is null && ImageFilter is null && ColorFilter is null && BlendMode == RenderBlendMode.SrcOver;
}
