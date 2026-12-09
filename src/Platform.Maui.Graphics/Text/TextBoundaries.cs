using System.Globalization;

namespace Microsoft.Maui.Platform.MauiGraphics.Text;

/// <summary>
/// Grapheme cluster boundaries (UAX #29 extended grapheme clusters, as <see cref="StringInfo"/> implements them):
/// what the caret steps over and backspace deletes, so an emoji ZWJ sequence, a flag, or a letter with its combining
/// marks is one unit.
/// </summary>
public static class TextBoundaries
{
	/// <summary>For each UTF-16 index of <paramref name="text"/>, whether a grapheme cluster starts there.</summary>
	public static bool[] GraphemeStarts(ReadOnlySpan<char> text)
	{
		var starts = new bool[text.Length];
		var i = 0;
		while (i < text.Length)
		{
			starts[i] = true;
			i += Math.Max(1, StringInfo.GetNextTextElementLength(text[i..]));
		}
		return starts;
	}

	/// <summary>The grapheme boundary before <paramref name="index"/> (0 at the start).</summary>
	public static int PreviousGrapheme(ReadOnlySpan<char> text, int index)
	{
		index = Math.Clamp(index, 0, text.Length);
		var previous = 0;
		var i = 0;
		while (i < index)
		{
			previous = i;
			i += Math.Max(1, StringInfo.GetNextTextElementLength(text[i..]));
		}
		return previous;
	}

	/// <summary>The grapheme boundary after <paramref name="index"/> (the length at the end).</summary>
	public static int NextGrapheme(ReadOnlySpan<char> text, int index)
	{
		if (index >= text.Length)
			return text.Length;
		var i = 0;
		while (i <= index)
			i += Math.Max(1, StringInfo.GetNextTextElementLength(text[i..]));
		return Math.Min(i, text.Length);
	}

	/// <summary>Snaps <paramref name="index"/> back to the start of the grapheme it falls inside.</summary>
	public static int Snap(ReadOnlySpan<char> text, int index)
	{
		index = Math.Clamp(index, 0, text.Length);
		var i = 0;
		var start = 0;
		while (i <= index && i < text.Length)
		{
			start = i;
			i += Math.Max(1, StringInfo.GetNextTextElementLength(text[i..]));
		}
		return index >= text.Length ? text.Length : start;
	}
}
