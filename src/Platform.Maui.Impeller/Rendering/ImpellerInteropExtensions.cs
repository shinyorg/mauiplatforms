using System.Runtime.CompilerServices;
using Microsoft.Maui.Platform.Impeller.Interop;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>Conversions between the backend's types and Impeller's interop structs.</summary>
static class ImpellerInteropExtensions
{
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ImpellerRect ToImpeller(this RenderRect r) => new() { x = r.Left, y = r.Top, width = r.Width, height = r.Height };

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ImpellerPoint ToImpeller(this RenderPoint p) => new() { x = p.X, y = p.Y };

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ImpellerColor ToImpeller(this RenderColor c) => new()
	{
		red = c.Red / 255f,
		green = c.Green / 255f,
		blue = c.Blue / 255f,
		alpha = c.Alpha / 255f,
		color_space = ImpellerColorSpace.SRGB,
	};

	public static ImpellerColor ToImpeller(this RenderColor c, float opacity)
	{
		var color = c.ToImpeller();
		color.alpha *= opacity;
		return color;
	}

	/// <summary>A 3×3 row-major transform as Impeller's column-major 4×4.</summary>
	public static unsafe ImpellerMatrix ToImpeller(this RenderMatrix m)
	{
		var result = new ImpellerMatrix();
		result.m[0] = m.ScaleX;
		result.m[1] = m.SkewY;
		result.m[3] = m.Persp0;
		result.m[4] = m.SkewX;
		result.m[5] = m.ScaleY;
		result.m[7] = m.Persp1;
		result.m[10] = 1;
		result.m[12] = m.TransX;
		result.m[13] = m.TransY;
		result.m[15] = m.Persp2;
		return result;
	}

	public static unsafe RenderMatrix ToRender(this ImpellerMatrix m)
		=> new(m.m[0], m.m[4], m.m[12], m.m[1], m.m[5], m.m[13], m.m[3], m.m[7], m.m[15]);

	public static ImpellerRoundingRadii ToImpellerRadii(this RenderRoundRect rrect)
	{
		var radii = rrect.Radii;
		return new ImpellerRoundingRadii
		{
			top_left = radii[0].ToImpeller(),
			top_right = radii[1].ToImpeller(),
			bottom_right = radii[2].ToImpeller(),
			bottom_left = radii[3].ToImpeller(),
		};
	}

	public static ImpellerRoundingRadii Radii(float rx, float ry)
	{
		var r = new ImpellerPoint { x = Math.Max(0, rx), y = Math.Max(0, ry) };
		return new ImpellerRoundingRadii { top_left = r, top_right = r, bottom_right = r, bottom_left = r };
	}

	public static ImpellerBlendMode ToImpeller(this RenderBlendMode mode) => (ImpellerBlendMode)(int)mode;

	public static ImpellerTileMode ToImpeller(this RenderShaderTileMode mode) => (ImpellerTileMode)(int)mode;

	public static ImpellerClipOperation ToImpeller(this RenderClipOperation op) => (ImpellerClipOperation)(int)op;

	public static ImpellerTextureSampling ToImpeller(this RenderSamplingOptions sampling)
		=> sampling.Filter == RenderFilterMode.Linear ? ImpellerTextureSampling.Linear : ImpellerTextureSampling.NearestNeighbor;

	public static ImpellerFillType ToImpeller(this RenderPathFillType fill)
		=> fill is RenderPathFillType.EvenOdd or RenderPathFillType.InverseEvenOdd ? ImpellerFillType.Odd : ImpellerFillType.NonZero;
}
