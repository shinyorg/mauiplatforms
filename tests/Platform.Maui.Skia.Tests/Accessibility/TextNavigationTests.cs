using Microsoft.Maui.Platform.Skia;

namespace Platform.Maui.Skia.Tests.Accessibility;

public class TextNavigationTests
{
	const string Text = "Hello brave new world. It's 9:30! Family 👨‍👩‍👧 here.\nSecond paragraph.";

	static string Unit(string text, int offset, SkiaTextGranularity unit)
	{
		var (start, end) = SkiaTextNavigation.Boundary(text, offset, unit);
		return text[start..end];
	}

	[Fact]
	public void CharactersAreGraphemeClusters()
	{
		var family = Text.IndexOf("👨", StringComparison.Ordinal);
		Assert.Equal("👨‍👩‍👧", Unit(Text, family + 1, SkiaTextGranularity.Character));
		Assert.Equal("H", Unit(Text, 0, SkiaTextGranularity.Character));
	}

	[Fact]
	public void WordsTakeTheSpacesAfterThem()
	{
		Assert.Equal("Hello ", Unit(Text, 2, SkiaTextGranularity.Word));
		Assert.Equal("world", Unit(Text, Text.IndexOf("world", StringComparison.Ordinal), SkiaTextGranularity.Word));
		Assert.Equal("It's ", Unit(Text, Text.IndexOf("It's", StringComparison.Ordinal) + 3, SkiaTextGranularity.Word));
		Assert.Equal("👨‍👩‍👧 ", Unit(Text, Text.IndexOf("👨", StringComparison.Ordinal), SkiaTextGranularity.Word));
	}

	[Fact]
	public void SentencesAndParagraphs()
	{
		Assert.Equal("Hello brave new world. ", Unit(Text, 3, SkiaTextGranularity.Sentence));
		Assert.Equal("It's 9:30! ", Unit(Text, Text.IndexOf("9:30", StringComparison.Ordinal), SkiaTextGranularity.Sentence));
		Assert.Equal("Second paragraph.", Unit(Text, Text.Length - 2, SkiaTextGranularity.Paragraph));
		Assert.Equal("Second paragraph.", Unit(Text, Text.Length, SkiaTextGranularity.Sentence));
		Assert.Equal(Text, Unit(Text, 5, SkiaTextGranularity.Document));
	}

	[Fact]
	public void EmptyTextHasEmptyUnits()
		=> Assert.Equal((0, 0), SkiaTextNavigation.Boundary("", 0, SkiaTextGranularity.Word));
}
