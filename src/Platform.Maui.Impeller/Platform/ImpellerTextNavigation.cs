using System.Globalization;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// Text units for screen readers (VoiceOver's rotor, TalkBack's granularity, UIA text ranges, AT-SPI text): characters
/// are grapheme clusters as the caret moves over them (<see cref="TextBoundaries"/>), lines come from the shaped layout
/// (<see cref="IImpellerSemanticText.GetSemanticLine"/>), words, sentences and paragraphs from the text itself.
/// </summary>
public static class ImpellerTextNavigation
{
	/// <summary>The unit of <paramref name="unit"/> around <paramref name="offset"/> (start inclusive, end exclusive).</summary>
	public static (int Start, int End) Boundary(IImpellerSemanticText text, int offset, ImpellerTextGranularity unit)
	{
		var value = text.SemanticTextValue;
		if (unit == ImpellerTextGranularity.Line)
		{
			var length = value.Length;
			offset = Math.Clamp(offset, 0, length);
			var (start, count) = text.GetSemanticLineRange(text.GetSemanticLine(offset));
			return (Math.Clamp(start, 0, length), Math.Clamp(start + count, 0, length));
		}
		return Boundary(value, offset, unit);
	}

	/// <summary>The unit around <paramref name="offset"/> in plain text (lines are paragraphs here: there's no layout).</summary>
	public static (int Start, int End) Boundary(string text, int offset, ImpellerTextGranularity unit)
	{
		var length = text.Length;
		if (length == 0)
			return (0, 0);
		// At the end, the unit is the last one (as a caret after the last character reads it).
		offset = Math.Clamp(offset, 0, length);
		var at = offset == length ? length - 1 : offset;
		return unit switch
		{
			ImpellerTextGranularity.Character => (TextBoundaries.Snap(text, at), TextBoundaries.NextGrapheme(text, TextBoundaries.Snap(text, at))),
			ImpellerTextGranularity.Word => Unit(text, at, WordStarts(text)),
			ImpellerTextGranularity.Sentence => Unit(text, at, SentenceStarts(text)),
			ImpellerTextGranularity.Line or ImpellerTextGranularity.Paragraph => Unit(text, at, ParagraphStarts(text)),
			_ => (0, length),
		};
	}

	/// <summary>The start of the next unit after the one holding <paramref name="offset"/> (the length at the end).</summary>
	public static int Next(IImpellerSemanticText text, int offset, ImpellerTextGranularity unit)
	{
		var length = text.SemanticTextValue.Length;
		if (offset >= length)
			return length;
		return Math.Max(offset + 1, Boundary(text, offset, unit).End);
	}

	/// <summary>The start of the unit before <paramref name="offset"/> (0 at the start).</summary>
	public static int Previous(IImpellerSemanticText text, int offset, ImpellerTextGranularity unit)
	{
		if (offset <= 0)
			return 0;
		var (start, _) = Boundary(text, offset - 1, unit);
		return start;
	}

	static (int Start, int End) Unit(string text, int at, List<int> starts)
	{
		var index = starts.FindLastIndex(s => s <= at);
		var start = index < 0 ? 0 : starts[index];
		var end = index + 1 < starts.Count ? starts[index + 1] : text.Length;
		return (start, end);
	}

	enum CharKind
	{
		Word,
		Space,
		Other,
	}

	static CharKind KindOf(string text, int index)
	{
		var c = text[index];
		if (char.IsWhiteSpace(c))
			return CharKind.Space;
		var category = CharUnicodeInfo.GetUnicodeCategory(text, index);
		return category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
			or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber
			or UnicodeCategory.OtherNumber or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
			or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.Surrogate
			|| c is '\'' or '’'
			? CharKind.Word
			: CharKind.Other;
	}

	/// <summary>
	/// Word starts: a run of letters, digits and marks (apostrophes inside), or one other symbol (an emoji, punctuation),
	/// each with the spaces after it, as UIA's and VoiceOver's word units take them. Leading spaces are a unit of their own.
	/// </summary>
	static List<int> WordStarts(string text)
	{
		var starts = new List<int> { 0 };
		var graphemes = TextBoundaries.GraphemeStarts(text);
		var previous = KindOf(text, 0);
		var i = TextBoundaries.NextGrapheme(text, 0);
		while (i < text.Length)
		{
			var kind = KindOf(text, i);
			var startsHere = graphemes[i] && kind != CharKind.Space && (previous == CharKind.Space || kind == CharKind.Other || previous == CharKind.Other || kind != previous);
			if (startsHere)
				starts.Add(i);
			previous = kind;
			i = TextBoundaries.NextGrapheme(text, i);
		}
		return starts;
	}

	/// <summary>Sentence starts: after . ! ? (and their full-width forms) followed by spaces, and after paragraph breaks.</summary>
	static List<int> SentenceStarts(string text)
	{
		var starts = new List<int> { 0 };
		var i = 0;
		while (i < text.Length)
		{
			var c = text[i];
			if (c is '\n' or '\u2029')
			{
				if (i + 1 < text.Length)
					starts.Add(i + 1);
			}
			else if (c is '.' or '!' or '?' or '。' or '！' or '？' or '…')
			{
				var j = i + 1;
				while (j < text.Length && text[j] is '.' or '!' or '?' or '"' or '\'' or ')' or '”' or '’')
					j++;
				var spaced = j < text.Length && char.IsWhiteSpace(text[j]) && text[j] is not ('\n' or '\u2029');
				while (j < text.Length && char.IsWhiteSpace(text[j]) && text[j] is not ('\n' or '\u2029'))
					j++;
				if ((spaced || c is '。' or '！' or '？') && j < text.Length && j > i + 1 && starts[^1] != j)
					starts.Add(j);
				i = j - 1;
			}
			i++;
		}
		return starts.Distinct().OrderBy(s => s).ToList();
	}

	/// <summary>Paragraph starts: after each line feed (or paragraph separator); the break belongs to the paragraph it ends.</summary>
	static List<int> ParagraphStarts(string text)
	{
		var starts = new List<int> { 0 };
		starts.AddRange(Enumerable.Range(0, text.Length).Where(i => text[i] is '\n' or '\u2029' && i + 1 < text.Length).Select(i => i + 1));
		return starts;
	}
}
