using CoreGraphics;
using CoreText;
using Foundation;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Apple;

/// <summary>
/// Draws graphemes no drawable typeface covers with CoreText, as images (<see cref="ImpellerFonts.GlyphRasterizer"/>):
/// color emoji, whose Apple Color Emoji bitmaps Impeller's typefaces can't load. CoreText picks the font and its
/// fallbacks, so emoji sequences (flags, skin tones, ZWJ families) come out as native apps show them.
/// </summary>
public static unsafe class AppleGlyphRasterizer
{
	/// <summary>Pixels per unit of the images (sharp on Retina screens, and when scaled up a little).</summary>
	const float Scale = 3;

	public static ImpellerRasterGlyph? Rasterize(string text, TextStyle style)
	{
		if (string.IsNullOrEmpty(text))
			return null;
		var size = Math.Max(1, style.FontSize) * Scale;
		using var font = new CTFont(CTFontUIFontType.System, size, null!);
		var color = style.Color;
		using var cgColor = new CGColor(color.Red / 255f, color.Green / 255f, color.Blue / 255f, color.Alpha / 255f);
		var attributes = new CTStringAttributes { Font = font, ForegroundColor = cgColor };
		using var attributed = new NSAttributedString(text, attributes);
		using var line = new CTLine(attributed);
		var advance = line.GetTypographicBounds(out var ascent, out var descent, out _);
		// The line's bounds are its base font's; the fonts CoreText fell back to (Apple Color Emoji) are taller, and a
		// line holding them is as tall as they are.
		foreach (var run in line.GetGlyphRuns())
		{
			using var runFont = run.GetAttributes()?.Font;
			if (runFont is not null)
			{
				ascent = (nfloat)Math.Max((double)ascent, runFont.AscentMetric);
				descent = (nfloat)Math.Max((double)descent, runFont.DescentMetric);
			}
		}
		var width = (int)Math.Ceiling(advance);
		var height = (int)Math.Ceiling(ascent + descent);
		if (width <= 0 || height <= 0)
			return null;

		var bitmap = new RenderBitmap(width, height);
		fixed (byte* pixels = bitmap.Pixels)
		{
			using var colorSpace = CGColorSpace.CreateSrgb();
			using var context = new CGBitmapContext((nint)pixels, width, height, 8, width * 4, colorSpace, CGBitmapFlags.PremultipliedLast | CGBitmapFlags.ByteOrder32Big);
			context.TextPosition = new CGPoint(0, descent);
			line.Draw(context);
		}
		return new ImpellerRasterGlyph(RenderImage.FromBitmap(bitmap), (float)(advance / Scale), (float)(ascent / Scale), Scale);
	}
}
