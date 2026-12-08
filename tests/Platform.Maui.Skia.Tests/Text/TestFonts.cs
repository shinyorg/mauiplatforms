using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Text;

static class TestFonts
{
	public const string OpenSans = "TestOpenSans";

	static readonly Lazy<SKTypeface> OpenSansTypeface = new(() =>
	{
		var typeface = SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Fonts", "OpenSans-Regular.ttf"))
			?? throw new InvalidOperationException("OpenSans-Regular.ttf is missing from the test output.");
		SkiaFonts.AddFont(typeface, OpenSans);
		return typeface;
	});

	public static SKTypeface OpenSansFace => OpenSansTypeface.Value;

	public static TextStyle Style(float size = 20) => new() { FontFamily = OpenSans, FontSize = size, Color = SKColors.Black };

	/// <summary>A system typeface that covers <paramref name="codepoint"/> (Skia's font manager), or null on a host without one.</summary>
	public static SKTypeface? ForCharacter(int codepoint)
		=> SKFontManager.Default.MatchCharacter(null, SKFontStyle.Normal, null, codepoint);

	public static TextLayout Layout(string text, bool rtl = false, float maxWidth = float.PositiveInfinity)
	{
		_ = OpenSansFace;
		return new TextLayout(text, Style(), new TextLayoutOptions
		{
			IsRightToLeft = rtl,
			MaxWidth = maxWidth,
			LineBreakMode = float.IsFinite(maxWidth) ? Microsoft.Maui.LineBreakMode.WordWrap : Microsoft.Maui.LineBreakMode.NoWrap,
		});
	}
}
