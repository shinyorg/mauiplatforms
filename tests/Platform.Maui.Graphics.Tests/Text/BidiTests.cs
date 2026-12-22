using System.Globalization;
using Microsoft.Maui.Platform.MauiGraphics.Text;

namespace Platform.Maui.Graphics.Tests.Text;

public class BidiTests
{
	const string Hebrew = "אבג"; // אבג

	static string Visual(string text, int paragraphLevel)
	{
		var levels = Bidi.GetLevels(text, paragraphLevel, out _);
		return string.Concat(Bidi.VisualOrder(levels).Select(i => text[i]));
	}

	[Fact]
	public void MixedEnglishHebrewLineReordersVisually()
	{
		var text = $"abc {Hebrew} def";
		Assert.Equal("abc גבא def", Visual(text, -1));
		var levels = Bidi.GetLevels(text, -1, out var paragraph);
		Assert.Equal(0, paragraph);
		Assert.Equal([0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0], levels);
	}

	[Fact]
	public void FirstStrongPicksRightToLeftParagraph()
	{
		var text = $"{Hebrew} abc!";
		var levels = Bidi.GetLevels(text, -1, out var paragraph);
		Assert.Equal(1, paragraph);
		// The English word is embedded at level 2; the trailing "!" stays with the right-to-left paragraph.
		Assert.Equal(2, levels[4]);
		Assert.Equal(1, levels[^1]);
		Assert.Equal("!abc גבא", Visual(text, -1));
	}

	[Fact]
	public void NumbersInRightToLeftTextStayLeftToRight()
	{
		var text = $"{Hebrew} 123";
		Assert.Equal("123 גבא", Visual(text, -1));
	}

	[Fact]
	public void BracketPairsTakeTheEmbeddingDirection()
	{
		// N0: the brackets around English inside a Hebrew paragraph resolve as a pair.
		var text = $"{Hebrew} (abc) {Hebrew}";
		var levels = Bidi.GetLevels(text, -1, out _);
		Assert.Equal(1, levels[4]); // (
		Assert.Equal(1, levels[8]); // )
		Assert.Equal(2, levels[5]);
	}

	[Fact]
	public void LayoutRunsAreInVisualOrder()
	{
		var layout = TestFonts.Layout($"abc {Hebrew} def");
		var runs = layout.Lines[0].Runs;
		Assert.Equal(3, runs.Count);
		Assert.Equal("abc ", runs[0].Text);
		Assert.Equal(Hebrew, runs[1].Text);
		Assert.True(runs[1].IsRightToLeft);
		Assert.Equal(" def", runs[2].Text);
		Assert.True(runs[0].X < runs[1].X && runs[1].X < runs[2].X);
	}

	[Fact]
	public void FlowDirectionRightToLeftMakesTheParagraphRightToLeft()
	{
		var layout = TestFonts.Layout("abc def!", rtl: true);
		Assert.True(layout.Lines[0].IsRightToLeft);
		var runs = layout.Lines[0].Runs;
		// The "!" (neutral at the end) goes to the visual left in a right-to-left paragraph.
		Assert.Equal("!", runs[0].Text);
	}

	[Fact]
	public void CaretPositionsAcrossADirectionBoundary()
	{
		var layout = TestFonts.Layout($"abc {Hebrew} def");
		var runs = layout.Lines[0].Runs;
		var hebrew = runs[1];

		// After "abc " (an LTR character, the paragraph's direction): just after the space, the Hebrew run's left edge.
		Assert.Equal(hebrew.X, layout.CaretX(4), 0.01);
		// After the last Hebrew letter (RTL): before the following space, the Hebrew run's right edge.
		Assert.Equal(hebrew.X + hebrew.Width, layout.CaretX(7), 0.01);
		// Inside the Hebrew run, the caret moves leftwards as the index grows.
		Assert.True(layout.CaretX(5) > layout.CaretX(6));
		Assert.True(layout.CaretX(5) < hebrew.X + hebrew.Width);

		// Arrow keys move visually: rightwards from after "abc " the caret walks across the Hebrew run.
		var visited = new List<int>();
		var index = 4;
		for (var i = 0; i < 4; i++)
		{
			index = layout.MoveVisually(index, 1);
			visited.Add(index);
		}
		Assert.Equal([6, 5, 7, 8], visited);
		Assert.Equal(4, layout.MoveVisually(6, -1));

		// Clicking hits the nearest caret position as drawn.
		var y = layout.Lines[0].Height / 2;
		Assert.Equal(7, layout.IndexAt(new Microsoft.Maui.Graphics.Point(hebrew.X + hebrew.Width - 0.5, y), float.PositiveInfinity));
		Assert.Equal(4, layout.IndexAt(new Microsoft.Maui.Graphics.Point(hebrew.X + 0.5, y), float.PositiveInfinity));
	}

	[Fact]
	public void SelectionAcrossADirectionBoundaryIsDiscontiguous()
	{
		var layout = TestFonts.Layout($"abc {Hebrew} def");
		// "c " plus the first Hebrew letter: on screen, "c " then a gap, then the Hebrew run's rightmost letter.
		var rects = layout.SelectionRects(2, 5, float.PositiveInfinity).ToList();
		Assert.Equal(2, rects.Count);
	}

	[Fact]
	public void ConformsToBidiCharacterTest()
	{
		// The Unicode conformance file (BidiCharacterTest.txt, ~7 MB) isn't checked in: point BIDI_CHARACTER_TEST at it.
		var path = Environment.GetEnvironmentVariable("BIDI_CHARACTER_TEST");
		if (string.IsNullOrEmpty(path) || !File.Exists(path))
			return;
		var failures = new List<string>();
		var total = 0;
		foreach (var line in File.ReadLines(path).Where(l => l.Length > 0 && l[0] != '#'))
		{
			var fields = line.Split(';');
			var text = string.Concat(fields[0].Split(' ').Select(h => char.ConvertFromUtf32(int.Parse(h, NumberStyles.HexNumber))));
			var direction = int.Parse(fields[1]);
			var expectedParagraph = int.Parse(fields[2]);
			var expectedLevels = fields[3].Split(' ');
			var levels = Bidi.GetLevels(text, direction == 2 ? -1 : direction, out var paragraph);
			// Levels are per code point in the file, per UTF-16 unit here.
			var perCodePoint = new List<string>();
			for (var i = 0; i < text.Length; i++)
			{
				perCodePoint.Add(levels[i].ToString(CultureInfo.InvariantCulture));
				if (char.IsHighSurrogate(text[i]))
					i++;
			}
			var ok = paragraph == expectedParagraph && expectedLevels.Length == perCodePoint.Count
				&& expectedLevels.Zip(perCodePoint).All(p => p.First == "x" || p.First == p.Second);
			total++;
			if (!ok && failures.Count < 20)
				failures.Add($"{line} => {paragraph}; {string.Join(' ', perCodePoint)}");
			else if (!ok)
				failures.Add("");
		}
		Assert.True(total > 90000, $"only {total} cases read");
		Assert.True(failures.Count == 0, $"{failures.Count} of {total} failed:\n{string.Join('\n', failures.Take(20))}");
	}
}
