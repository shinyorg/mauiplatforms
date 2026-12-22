using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Platform.Maui.Impeller.Tests.Text;

/// <summary>
/// The editing document an input method like iOS's UITextInput reads and rewrites (<see cref="IImpellerTextEditingClient"/>):
/// marked text in place of the selection, selections inside it, corrections, and committing.
/// </summary>
public class TextEditingClientTests
{
	static (ImpellerTextBoxView Box, IImpellerTextEditingClient Client) Field(string text, int caret)
	{
		var box = new ImpellerTextBoxView { Text = text };
		box.CursorPosition = caret;
		return (box, box);
	}

	[Fact]
	public void MarkedTextStandsInTheDocumentWithoutChangingTheText()
	{
		var (box, client) = Field("ab", 1);
		client.SetEditingMarkedText("にほ", 2, 0);
		Assert.Equal("aにほb", client.EditingText);
		Assert.Equal((1, 2), client.EditingMarkedRange);
		Assert.Equal((3, 0), client.EditingSelection);
		Assert.Equal("ab", box.Text);
	}

	[Fact]
	public void MarkedTextReplacesTheSelectionWhenCommitted()
	{
		var (box, client) = Field("hello world", 0);
		client.SetEditingSelection(6, 5);
		client.SetEditingMarkedText("にほん", 3, 0);
		Assert.Equal("hello にほん", client.EditingText);
		client.UnmarkEditingText();
		Assert.Equal("hello にほん", box.Text);
		Assert.Null(client.EditingMarkedRange);
		Assert.Equal((9, 0), client.EditingSelection);
	}

	[Fact]
	public void UpdatingMarkedTextReplacesThePreviousComposition()
	{
		var (box, client) = Field("x", 1);
		client.SetEditingMarkedText("n", 1, 0);
		client.SetEditingMarkedText("に", 1, 0);
		Assert.Equal("xに", client.EditingText);
		client.SetEditingMarkedText("", 0, 0);
		Assert.Null(client.EditingMarkedRange);
		Assert.Equal("x", client.EditingText);
		Assert.Equal("x", box.Text);
	}

	[Fact]
	public void SelectingInsideMarkedTextMovesTheCaretWithinIt()
	{
		var (_, client) = Field("", 0);
		client.SetEditingMarkedText("にほん", 3, 0);
		client.SetEditingSelection(1, 1);
		Assert.Equal((1, 1), client.EditingSelection);
		Assert.Equal((0, 3), client.EditingMarkedRange);
	}

	[Fact]
	public void SelectingOutsideMarkedTextCommitsItFirst()
	{
		var (box, client) = Field("ab", 2);
		client.SetEditingMarkedText("に", 1, 0);
		client.SetEditingSelection(0, 0);
		Assert.Equal("abに", box.Text);
		Assert.Null(client.EditingMarkedRange);
		Assert.Equal((0, 0), client.EditingSelection);
	}

	[Fact]
	public void ReplacingARangeIsACorrection()
	{
		var (box, client) = Field("I hvae ", 7);
		client.ReplaceEditingText(2, 4, "have");
		Assert.Equal("I have ", box.Text);
		Assert.Equal((6, 0), client.EditingSelection);
	}

	[Fact]
	public void ReplacingRespectsMaxLengthAndSingleLine()
	{
		var (box, client) = Field("ab", 2);
		box.MaxLength = 4;
		client.ReplaceEditingText(2, 0, "c\nd\ne");
		Assert.Equal("abc ", box.Text);
	}

	[Fact]
	public void PasswordDocumentIsBulletsOfTheTextsLength()
	{
		var (box, client) = Field("secret", 6);
		box.IsPassword = true;
		Assert.Equal("••••••", client.EditingText);
	}

	[Fact]
	public void ReadOnlyFieldIgnoresEdits()
	{
		var (box, client) = Field("fixed", 5);
		box.IsReadOnly = true;
		client.ReplaceEditingText(0, 5, "changed");
		client.SetEditingMarkedText("x", 1, 0);
		Assert.Equal("fixed", box.Text);
		Assert.Null(client.EditingMarkedRange);
	}

	[Fact]
	public void StateCarriesPredictionAndSpellCheck()
	{
		var box = new ImpellerTextBoxView { IsTextPredictionEnabled = false, IsSpellCheckEnabled = false };
		var state = box.GetTextInputState(default);
		Assert.False(state.IsTextPredictionEnabled);
		Assert.False(state.IsSpellCheckEnabled);
	}
}
