using Microsoft.Maui;
using Microsoft.Maui.Platform.Skia;

namespace Platform.Maui.Skia.Tests.Text;

/// <summary>The keyboard traits a field's Keyboard and prediction settings ask for, as every host applies them.</summary>
public class TextInputTraitsTests
{
	static SkiaTextInputState State(Keyboard? keyboard, bool password = false, bool prediction = true, bool spellCheck = true)
		=> new(default, keyboard, false, password, "", 0, 0) { IsTextPredictionEnabled = prediction, IsSpellCheckEnabled = spellCheck };

	[Fact]
	public void WordKeyboardsCapitalizeSentencesAndSuggest()
	{
		foreach (var keyboard in new[] { null, Keyboard.Default, Keyboard.Chat, Keyboard.Text })
		{
			Assert.Equal(SkiaTextCapitalization.Sentences, SkiaTextInputTraits.Capitalization(State(keyboard)));
			Assert.True(SkiaTextInputTraits.Suggests(State(keyboard)));
			Assert.True(SkiaTextInputTraits.SpellChecks(State(keyboard)));
		}
	}

	[Fact]
	public void OtherKeyboardsNeitherCapitalizeNorSuggest()
	{
		foreach (var keyboard in new[] { Keyboard.Email, Keyboard.Url, Keyboard.Numeric, Keyboard.Telephone, Keyboard.Plain })
		{
			Assert.Equal(SkiaTextCapitalization.None, SkiaTextInputTraits.Capitalization(State(keyboard)));
			Assert.False(SkiaTextInputTraits.Suggests(State(keyboard)));
		}
	}

	[Theory]
	[InlineData(KeyboardFlags.CapitalizeCharacter, SkiaTextCapitalization.Characters)]
	[InlineData(KeyboardFlags.CapitalizeWord, SkiaTextCapitalization.Words)]
	[InlineData(KeyboardFlags.CapitalizeSentence, SkiaTextCapitalization.Sentences)]
	[InlineData(KeyboardFlags.Suggestions, SkiaTextCapitalization.None)]
	public void ACustomKeyboardCapitalizesAsItsFlagsSay(KeyboardFlags flags, SkiaTextCapitalization expected)
		=> Assert.Equal(expected, SkiaTextInputTraits.Capitalization(State(Keyboard.Create(flags))));

	[Fact]
	public void ACustomKeyboardSuggestsAndSpellChecksOnlyWithItsFlags()
	{
		Assert.True(SkiaTextInputTraits.Suggests(State(Keyboard.Create(KeyboardFlags.Suggestions))));
		Assert.False(SkiaTextInputTraits.Suggests(State(Keyboard.Create(KeyboardFlags.CapitalizeWord))));
		Assert.True(SkiaTextInputTraits.SpellChecks(State(Keyboard.Create(KeyboardFlags.Spellcheck))));
		Assert.False(SkiaTextInputTraits.SpellChecks(State(Keyboard.Create(KeyboardFlags.Suggestions))));
	}

	[Fact]
	public void PredictionAndSpellCheckSettingsTurnThemOff()
	{
		Assert.False(SkiaTextInputTraits.Suggests(State(Keyboard.Chat, prediction: false)));
		Assert.False(SkiaTextInputTraits.SpellChecks(State(Keyboard.Chat, spellCheck: false)));
	}

	[Fact]
	public void APasswordIsNeverCapitalizedOrCorrected()
	{
		var password = State(Keyboard.Create(KeyboardFlags.All), password: true);
		Assert.Equal(SkiaTextCapitalization.None, SkiaTextInputTraits.Capitalization(password));
		Assert.False(SkiaTextInputTraits.Suggests(password));
		Assert.False(SkiaTextInputTraits.SpellChecks(password));
	}
}
