namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>How the on-screen keyboard capitalizes a field's text.</summary>
public enum MgTextCapitalization
{
	None,
	Sentences,
	Words,
	Characters,
}

/// <summary>
/// The keyboard behavior a field's MAUI Keyboard and prediction settings ask for, as MAUI maps them on its native
/// platforms: the hosts turn it into their own traits (UIKit's, Android's InputType, the web's attributes).
/// </summary>
public static class MgTextInputTraits
{
	/// <summary>
	/// A custom keyboard's Capitalize flags (Character, then Word, then Sentence; none of them: no capitalization);
	/// otherwise sentences for the word keyboards (Default, Chat, Text) and none for the rest (Email, Url, Numeric,
	/// Telephone, Plain). A password is never capitalized.
	/// </summary>
	public static MgTextCapitalization Capitalization(MgTextInputState state)
	{
		if (state.IsPassword)
			return MgTextCapitalization.None;
		if (state.Keyboard is CustomKeyboard custom)
		{
			if (custom.Flags.HasFlag(KeyboardFlags.CapitalizeCharacter))
				return MgTextCapitalization.Characters;
			if (custom.Flags.HasFlag(KeyboardFlags.CapitalizeWord))
				return MgTextCapitalization.Words;
			return custom.Flags.HasFlag(KeyboardFlags.CapitalizeSentence) ? MgTextCapitalization.Sentences : MgTextCapitalization.None;
		}
		return IsWordKeyboard(state.Keyboard) ? MgTextCapitalization.Sentences : MgTextCapitalization.None;
	}

	/// <summary>
	/// Whether the keyboard may suggest and autocorrect words: IsTextPredictionEnabled, on a word keyboard (or a custom
	/// one with the Suggestions flag); never in a password.
	/// </summary>
	public static bool Suggests(MgTextInputState state)
		=> !state.IsPassword && state.IsTextPredictionEnabled
			&& (state.Keyboard is CustomKeyboard custom ? custom.Flags.HasFlag(KeyboardFlags.Suggestions) : IsWordKeyboard(state.Keyboard));

	/// <summary>Whether the keyboard may mark misspelled words: IsSpellCheckEnabled, as for suggestions.</summary>
	public static bool SpellChecks(MgTextInputState state)
		=> !state.IsPassword && state.IsSpellCheckEnabled
			&& (state.Keyboard is CustomKeyboard custom ? custom.Flags.HasFlag(KeyboardFlags.Spellcheck) : IsWordKeyboard(state.Keyboard));

	static bool IsWordKeyboard(Keyboard? keyboard)
		=> keyboard is null || keyboard == Keyboard.Default || keyboard == Keyboard.Chat || keyboard == Keyboard.Text;
}
