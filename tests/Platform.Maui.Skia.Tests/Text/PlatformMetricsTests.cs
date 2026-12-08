using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Text;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Text;

/// <summary>
/// Text metrics that follow the platform's text stack: optical sizes, a font's own tracking ('trak', CoreText), where
/// a LineHeight's extra space goes (UIKit puts it above the text), Dynamic Type's per-size scaling, and TextTransform.
/// </summary>
[Collection("Skia app")]
public class PlatformMetricsTests : IDisposable
{
	const uint Opsz = 0x6F70737A;

	public void Dispose()
	{
		SkiaFonts.ApplyTrackingTables = false;
		SkiaFonts.ExtraLineHeightAbove = false;
		SkiaAccessibilitySettings.FontSizeScaler = null;
		SkiaAccessibilitySettings.Update(textScale: 1, boldText: false);
	}

	/// <summary>A 'trak' table with a normal track of +20 units at 10pt, 0 at 12pt and -40 at 20pt, and a tighter track.</summary>
	static byte[] Trak()
	{
		var data = new List<byte>();
		void U16(int v) => data.AddRange([(byte)(v >> 8), (byte)v]);
		void I32(int v) => data.AddRange([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
		// Header: version 1.0, format 0, horizOffset 12, vertOffset 0, reserved.
		I32(0x00010000); U16(0); U16(12); U16(0); U16(0);
		// TrackData at 12: 2 tracks, 3 sizes, size table at 12 + 8 + 2 * 8 = 36.
		U16(2); U16(3); I32(36);
		// Track -1 (tight) values at 48, track 0 (normal) values at 54.
		I32(-0x10000); U16(0); U16(48);
		I32(0); U16(0); U16(54);
		// Sizes 10, 12, 20 (Fixed).
		I32(10 << 16); I32(12 << 16); I32(20 << 16);
		U16(unchecked((ushort)-100)); U16(unchecked((ushort)-100)); U16(unchecked((ushort)-100));
		U16(20); U16(0); U16(unchecked((ushort)-40));
		return data.ToArray();
	}

	[Fact]
	public void TrackingTableReadsTheNormalTrackAndInterpolatesBetweenSizes()
	{
		var table = TrackingTable.Parse(Trak());
		Assert.NotNull(table);
		Assert.Equal(20, table.At(6), 3);
		Assert.Equal(20, table.At(10), 3);
		Assert.Equal(10, table.At(11), 3);
		Assert.Equal(0, table.At(12), 3);
		Assert.Equal(-20, table.At(16), 3);
		Assert.Equal(-40, table.At(100), 3);
	}

	[Fact]
	public void TruncatedTrackingTableTracksNothing()
	{
		Assert.Null(TrackingTable.Parse(Trak()[..20]));
		Assert.Null(TrackingTable.Parse([]));
	}

	[Fact]
	public void FontsWithoutTrackingTablesAreNotTracked()
	{
		SkiaFonts.ApplyTrackingTables = true;
		Assert.Equal(0, SkiaFonts.Tracking(TestFonts.OpenSansFace, 14));
	}

	[Fact]
	public void TrackingIsAddedToEveryGlyphAdvance()
	{
		_ = TestFonts.OpenSansFace;
		var plain = TextShaper.Shape(TestFonts.OpenSansFace, "Tracked", 0, 7, false, HarfBuzzSharp.Script.Latin);
		var tracked = TextShaper.Shape(TestFonts.OpenSansFace, "Tracked", 0, 7, false, HarfBuzzSharp.Script.Latin, 0.05f);
		Assert.Equal(plain.Advances.Length, tracked.Advances.Length);
		Assert.All(plain.Advances.Zip(tracked.Advances), pair => Assert.Equal(pair.First + 0.05f, pair.Second, 4));
	}

	[Fact]
	public void LineHeightSpaceIsSplitByDefaultAndAboveTheTextOnApplePlatforms()
	{
		var style = TestFonts.Style(20);
		var natural = new TextLayout("Hx", style, new TextLayoutOptions()).Lines[0];
		var options = new TextLayoutOptions { LineHeight = 2 };
		var split = new TextLayout("Hx", style, options).Lines[0];
		SkiaFonts.ExtraLineHeightAbove = true;
		var above = new TextLayout("Hx", style, options).Lines[0];

		Assert.Equal(natural.Height * 2, split.Height, 3);
		Assert.Equal(split.Height, above.Height, 3);
		Assert.Equal(natural.Baseline + natural.Height / 2, split.Baseline, 3);
		// UIKit's lineHeightMultiple: the text sits at the bottom of the taller line.
		Assert.Equal(natural.Baseline + natural.Height, above.Baseline, 3);
	}

	[Fact]
	public void OpticalSizeFollowsTheFontSize()
	{
		var typeface = VariableSystemFont();
		if (typeface is null)
			return; // No variable font with an optical size axis on this host.
		var axis = typeface.VariationDesignParameters.First(a => a.Tag == Opsz);
		var body = SkiaFonts.ForSize(typeface, 20);
		var large = SkiaFonts.ForSize(typeface, 60);
		Assert.Equal(Math.Clamp(20, axis.Min, axis.Max), body.VariationDesignPosition.First(c => c.Axis == Opsz).Value, 2);
		Assert.Equal(Math.Clamp(60, axis.Min, axis.Max), large.VariationDesignPosition.First(c => c.Axis == Opsz).Value, 2);
		Assert.Same(body, SkiaFonts.ForSize(typeface, 20));

		// Shaping follows the instance: the text cut is wider than the display cut at the same size.
		var bodyWidth = TextShaper.Shape(body, "All the things", 0, 14, false, HarfBuzzSharp.Script.Latin).Advances.Sum();
		var largeWidth = TextShaper.Shape(large, "All the things", 0, 14, false, HarfBuzzSharp.Script.Latin).Advances.Sum();
		Assert.True(bodyWidth > largeWidth, $"text cut {bodyWidth} should be wider than display cut {largeWidth}");
	}

	[Fact]
	public void FontsWithoutOpticalSizeStayAsTheyAre() =>
		Assert.Same(TestFonts.OpenSansFace, SkiaFonts.ForSize(TestFonts.OpenSansFace, 33));

	[Fact]
	public void FontSizeScalerSizesTextUnderTheSystemTextSize()
	{
		var style = TestFonts.Style(14);
		var asked = new List<double>();
		SkiaAccessibilitySettings.FontSizeScaler = size =>
		{
			asked.Add(size);
			return size == 14 ? 17 : size;
		};
		Assert.Equal(14, style.ForAccessibility().FontSize);
		Assert.Empty(asked);

		SkiaAccessibilitySettings.TextScale = 1.235;
		Assert.Equal(17, style.ForAccessibility().FontSize);
		Assert.Equal(17 / 14f * 2, (style with { CharacterSpacing = 2 }).ForAccessibility().CharacterSpacing, 3);
		var layout = new TextLayout("Body", style, new TextLayoutOptions());
		Assert.Equal(17, layout.Lines[0].Runs[0].Font.Size);
	}

	[Fact]
	public void NoFontSizeScalerScalesEverySizeByTheTextScale()
	{
		SkiaAccessibilitySettings.TextScale = 1.5;
		Assert.Equal(21, TestFonts.Style(14).ForAccessibility().FontSize, 3);
	}

	[Fact]
	public void LabelAndButtonApplyTextTransform()
	{
		var label = new Label { Text = "Ai Infused", TextTransform = TextTransform.Uppercase };
		var spans = new Label
		{
			TextTransform = TextTransform.Lowercase,
			FormattedText = new FormattedString { Spans = { new Span { Text = "MiXeD " }, new Span { Text = "own", TextTransform = TextTransform.Uppercase } } },
		};
		var button = new Button { Text = "Save", TextTransform = TextTransform.Uppercase };
		TestSkiaApplication.Instance.Open(() => new ContentPage { Content = new VerticalStackLayout { label, spans, button } });

		Assert.Equal("AI INFUSED", ((SkiaLabelView)label.Handler!.PlatformView!).Text);
		Assert.Equal("mixed OWN", ((SkiaLabelView)spans.Handler!.PlatformView!).Text);
		Assert.Equal("SAVE", ((SkiaButtonView)button.Handler!.PlatformView!).Text);

		label.TextTransform = TextTransform.Lowercase;
		Assert.Equal("ai infused", ((SkiaLabelView)label.Handler!.PlatformView!).Text);
	}

	/// <summary>The system UI font where it is a variable font with an optical size axis (San Francisco on Apple hosts).</summary>
	static SKTypeface? VariableSystemFont() =>
		new[] { ".AppleSystemUIFont", "Segoe UI Variable Text" }
			.Select(family => SKFontManager.Default.MatchFamily(family))
			.Where(typeface => typeface is not null)
			.FirstOrDefault(typeface => typeface!.VariationDesignParameters.Any(a => a.Tag == Opsz));
}
