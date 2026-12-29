using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Platform.Maui.Impeller.Tests.Text;

/// <summary>
/// The test font (Open Sans, copied next to the tests). The core has no system fonts of its own (a host sets
/// <see cref="ImpellerFonts.Provider"/>), so the tests register it as an app font and as the fallback every view without
/// a family resolves to. HarfBuzz reads it; nothing native to Impeller (no GPU, no renderer typeface) is touched.
/// </summary>
static class TestFonts
{
	public const string OpenSans = "TestOpenSans";

	static readonly Lazy<Typeface> OpenSansTypeface = new(() =>
	{
		var path = Path.Combine(AppContext.BaseDirectory, "Fonts", "OpenSans-Regular.ttf");
		var typeface = Typeface.FromFile(path) ?? throw new InvalidOperationException("OpenSans-Regular.ttf is missing from the test output.");
		ImpellerFonts.AddFont(typeface, OpenSans);
		ImpellerFonts.AddFallback(typeface);
		return typeface;
	});

	/// <summary>Registers the font (once).</summary>
	public static Typeface OpenSansFace => OpenSansTypeface.Value;

	public static TextStyle Style(float size = 20)
	{
		_ = OpenSansFace;
		return new() { FontFamily = OpenSans, FontSize = size, Color = RenderColors.Black };
	}

	public static TextLayout Layout(string text, bool rtl = false, float maxWidth = float.PositiveInfinity)
		=> new(text, Style(), new TextLayoutOptions
		{
			IsRightToLeft = rtl,
			MaxWidth = maxWidth,
			LineBreakMode = float.IsFinite(maxWidth) ? Microsoft.Maui.LineBreakMode.WordWrap : Microsoft.Maui.LineBreakMode.NoWrap,
		});
}
