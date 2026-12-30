using Microsoft.Maui;
using Microsoft.Maui.Platform.Impeller;

namespace Platform.Maui.Impeller.Tests.Text;

/// <summary>The keyboard traits a field's Keyboard and prediction settings ask for, as every host applies them.</summary>
public class TextInputTraitsTests
{
	static ImpellerTextInputState State(Keyboard? keyboard, bool password = false, bool prediction = true, bool spellCheck = true)
		=> new(default, keyboard, false, password, "", 0, 0) { IsTextPredictionEnabled = prediction, IsSpellCheckEnabled = spellCheck };

	[Fact]
	public void WordKeyboardsCapitalizeSentencesAndSuggest()
	{
		foreach (var keyboard in new[] { null, Keyboard.Default, Keyboard.Chat, Keyboard.Text })
		{
			Assert.Equal(ImpellerTextCapitalization.Sentences, ImpellerTextInputTraits.Capitalization(State(keyboard)));
			Assert.True(ImpellerTextInputTraits.Suggests(State(keyboard)));
			Assert.True(ImpellerTextInputTraits.SpellChecks(State(keyboard)));
		}
	}

	[Fact]
	public void OtherKeyboardsNeitherCapitalizeNorSuggest()
	{
		foreach (var keyboard in new[] { Keyboard.Email, Keyboard.Url, Keyboard.Numeric, Keyboard.Telephone, Keyboard.Plain })
		{
			Assert.Equal(ImpellerTextCapitalization.None, ImpellerTextInputTraits.Capitalization(State(keyboard)));
			Assert.False(ImpellerTextInputTraits.Suggests(State(keyboard)));
		}
	}

	[Theory]
	[InlineData(KeyboardFlags.CapitalizeCharacter, ImpellerTextCapitalization.Characters)]
	[InlineData(KeyboardFlags.CapitalizeWord, ImpellerTextCapitalization.Words)]
	[InlineData(KeyboardFlags.CapitalizeSentence, ImpellerTextCapitalization.Sentences)]
	[InlineData(KeyboardFlags.Suggestions, ImpellerTextCapitalization.None)]
	public void ACustomKeyboardCapitalizesAsItsFlagsSay(KeyboardFlags flags, ImpellerTextCapitalization expected)
		=> Assert.Equal(expected, ImpellerTextInputTraits.Capitalization(State(Keyboard.Create(flags))));

	[Fact]
	public void ACustomKeyboardSuggestsAndSpellChecksOnlyWithItsFlags()
	{
		Assert.True(ImpellerTextInputTraits.Suggests(State(Keyboard.Create(KeyboardFlags.Suggestions))));
		Assert.False(ImpellerTextInputTraits.Suggests(State(Keyboard.Create(KeyboardFlags.CapitalizeWord))));
		Assert.True(ImpellerTextInputTraits.SpellChecks(State(Keyboard.Create(KeyboardFlags.Spellcheck))));
		Assert.False(ImpellerTextInputTraits.SpellChecks(State(Keyboard.Create(KeyboardFlags.Suggestions))));
	}

	[Fact]
	public void PredictionAndSpellCheckSettingsTurnThemOff()
	{
		Assert.False(ImpellerTextInputTraits.Suggests(State(Keyboard.Chat, prediction: false)));
		Assert.False(ImpellerTextInputTraits.SpellChecks(State(Keyboard.Chat, spellCheck: false)));
	}

	[Fact]
	public void APasswordIsNeverCapitalizedOrCorrected()
	{
		var password = State(Keyboard.Create(KeyboardFlags.All), password: true);
		Assert.Equal(ImpellerTextCapitalization.None, ImpellerTextInputTraits.Capitalization(password));
		Assert.False(ImpellerTextInputTraits.Suggests(password));
		Assert.False(ImpellerTextInputTraits.SpellChecks(password));
	}
}
