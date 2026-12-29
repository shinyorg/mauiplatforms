using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Platform.Maui.Impeller.Tests.Text;

public class EditingTests
{
	// 👨‍👩‍👧: man, ZWJ, woman, ZWJ, girl; 8 UTF-16 units, one grapheme.
	const string Family = "\U0001F468‍\U0001F469‍\U0001F467";

	sealed class TestTextBox : ImpellerTextBoxView
	{
		public void Key(string key, ImpellerKeyModifiers modifiers = ImpellerKeyModifiers.None) => OnKeyDown(new ImpellerKeyEventArgs(key, modifiers));
	}

	[Fact]
	public void GraphemeBoundariesKeepAZwjSequenceWhole()
	{
		var text = $"a{Family}b";
		Assert.Equal(1, TextBoundaries.PreviousGrapheme(text, 1 + Family.Length));
		Assert.Equal(1 + Family.Length, TextBoundaries.NextGrapheme(text, 1));
		var starts = TextBoundaries.GraphemeStarts(text);
		Assert.Equal(3, starts.Count(s => s));
	}

	[Fact]
	public void BackspaceDeletesTheWholeEmojiSequence()
	{
		var box = new TestTextBox { Text = $"a{Family}b" };
		box.CursorPosition = 1 + Family.Length;
		box.Key("Backspace");
		Assert.Equal("ab", box.Text);
		Assert.Equal(1, box.CursorPosition);
	}

	[Fact]
	public void DeleteAndArrowsStepOverClusters()
	{
		var box = new TestTextBox { Text = $"a{Family}b" };
		box.CursorPosition = 1;
		box.Key("ArrowRight");
		Assert.Equal(1 + Family.Length, box.CursorPosition);
		box.Key("ArrowLeft");
		Assert.Equal(1, box.CursorPosition);
		box.Key("Delete");
		Assert.Equal("ab", box.Text);
	}

	[Fact]
	public void BackspaceDeletesALetterWithItsCombiningMark()
	{
		var box = new TestTextBox { Text = "café!" };
		box.CursorPosition = 5;
		box.Key("Backspace");
		Assert.Equal("caf!", box.Text);
	}

	[Fact]
	public void ArrowKeysMoveVisuallyThroughRightToLeftText()
	{
		var box = new TestTextBox { Text = "abc אבג def" };
		box.CursorPosition = 4;
		box.Key("ArrowRight");
		Assert.Equal(6, box.CursorPosition);
		box.Key("ArrowRight");
		Assert.Equal(5, box.CursorPosition);
		box.Key("ArrowRight");
		Assert.Equal(7, box.CursorPosition);
	}

	[Fact]
	public void EmojiSequenceIsOneCaretStopInLayout()
	{
		var layout = TestFonts.Layout($"a{Family}b");
		Assert.True(layout.IsGraphemeBoundary(1));
		Assert.False(layout.IsGraphemeBoundary(3));
		Assert.Equal(1 + Family.Length, layout.MoveVisually(1, 1));
	}
}
