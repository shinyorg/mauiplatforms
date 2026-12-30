using Microsoft.Maui;
using Microsoft.Maui.Platform.MauiGraphics;

namespace Platform.Maui.Graphics.Tests.Text;

/// <summary>The keyboard traits a field's Keyboard and prediction settings ask for, as every host applies them.</summary>
public class TextInputTraitsTests
{
	static MgTextInputState State(Keyboard? keyboard, bool password = false, bool prediction = true, bool spellCheck = true)
		=> new(default, keyboard, false, password, "", 0, 0) { IsTextPredictionEnabled = prediction, IsSpellCheckEnabled = spellCheck };

	[Fact]
	public void WordKeyboardsCapitalizeSentencesAndSuggest()
	{
		foreach (var keyboard in new[] { null, Keyboard.Default, Keyboard.Chat, Keyboard.Text })
		{
			Assert.Equal(MgTextCapitalization.Sentences, MgTextInputTraits.Capitalization(State(keyboard)));
			Assert.True(MgTextInputTraits.Suggests(State(keyboard)));
			Assert.True(MgTextInputTraits.SpellChecks(State(keyboard)));
		}
	}

	[Fact]
	public void OtherKeyboardsNeitherCapitalizeNorSuggest()
	{
		foreach (var keyboard in new[] { Keyboard.Email, Keyboard.Url, Keyboard.Numeric, Keyboard.Telephone, Keyboard.Plain })
		{
			Assert.Equal(MgTextCapitalization.None, MgTextInputTraits.Capitalization(State(keyboard)));
			Assert.False(MgTextInputTraits.Suggests(State(keyboard)));
		}
	}

	[Theory]
	[InlineData(KeyboardFlags.CapitalizeCharacter, MgTextCapitalization.Characters)]
	[InlineData(KeyboardFlags.CapitalizeWord, MgTextCapitalization.Words)]
	[InlineData(KeyboardFlags.CapitalizeSentence, MgTextCapitalization.Sentences)]
	[InlineData(KeyboardFlags.Suggestions, MgTextCapitalization.None)]
	public void ACustomKeyboardCapitalizesAsItsFlagsSay(KeyboardFlags flags, MgTextCapitalization expected)
		=> Assert.Equal(expected, MgTextInputTraits.Capitalization(State(Keyboard.Create(flags))));

	[Fact]
	public void ACustomKeyboardSuggestsAndSpellChecksOnlyWithItsFlags()
	{
		Assert.True(MgTextInputTraits.Suggests(State(Keyboard.Create(KeyboardFlags.Suggestions))));
		Assert.False(MgTextInputTraits.Suggests(State(Keyboard.Create(KeyboardFlags.CapitalizeWord))));
		Assert.True(MgTextInputTraits.SpellChecks(State(Keyboard.Create(KeyboardFlags.Spellcheck))));
		Assert.False(MgTextInputTraits.SpellChecks(State(Keyboard.Create(KeyboardFlags.Suggestions))));
	}

	[Fact]
	public void PredictionAndSpellCheckSettingsTurnThemOff()
	{
		Assert.False(MgTextInputTraits.Suggests(State(Keyboard.Chat, prediction: false)));
		Assert.False(MgTextInputTraits.SpellChecks(State(Keyboard.Chat, spellCheck: false)));
	}

	[Fact]
	public void APasswordIsNeverCapitalizedOrCorrected()
	{
		var password = State(Keyboard.Create(KeyboardFlags.All), password: true);
		Assert.Equal(MgTextCapitalization.None, MgTextInputTraits.Capitalization(password));
		Assert.False(MgTextInputTraits.Suggests(password));
		Assert.False(MgTextInputTraits.SpellChecks(password));
	}
}
