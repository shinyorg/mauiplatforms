using Microsoft.Maui;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Platform.Maui.Impeller.Tests.Text;

public class LineBreakTests
{
	static TextLayout Layout(string text, float maxWidth, TextBreakStrategy strategy)
		=> new(text, TestFonts.Style(14), new TextLayoutOptions
		{
			MaxWidth = maxWidth,
			LineBreakMode = LineBreakMode.WordWrap,
			BreakStrategy = strategy,
		});

	static string[] Lines(TextLayout layout)
		=> layout.Lines.Select(l => layout.Text[l.Start..l.ContentEnd]).ToArray();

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
