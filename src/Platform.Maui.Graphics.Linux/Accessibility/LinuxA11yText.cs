namespace Microsoft.Maui.Platform.MauiGraphics.Linux.Accessibility;

/// <summary>
/// Text offsets for GtkAccessibleText: GTK counts characters (Unicode scalar values), the scene counts UTF-16 units.
/// Also the boundaries AT-SPI asks for (character, word, sentence, line, paragraph).
/// </summary>
static class LinuxA11yText
{
	public static int CharCount(string text)
	{
		var count = 0;
		var i = 0;
		while (i < text.Length)
		{
			i += char.IsSurrogatePair(text, i) ? 2 : 1;
			count++;
		}
		return count;
	}

	/// <summary>The UTF-16 index of character <paramref name="characters"/> (clamped to the text).</summary>
	public static int ToUtf16(string text, long characters)
	{
		var index = 0;
		var count = 0L;
		while (index < text.Length && count < characters)
		{
			index += char.IsSurrogatePair(text, index) ? 2 : 1;
			count++;
		}
		return index;
	}

	/// <summary>The character offset of UTF-16 index <paramref name="utf16"/>.</summary>
	public static int ToCharacters(string text, int utf16)
	{
		var end = Math.Clamp(utf16, 0, text.Length);
		var count = 0;
		var i = 0;
		while (i < end)
		{
			i += char.IsSurrogatePair(text, i) ? 2 : 1;
			count++;
		}
		return count;
	}

	/// <summary>Characters <paramref name="start"/> to <paramref name="end"/> (end past the text, e.g. G_MAXUINT, means to the end).</summary>
	public static string Slice(string text, uint start, uint end)
	{
		var s = ToUtf16(text, start);
		var e = ToUtf16(text, Math.Max(start, end));
		return text[s..e];
	}

	/// <summary>The unit of <paramref name="granularity"/> around character <paramref name="offset"/>, in characters.</summary>
	public static (uint Start, uint End) Boundary(LinuxAccessibleNode? node, string text, uint offset, Gtk.AccessibleTextGranularity granularity)
	{
		var at = ToUtf16(text, offset);
		var (s, e) = granularity switch
		{
			Gtk.AccessibleTextGranularity.Character => (at, Math.Min(text.Length, at + (at < text.Length && char.IsSurrogatePair(text, at) ? 2 : 1))),
			Gtk.AccessibleTextGranularity.Word => Word(text, at),
			Gtk.AccessibleTextGranularity.Sentence => Sentence(text, at),
			Gtk.AccessibleTextGranularity.Line => node?.LineAt(at) is { } line ? (line.Start, line.Start + line.Length) : Paragraph(text, at),
			_ => Paragraph(text, at),
		};
		s = Math.Clamp(s, 0, text.Length);
		e = Math.Clamp(e, s, text.Length);
		return ((uint)ToCharacters(text, s), (uint)ToCharacters(text, e));
	}

	static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '\'' || char.IsSurrogate(c);

	/// <summary>A word and the spaces after it (AT-SPI's "word start" boundaries).</summary>
	static (int, int) Word(string text, int at)
	{
		var i = Math.Min(at, text.Length);
		while (i > 0 && IsWordChar(text[i - 1]))
			i--;
		// Between words: the word before the gap.
		if (i == at && (at >= text.Length || !IsWordChar(text[at])))
		{
			var back = at;
			while (back > 0 && !IsWordChar(text[back - 1]))
				back--;
			while (back > 0 && IsWordChar(text[back - 1]))
				back--;
			i = back;
		}
		var end = i;
		while (end < text.Length && IsWordChar(text[end]))
			end++;
		while (end < text.Length && !IsWordChar(text[end]))
			end++;
		return (i, end);
	}

	static (int, int) Sentence(string text, int at)
	{
		var start = 0;
		for (var i = 0; i < Math.Min(at, text.Length); i++)
		{
			if (text[i] is '.' or '!' or '?' or '\n' && i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))
				start = i + 1;
		}
		while (start < text.Length && char.IsWhiteSpace(text[start]) && start < at)
			start++;
		var end = start;
		while (end < text.Length && !(text[end] is '.' or '!' or '?' or '\n'))
			end++;
		while (end < text.Length && (text[end] is '.' or '!' or '?' || char.IsWhiteSpace(text[end])))
			end++;
		return (start, end);
	}

	static (int, int) Paragraph(string text, int at)
	{
		var start = at <= 0 ? 0 : text.LastIndexOf('\n', Math.Min(at, text.Length) - 1) + 1;
		var newline = text.IndexOf('\n', Math.Min(at, text.Length));
		var end = newline < 0 ? text.Length : newline + 1;
		return (start, end);
	}
}
