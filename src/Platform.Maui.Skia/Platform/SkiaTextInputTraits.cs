namespace Microsoft.Maui.Platform.Skia;

/// <summary>How the on-screen keyboard capitalizes a field's text.</summary>
public enum SkiaTextCapitalization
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
public static class SkiaTextInputTraits
{
	/// <summary>
	/// A custom keyboard's Capitalize flags (Character, then Word, then Sentence; none of them: no capitalization);
	/// otherwise sentences for the word keyboards (Default, Chat, Text) and none for the rest (Email, Url, Numeric,
	/// Telephone, Plain). A password is never capitalized.
	/// </summary>
	public static SkiaTextCapitalization Capitalization(SkiaTextInputState state)
	{
		if (state.IsPassword)
			return SkiaTextCapitalization.None;
		if (state.Keyboard is CustomKeyboard custom)
		{
			if (custom.Flags.HasFlag(KeyboardFlags.CapitalizeCharacter))
				return SkiaTextCapitalization.Characters;
			if (custom.Flags.HasFlag(KeyboardFlags.CapitalizeWord))
				return SkiaTextCapitalization.Words;
			return custom.Flags.HasFlag(KeyboardFlags.CapitalizeSentence) ? SkiaTextCapitalization.Sentences : SkiaTextCapitalization.None;
		}
		return IsWordKeyboard(state.Keyboard) ? SkiaTextCapitalization.Sentences : SkiaTextCapitalization.None;
	}

	/// <summary>
	/// Whether the keyboard may suggest and autocorrect words: IsTextPredictionEnabled, on a word keyboard (or a custom
	/// one with the Suggestions flag); never in a password.
	/// </summary>
	public static bool Suggests(SkiaTextInputState state)
		=> !state.IsPassword && state.IsTextPredictionEnabled
			&& (state.Keyboard is CustomKeyboard custom ? custom.Flags.HasFlag(KeyboardFlags.Suggestions) : IsWordKeyboard(state.Keyboard));

	/// <summary>Whether the keyboard may mark misspelled words: IsSpellCheckEnabled, as for suggestions.</summary>
	public static bool SpellChecks(SkiaTextInputState state)
		=> !state.IsPassword && state.IsSpellCheckEnabled
			&& (state.Keyboard is CustomKeyboard custom ? custom.Flags.HasFlag(KeyboardFlags.Spellcheck) : IsWordKeyboard(state.Keyboard));

	static bool IsWordKeyboard(Keyboard? keyboard)
		=> keyboard is null || keyboard == Keyboard.Default || keyboard == Keyboard.Chat || keyboard == Keyboard.Text;
}
