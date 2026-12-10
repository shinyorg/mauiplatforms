using Microsoft.Maui.Platform.Impeller;

namespace Platform.Maui.Impeller.Tests.Accessibility;

public class TextNavigationTests
{
	const string Text = "Hello brave new world. It's 9:30! Family 👨‍👩‍👧 here.\nSecond paragraph.";

	static string Unit(string text, int offset, ImpellerTextGranularity unit)
	{
		var (start, end) = ImpellerTextNavigation.Boundary(text, offset, unit);
		return text[start..end];
	}

	[Fact]
	public void CharactersAreGraphemeClusters()
	{
		var family = Text.IndexOf("👨", StringComparison.Ordinal);
		Assert.Equal("👨‍👩‍👧", Unit(Text, family + 1, ImpellerTextGranularity.Character));
		Assert.Equal("H", Unit(Text, 0, ImpellerTextGranularity.Character));
	}

	[Fact]
	public void WordsTakeTheSpacesAfterThem()
	{
		Assert.Equal("Hello ", Unit(Text, 2, ImpellerTextGranularity.Word));
		Assert.Equal("world", Unit(Text, Text.IndexOf("world", StringComparison.Ordinal), ImpellerTextGranularity.Word));
		Assert.Equal("It's ", Unit(Text, Text.IndexOf("It's", StringComparison.Ordinal) + 3, ImpellerTextGranularity.Word));
		Assert.Equal("👨‍👩‍👧 ", Unit(Text, Text.IndexOf("👨", StringComparison.Ordinal), ImpellerTextGranularity.Word));
	}

	[Fact]
	public void SentencesAndParagraphs()
	{
		Assert.Equal("Hello brave new world. ", Unit(Text, 3, ImpellerTextGranularity.Sentence));
		Assert.Equal("It's 9:30! ", Unit(Text, Text.IndexOf("9:30", StringComparison.Ordinal), ImpellerTextGranularity.Sentence));
		Assert.Equal("Second paragraph.", Unit(Text, Text.Length - 2, ImpellerTextGranularity.Paragraph));
		Assert.Equal("Second paragraph.", Unit(Text, Text.Length, ImpellerTextGranularity.Sentence));
		Assert.Equal(Text, Unit(Text, 5, ImpellerTextGranularity.Document));
	}

	[Fact]
	public void EmptyTextHasEmptyUnits()
		=> Assert.Equal((0, 0), ImpellerTextNavigation.Boundary("", 0, ImpellerTextGranularity.Word));
}
