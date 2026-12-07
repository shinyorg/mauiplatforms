using HarfBuzzSharp;
using Microsoft.Maui.Platform.Skia.Text;

namespace Platform.Maui.Skia.Tests.Text;

public class ShapingTests
{
	[Fact]
	public void LigatureFormsOneGlyph()
	{
		var typeface = TestFonts.OpenSansFace;
		var fi = TextShaper.Shape(typeface, "fi", 0, 2, false, Script.Latin);
		Assert.Single(fi.Glyphs);
		Assert.Equal(0, fi.Clusters[0]);

		// "office": the ffi ligature (or ff + i) means fewer glyphs than characters.
		var office = TextShaper.Shape(typeface, "office", 0, 6, false, Script.Latin);
		Assert.True(office.Glyphs.Length < 6, $"expected a ligature, got {office.Glyphs.Length} glyphs");
	}

	[Fact]
	public void LayoutDrawsLigatureGlyphsAndKeepsCaretStopsInside()
	{
		var layout = TestFonts.Layout("fi");
		var run = Assert.Single(layout.Lines[0].Runs);
		Assert.Single(run.Glyphs);
		// The ligature's width is shared by its two letters, so the caret can sit between them.
		var middle = layout.CaretX(1);
		Assert.True(middle > 0 && middle < layout.CaretX(2));
		Assert.Equal(run.Width, layout.Size.Width, 0.99);
	}

	[Fact]
	public void KerningMatchesDrawnPositions()
	{
		// Measurement and drawing come from the same shaping: the run's width is where its last glyph ends.
		var layout = TestFonts.Layout("AVATAR WAVE");
		var runs = layout.Lines[0].Runs;
		var total = runs.Sum(r => r.Width);
		Assert.Equal(layout.Lines[0].Width, total, 0.01);
		// Kerning: in a system font that kerns (the bundled Open Sans has no GPOS kerning), "AV" comes out narrower than
		// its glyphs' nominal advances.
		var kerning = new[] { "Times New Roman", "Helvetica", "Arial", "DejaVu Sans" }
			.Select(family => SkiaSharp.SKFontManager.Default.MatchFamily(family))
			.FirstOrDefault(t => t is not null && t.GetTableSize(Tag.Parse("GPOS")) + t.GetTableSize(Tag.Parse("kern")) > 0);
		if (kerning is null)
			return;
		using var nominal = new SkiaSharp.SKFont(kerning, 1) { LinearMetrics = true };
		var shaped = TextShaper.Shape(kerning, "AV", 0, 2, false, Script.Latin);
		Assert.True(shaped.Advances.Sum() < nominal.GetGlyphWidths("AV").Sum() - 0.001f, $"{kerning.FamilyName} should kern AV");
	}

	[Fact]
	public void ArabicLettersJoin()
	{
		var typeface = TestFonts.ForCharacter('ب');
		if (typeface is null)
			return; // No Arabic font on this host.
		const string word = "ببب"; // three beh: initial, medial, final forms
		var joined = TextShaper.Shape(typeface, word, 0, word.Length, true, Script.Arabic);
		var isolated = TextShaper.Shape(typeface, "ب", 0, 1, true, Script.Arabic);
		Assert.Equal(3, joined.Glyphs.Length);
		// Joined forms are different glyphs from the isolated letter, and the initial and final forms differ.
		Assert.DoesNotContain(isolated.Glyphs[0], joined.Glyphs);
		Assert.NotEqual(joined.Glyphs[0], joined.Glyphs[2]);
		// Right to left: the first glyph drawn (leftmost) is the last character.
		Assert.Equal(2, joined.Clusters[0]);
	}

	[Fact]
	public void ArabicLayoutIsOneRightToLeftRun()
	{
		if (TestFonts.ForCharacter('ب') is null)
			return;
		var layout = TestFonts.Layout("مرحبا");
		var run = Assert.Single(layout.Lines[0].Runs);
		Assert.True(run.IsRightToLeft);
		Assert.True(layout.Lines[0].IsRightToLeft);
		// The caret at the start of the word is at its right edge.
		Assert.Equal(run.Width, layout.CaretX(0), 0.01);
		Assert.Equal(0, layout.CaretX(5), 0.01);
	}

	[Fact]
	public void DevanagariClusterIsNotBrokenByWrapping()
	{
		if (TestFonts.ForCharacter('क') is null)
			return;
		// क्षि: ka + virama + ssa + vowel sign i, one grapheme cluster shaped as a conjunct.
		const string text = "क्षि";
		var layout = TestFonts.Layout(text, maxWidth: 1);
		Assert.Single(layout.Lines);
	}

	[Fact]
	public void ShapingIsCached()
	{
		var first = TextShaper.Shape(TestFonts.OpenSansFace, "cached words", 0, 6, false, Script.Latin);
		var second = TextShaper.Shape(TestFonts.OpenSansFace, "cached", 0, 6, false, Script.Latin);
		Assert.Same(first, second);
	}
}
