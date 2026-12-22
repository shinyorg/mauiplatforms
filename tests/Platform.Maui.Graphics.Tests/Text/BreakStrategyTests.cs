using Microsoft.Maui;
using Microsoft.Maui.Platform.MauiGraphics.Text;

namespace Platform.Maui.Graphics.Tests.Text;

public class BreakStrategyTests
{
	const string Card = "What do I need to do before I leave for Seattle, and what do I need to do when I get there?";

	static TextLayout Layout(string text, float maxWidth, TextBreakStrategy strategy)
	{
		_ = TestFonts.OpenSansFace;
		return new TextLayout(text, TestFonts.Style(14), new TextLayoutOptions
		{
			MaxWidth = maxWidth,
			LineBreakMode = LineBreakMode.WordWrap,
			BreakStrategy = strategy,
		});
	}

	static string[] Lines(TextLayout layout)
		=> layout.Lines.Select(l => layout.Text[l.Start..l.ContentEnd]).ToArray();

	// minikin's cost: the space left on every line but the last, squared, plus font size × width for each line.
	static double Cost(TextLayout layout, float maxWidth)
		=> layout.Lines.Take(layout.Lines.Count - 1).Sum(l => Math.Pow(maxWidth - l.Width, 2)) + layout.Lines.Count * 14.0 * maxWidth;

	[Fact]
	public void SimpleIsTheDefault()
		=> Assert.Equal(TextBreakStrategy.Simple, new TextLayoutOptions().BreakStrategy);

	[Theory]
	[InlineData(120f)]
	[InlineData(150f)]
	[InlineData(170f)]
	[InlineData(200f)]
	public void HighQualityFitsEveryLineAndCostsNoMoreThanFillingEachLine(float width)
	{
		var simple = Layout(Card, width, TextBreakStrategy.Simple);
		var balanced = Layout(Card, width, TextBreakStrategy.HighQuality);

		Assert.All(balanced.Lines, l => Assert.True(l.Width <= width + 0.01f));
		Assert.True(Cost(balanced, width) <= Cost(simple, width) + 0.01);
		Assert.Equal(Card, string.Join(" ", Lines(balanced)));
	}

	[Fact]
	public void HighQualityEvensOutARaggedParagraph()
	{
		// Filling lines leaves a short middle line; the balanced breaks leave less room on the lines before the last.
		var width = Enumerable.Range(100, 120).Select(w => (float)w)
			.First(w => Cost(Layout(Card, w, TextBreakStrategy.HighQuality), w) < Cost(Layout(Card, w, TextBreakStrategy.Simple), w) - 1);
		var simple = Lines(Layout(Card, width, TextBreakStrategy.Simple));
		var balanced = Lines(Layout(Card, width, TextBreakStrategy.HighQuality));

		Assert.NotEqual(simple, balanced);
	}

	[Fact]
	public void LineBreaksAndEmptyParagraphsStayAsTheSimpleBreakerLaysThemOut()
	{
		const string text = "one two\n\nthree\r\nfour\n";
		var simple = Layout(text, 500, TextBreakStrategy.Simple);
		var balanced = Layout(text, 500, TextBreakStrategy.HighQuality);

		Assert.Equal(simple.Lines.Select(l => (l.Start, l.End, l.ContentEnd)), balanced.Lines.Select(l => (l.Start, l.End, l.ContentEnd)));
	}

	[Fact]
	public void AWordWiderThanTheLineFallsBackToBreakingItLikeTheSimpleBreaker()
	{
		const string text = "a Pneumonoultramicroscopicsilicovolcanoconiosis b";
		var simple = Layout(text, 60, TextBreakStrategy.Simple);
		var balanced = Layout(text, 60, TextBreakStrategy.HighQuality);

		Assert.Equal(Lines(simple), Lines(balanced));
	}

	// UAX #14 LB15d (Android's minikin and ICU): no break before '.' even after a space, so ".NET" stays with the word
	// before it. Telepathic's card "about .NET MAUI and AI." broke as "… people about | .NET MAUI …" where Android
	// gives "… people | about .NET MAUI and | AI.".
	[Theory]
	[InlineData(TextBreakStrategy.Simple)]
	[InlineData(TextBreakStrategy.HighQuality)]
	public void NoBreakBeforeAnInfixSeparatorAfterASpace(TextBreakStrategy strategy)
	{
		const string text = "people about .NET MAUI";
		var full = Layout(text, 1000, strategy).Lines[0].Width;
		var upToNet = Layout("people about .NET", 1000, strategy).Lines[0].Width;
		var lines = Lines(Layout(text, (upToNet + full) / 2 - 1, strategy));

		Assert.DoesNotContain(lines, l => l.StartsWith('.'));
		Assert.Contains(lines, l => l.Contains("about .NET"));
	}

	[Theory]
	[InlineData("!")]
	[InlineData(")")]
	[InlineData(";")]
	public void NoBreakBeforeClosingPunctuationAfterASpace(string tail)
	{
		var fits = Layout("say hello", 1000, TextBreakStrategy.Simple).Lines[0].Width;
		var lines = Lines(Layout($"say hello {tail}", fits + 1, TextBreakStrategy.Simple));

		Assert.Equal(["say", $"hello {tail}"], lines);
	}

	[Fact]
	public void ASeparatorThatStartsANumberMayStartALine()
	{
		var word = Layout("costs", 1000, TextBreakStrategy.Simple).Lines[0].Width;
		var lines = Lines(Layout("costs .50", word + 1, TextBreakStrategy.Simple));

		Assert.Equal(["costs", ".50"], lines);
	}
}
