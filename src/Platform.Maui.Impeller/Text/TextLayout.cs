using System.Globalization;
using HarfBuzzSharp;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Text;

/// <summary>How a run of text looks.</summary>
public sealed record TextStyle
{
	public string? FontFamily { get; init; }
	public float FontSize { get; init; } = 14;
	public int FontWeight { get; init; } = 400;
	public bool Italic { get; init; }
	public RenderColor Color { get; init; } = RenderColors.Black;
	public TextDecorations Decorations { get; init; }
	/// <summary>Extra space after each character, in device-independent units.</summary>
	public float CharacterSpacing { get; init; }
	public RenderColor? BackgroundColor { get; init; }
	/// <summary>
	/// The text follows the system's text size (and bold text) setting, <see cref="ImpellerAccessibilitySettings.TextScale"/>:
	/// MAUI's FontAutoScalingEnabled, true by default.
	/// </summary>
	public bool AutoScale { get; init; } = true;

	/// <summary>The style as drawn: scaled by the system's text size and made heavier under bold text, when <see cref="AutoScale"/>.</summary>
	public TextStyle ForAccessibility()
	{
		var scale = ImpellerAccessibilitySettings.TextScale;
		var bold = ImpellerAccessibilitySettings.BoldText;
		if (!AutoScale || (Math.Abs(scale - 1) < 0.001 && !bold))
			return this;
		var size = (float)ImpellerAccessibilitySettings.ScaleFontSize(FontSize);
		return this with
		{
			FontSize = size,
			CharacterSpacing = FontSize > 0 ? CharacterSpacing * size / FontSize : CharacterSpacing,
			FontWeight = bold ? Math.Min(900, Math.Max(600, FontWeight + 200)) : FontWeight,
			AutoScale = false,
		};
	}

	public static TextStyle From(Font font, RenderColor color, double characterSpacing = 0, TextDecorations decorations = TextDecorations.None) => new()
	{
		AutoScale = font.AutoScalingEnabled,
		FontFamily = font.Family,
		FontSize = (float)(font.Size > 0 && double.IsFinite(font.Size) ? font.Size : ImpellerTheme.Current.FontSize),
		FontWeight = (int)font.Weight,
		Italic = font.Slant != FontSlant.Default,
		Color = color,
		CharacterSpacing = (float)characterSpacing,
		Decorations = decorations,
	};
}

public sealed record TextSpan(string Text, TextStyle Style);

public sealed record TextLayoutOptions
{
	public float MaxWidth { get; init; } = float.PositiveInfinity;
	/// <summary>0 for no limit.</summary>
	public int MaxLines { get; init; }
	public LineBreakMode LineBreakMode { get; init; } = LineBreakMode.WordWrap;
	public TextAlignment Alignment { get; init; } = TextAlignment.Start;
	/// <summary>A multiple of the font's natural line height; 0 or less for the natural height.</summary>
	public float LineHeight { get; init; }
	/// <summary>
	/// The view flows right to left: paragraphs are right-to-left (the bidi base direction) and Start alignment is the
	/// right edge. Otherwise each paragraph takes its direction from its first strong character.
	/// </summary>
	public bool IsRightToLeft { get; init; }

	/// <summary>How word-wrapped text picks its line breaks (the host's platform default unless set).</summary>
	public TextBreakStrategy BreakStrategy { get; init; } = DefaultBreakStrategy;

	/// <summary>The platform's default: Android's text views balance paragraphs (HighQuality), other platforms fill each line.</summary>
	public static TextBreakStrategy DefaultBreakStrategy { get; set; } = TextBreakStrategy.Simple;
}

/// <summary>How word-wrapped text picks its line breaks.</summary>
public enum TextBreakStrategy
{
	/// <summary>Each line takes as many words as fit (UIKit, AppKit, the browser, an Android text field).</summary>
	Simple,

	/// <summary>
	/// Breaks chosen over the whole paragraph for even lines, as Android's TextView (BREAK_STRATEGY_HIGH_QUALITY): the
	/// space left on every line but the last counts against a set of breaks, squared, plus a cost for each line.
	/// </summary>
	HighQuality,
}

/// <summary>A run of characters drawn with one font, style and direction, on one line: shaped glyphs placed left to right.</summary>
public sealed class GlyphRun
{
	NativeGlyphRun? _native;

	internal GlyphRun(string text, int start, TextFont font, TextStyle style, float x, float width, float[] offsets, bool rightToLeft,
		ushort[] glyphs, RenderPoint[] positions, IReadOnlyDictionary<int, ImpellerRasterGlyph>? rasters = null)
	{
		Text = text;
		Start = start;
		Font = font;
		Style = style;
		X = x;
		Width = width;
		Offsets = offsets;
		IsRightToLeft = rightToLeft;
		Glyphs = glyphs;
		Positions = positions;
		Rasters = rasters;
	}

	/// <summary>For a run of host-drawn graphemes (emoji the fonts lack): the image of each, by index in the whole text.</summary>
	public IReadOnlyDictionary<int, ImpellerRasterGlyph>? Rasters { get; }

	public string Text { get; }
	/// <summary>Index of the first character in the whole text.</summary>
	public int Start { get; }
	public int End => Start + Text.Length;
	public TextFont Font { get; }
	public TextStyle Style { get; }
	/// <summary>Left edge relative to the line's start.</summary>
	public float X { get; internal set; }
	public float Width { get; }
	/// <summary>
	/// The caret x before each character (in logical order) and after the last, relative to <see cref="X"/>: rising
	/// in a left-to-right run, falling from <see cref="Width"/> in a right-to-left one.
	/// </summary>
	public float[] Offsets { get; }
	public bool IsRightToLeft { get; }
	/// <summary>The glyphs, in visual order (left to right).</summary>
	public ushort[] Glyphs { get; }
	/// <summary>Each glyph's origin relative to the run's left edge and the baseline.</summary>
	public RenderPoint[] Positions { get; }
	/// <summary>For host-drawn words: how many characters each picture in <see cref="Rasters"/> covers (one grapheme when absent).</summary>
	internal IReadOnlyDictionary<int, int>? RasterLengths { get; init; }

	/// <summary>The truncation ellipsis: drawn, but holds no caret positions.</summary>
	public bool IsEllipsis { get; internal init; }

	/// <summary>The run's native glyph run, made on first draw and kept with the run.</summary>
	internal NativeGlyphRun? Native
	{
		get
		{
			if (_native is not null || Glyphs.Length == 0)
				return _native;
			_native = new NativeGlyphRun(Font, Glyphs, Positions);
			return _native;
		}
	}
}

public sealed class TextLine
{
	internal List<(float X, int Index)>? Stops;

	public List<GlyphRun> Runs { get; } = new();
	public float Top { get; internal set; }
	public float Height { get; internal set; }
	public float Baseline { get; internal set; }
	public float Width { get; internal set; }
	/// <summary>Range of the whole text on this line, including a trailing line break or spaces.</summary>
	public int Start { get; internal set; }
	public int End { get; internal set; }
	/// <summary>End of the visible content (before hanging spaces and the line break).</summary>
	public int ContentEnd { get; internal set; }
	/// <summary>The paragraph's base direction is right to left.</summary>
	public bool IsRightToLeft { get; internal set; }
}

/// <summary>
/// Lays out styled text for drawing and editing: font fallback per grapheme, HarfBuzz shaping, the Unicode
/// bidirectional algorithm, word or character wrapping, MaxLines, head/middle/tail truncation, alignment and line
/// height; and maps between caret indexes and points, on grapheme boundaries and in mixed-direction text.
/// <para>
/// Pipeline: graphemes pick a font (fallback when the style's font lacks the character); each paragraph's bidi
/// levels are resolved (<see cref="Bidi"/>); the text is cut into shaping items (one font, level and script, ending
/// after each space) that <see cref="TextShaper"/> shapes and caches; each cluster's advance is spread over its
/// graphemes, which gives the logical widths line breaking works with; each line's runs are then reordered visually
/// (L2) and drawn as positioned glyphs.
/// </para>
/// </summary>
public sealed class TextLayout
{
	const string Ellipsis = "…";
	readonly List<TextLine> _lines = new();
	readonly string _text;
	readonly TextSpan[] _spans;
	readonly TextLayoutOptions _options;
	readonly TextStyle _defaultStyle;

	// Per UTF-16 character: logical advance (a cluster's width spread over its graphemes), piece, bidi level, flags.
	float[] _advances = [];
	int[] _piece = [];
	byte[] _levels = [];
	bool[] _graphemeStart = [];
	bool[] _clusterStart = [];
	int[] _item = [];
	readonly List<(int Font, TextStyle Style)> _pieces = new();
	readonly List<(Typeface Typeface, TextFont Font)> _fonts = new();
	readonly HashSet<int> _rasterPieces = new();
	readonly Dictionary<int, ImpellerRasterGlyph> _rasters = new();
	readonly Dictionary<int, int> _rasterLengths = new();
	readonly List<ShapingItem> _items = new();
	readonly List<(int Start, int End, int Level)> _paragraphs = new();

	/// <summary>A piece of text shaped as one: one font (or host-drawn graphemes, or a line break), one bidi level and script.</summary>
	sealed record ShapingItem(int Start, int End, int Font, int Level, ShapedText? Shaped, bool Raster);

	public TextLayout(string? text, TextStyle style, TextLayoutOptions options)
		: this([new TextSpan(text ?? "", style)], options, style)
	{
	}

	public TextLayout(IReadOnlyList<TextSpan> spans, TextLayoutOptions options, TextStyle? defaultStyle = null)
	{
		// The system's text size and bold text settings apply here, once, so every measure and draw agrees.
		_spans = spans.Select(s => s.Style.AutoScale ? s with { Style = s.Style.ForAccessibility() } : s).ToArray();
		_options = options;
		_defaultStyle = (defaultStyle ?? spans.FirstOrDefault()?.Style ?? new TextStyle()).ForAccessibility();
		_text = string.Concat(_spans.Select(s => s.Text));
		AssignFonts();
		ResolveBidi();
		Shape();
		BreakLines();
	}

	public string Text => _text;

	public IReadOnlyList<TextLine> Lines => _lines;

	public TextLayoutOptions Options => _options;

	/// <summary>The laid-out size: the widest line, and the height of all lines.</summary>
	public Size Size { get; private set; }

	/// <summary>True when lines were cut by MaxLines or truncated.</summary>
	public bool IsTruncated { get; private set; }

	/// <summary>The bidi embedding level of character <paramref name="index"/> (odd is right to left).</summary>
	public int LevelAt(int index) => index >= 0 && index < _levels.Length ? _levels[index] : 0;

	/// <summary>Whether a grapheme cluster starts at <paramref name="index"/> (the end of the text counts).</summary>
	public bool IsGraphemeBoundary(int index) => index <= 0 || index >= _text.Length || _graphemeStart[index];

	// ── Fonts ───────────────────────────────────────────────────────────────

	static bool IsLineBreakText(string element) => element is "\n" or "\r\n" or "\r" or "\u2029" or "\u0085";

	void AssignFonts()
	{
		var n = _text.Length;
		_advances = new float[n];
		_piece = new int[n];
		_graphemeStart = new bool[n];
		_clusterStart = new bool[n];
		var fonts = new Dictionary<(Typeface, float, bool, bool), int>();
		var pieces = new Dictionary<(int, TextStyle), int>();
		var index = 0;
		foreach (var span in _spans)
		{
			var style = span.Style;
			var primary = ImpellerFonts.Resolve(style.FontFamily, style.FontWeight, style.Italic);
			var elements = StringInfo.GetTextElementEnumerator(span.Text);
			while (elements.MoveNext())
			{
				var element = (string)elements.Current;
				var codepoint = CharExtensions.ConvertToUtf32Safe(element);
				// An emoji sequence (❤️‍🔥, 👍🏽, a flag) goes to the emoji font even when the text font has its first
				// character as a plain symbol, so the whole sequence shapes into one picture.
				var isEmoji = IsEmojiSequence(element);
				var emoji = isEmoji ? ImpellerFonts.ResolveEmoji(style.FontWeight, style.Italic) : null;
				if (emoji is not null && !Covers(emoji, element))
					emoji = null;
				// An emoji sequence with no drawable emoji font (Apple Color Emoji, which Impeller can't load) is the
				// host's to draw in color, not the text font's plain symbol.
				var emojiForHost = isEmoji && emoji is null && ImpellerFonts.GlyphRasterizer is not null;
				var covered = emoji is null && !emojiForHost && (codepoint < 0x20 || IsLineBreakText(element) || Covers(primary, element));
				var fallback = emoji ?? (covered || emojiForHost ? null : ImpellerFonts.ResolveCharacter(FirstMissing(primary, element) ?? codepoint, style.FontWeight, style.Italic));
				// Nothing drawable covers it (color emoji): the host draws it, if it can.
				var raster = covered || fallback is not null ? null : ImpellerFonts.Rasterize(element, style);
				int piece;
				if (raster is not null)
				{
					piece = RasterPiece(primary, style);
					_rasters[index] = raster;
					_advances[index] = raster.Advance + style.CharacterSpacing;
				}
				else
				{
					var typeface = fallback ?? primary;
					var embolden = style.FontWeight >= 600 && typeface.FontWeight < 600;
					var skew = style.Italic && typeface.FontSlant == TypefaceSlant.Upright;
					if (!fonts.TryGetValue((typeface, style.FontSize, embolden, skew), out var font))
					{
						font = _fonts.Count;
						fonts[(typeface, style.FontSize, embolden, skew)] = font;
						var sized = ImpellerFonts.ForSize(typeface, style.FontSize);
						_fonts.Add((sized, CreateFont(sized, style)));
					}
					if (!pieces.TryGetValue((font, style), out piece))
					{
						piece = _pieces.Count;
						pieces[(font, style)] = piece;
						_pieces.Add((font, style));
					}
				}

				_graphemeStart[index] = true;
				for (var i = 0; i < element.Length; i++)
					_piece[index + i] = piece;
				index += element.Length;
			}
		}
	}

	static IEnumerable<int> CodePoints(string element)
	{
		for (var i = 0; i < element.Length; i++)
		{
			var c = element[i];
			if (char.IsHighSurrogate(c) && i + 1 < element.Length && char.IsLowSurrogate(element[i + 1]))
			{
				yield return char.ConvertToUtf32(c, element[i + 1]);
				i++;
			}
			else
			{
				yield return c;
			}
		}
	}

	// Joiners and variation selectors needn't have glyphs of their own.
	static bool IsInvisibleFormat(int codepoint) => codepoint is 0x200C or 0x200D or >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF;

	static bool Covers(Typeface typeface, string element)
		=> CodePoints(element).Where(c => !IsInvisibleFormat(c)).All(typeface.ContainsGlyph);

	static int? FirstMissing(Typeface typeface, string element)
	{
		foreach (var c in CodePoints(element).Where(c => !IsInvisibleFormat(c) && !typeface.ContainsGlyph(c)))
			return c;
		return null;
	}

	/// <summary>A grapheme with emoji presentation: an emoji variation selector, a ZWJ sequence, a skin tone, a keycap, a flag or a tag sequence.</summary>
	static bool IsEmojiSequence(string element)
		=> element.Length > 1 && CodePoints(element).Any(c => c is 0xFE0F or 0x200D or 0x20E3 or >= 0x1F3FB and <= 0x1F3FF
			or >= 0x1F1E6 and <= 0x1F1FF or >= 0xE0020 and <= 0xE007F);

	readonly Dictionary<TextStyle, int> _rasterPieceByStyle = new();

	int RasterPiece(Typeface primary, TextStyle style)
	{
		if (_rasterPieceByStyle.TryGetValue(style, out var piece))
			return piece;
		piece = _pieces.Count;
		var sized = ImpellerFonts.ForSize(primary, style.FontSize);
		_fonts.Add((sized, CreateFont(sized, style)));
		_pieces.Add((_fonts.Count - 1, style));
		_rasterPieces.Add(piece);
		_rasterPieceByStyle[style] = piece;
		return piece;
	}

	static TextFont CreateFont(Typeface typeface, TextStyle style)
	{
		var font = new TextFont(typeface, style.FontSize);
		// Synthesize what the typeface lacks.
		if (style.FontWeight >= 600 && typeface.FontWeight < 600)
			font.Embolden = true;
		if (style.Italic && typeface.FontSlant == TypefaceSlant.Upright)
			font.SkewX = -0.2f;
		return font;
	}

	TextFont FontOf(int piece) => _fonts[_pieces[piece].Font].Font;

	// ── Bidi ────────────────────────────────────────────────────────────────

	static bool IsParagraphBreak(char c) => c is '\n' or '\r' or '\u2029' or '\u0085' or '\u001C' or '\u001D' or '\u001E';

	void ResolveBidi()
	{
		var n = _text.Length;
		_levels = new byte[n];
		var forced = _options.IsRightToLeft ? 1 : -1;
		var needsBidi = _options.IsRightToLeft || Bidi.NeedsBidi(_text);
		var start = 0;
		while (start <= n)
		{
			var end = start;
			while (end < n && !IsParagraphBreak(_text[end]))
				end++;
			// The break belongs to the paragraph it ends (\r\n is one break).
			var breakEnd = end < n ? (end + 1 < n && _text[end] == '\r' && _text[end + 1] == '\n' ? end + 2 : end + 1) : end;
			var level = 0;
			if (needsBidi)
			{
				var paragraph = _text.AsSpan(start, breakEnd - start);
				var levels = Bidi.GetLevels(paragraph, forced, out level);
				levels.CopyTo(_levels, start);
			}
			_paragraphs.Add((start, breakEnd, level));
			if (breakEnd >= n)
			{
				// A trailing break opens an empty last paragraph, with the same direction.
				if (breakEnd > start && end < n)
					_paragraphs.Add((n, n, forced == 1 ? 1 : level));
				break;
			}
			start = breakEnd;
		}
		if (_paragraphs.Count == 0)
			_paragraphs.Add((0, 0, forced == 1 ? 1 : 0));
	}

	int ParagraphLevelAt(int index)
	{
		foreach (var paragraph in _paragraphs.Where(p => index >= p.Start && (index < p.End || p.Start == p.End)))
			return paragraph.Level;
		return _paragraphs[^1].Level;
	}

	// ── Shaping ─────────────────────────────────────────────────────────────

	void Shape()
	{
		var n = _text.Length;
		_item = new int[n];
		var scripts = new Script[n];
		var lastScript = Script.Common;
		for (var i = 0; i < n; i++)
		{
			var c = _text[i];
			var codepoint = char.IsHighSurrogate(c) && i + 1 < n && char.IsLowSurrogate(_text[i + 1]) ? char.ConvertToUtf32(c, _text[i + 1]) : c;
			var script = char.IsLowSurrogate(c) && i > 0 ? scripts[i - 1] : TextShaper.ScriptOf(codepoint);
			// Common and Inherited characters (spaces, punctuation, marks) join the script around them.
			if (script == Script.Common || script == Script.Inherited || script == Script.Unknown)
				script = lastScript;
			else
				lastScript = script;
			scripts[i] = script;
		}
		// Leading common characters take the first real script.
		var firstReal = Array.FindIndex(scripts, s => s != Script.Common);
		for (var i = 0; i < firstReal; i++)
			scripts[i] = scripts[firstReal];

		var start = 0;
		while (start < n)
		{
			var lineBreak = IsParagraphBreak(_text[start]) || _text[start] == '\u2028';
			var end = start + 1;
			if (lineBreak)
			{
				if (_text[start] == '\r' && end < n && _text[end] == '\n')
					end++;
			}
			else
			{
				var piece = _piece[start];
				var raster = _rasterPieces.Contains(piece);
				var font = _pieces[piece].Font;
				while (end < n
					&& !(IsSpace(_text[end - 1]) && _graphemeStart[end])
					&& !IsParagraphBreak(_text[end]) && _text[end] != '\u2028'
					&& (!_graphemeStart[end] || (_rasterPieces.Contains(_piece[end]) == raster && _pieces[_piece[end]].Font == font
						&& _levels[end] == _levels[start] && scripts[end] == scripts[start])))
					end++;
			}
			AddItem(start, end, lineBreak, scripts[start]);
			start = end;
		}
	}

	void AddItem(int start, int end, bool lineBreak, Script script)
	{
		var itemIndex = _items.Count;
		for (var i = start; i < end; i++)
			_item[i] = itemIndex;
		_clusterStart[start] = true;
		var piece = _piece[start];
		if (lineBreak)
		{
			_items.Add(new ShapingItem(start, end, -1, _levels[start], null, false));
			for (var i = start; i < end; i++)
				_advances[i] = 0;
			return;
		}
		if (_rasterPieces.Contains(piece))
		{
			_items.Add(new ShapingItem(start, end, _pieces[piece].Font, _levels[start], null, true));
			for (var i = start; i < end; i++)
				_clusterStart[i] = _graphemeStart[i];
			RasterizeWord(start, end, piece);
			return;
		}

		var (typeface, font) = _fonts[_pieces[piece].Font];
		var rtl = (_levels[start] & 1) == 1;
		var shaped = TextShaper.Shape(typeface, _text, start, end - start, rtl, script, ImpellerFonts.Tracking(typeface, font.Size));
		_items.Add(new ShapingItem(start, end, _pieces[piece].Font, _levels[start], shaped, false));

		// Each cluster's width, spread evenly over the graphemes inside it (caret positions inside a ligature).
		var size = font.Size;
		var widths = new float[end - start];
		for (var g = 0; g < shaped.Glyphs.Length; g++)
		{
			var cluster = shaped.Clusters[g];
			widths[cluster] += shaped.Advances[g] * size;
			_clusterStart[start + cluster] = true;
		}
		var clusterStart = start;
		while (clusterStart < end)
		{
			var clusterEnd = clusterStart + 1;
			while (clusterEnd < end && !_clusterStart[clusterEnd])
				clusterEnd++;
			var graphemes = 0;
			for (var i = clusterStart; i < clusterEnd; i++)
				graphemes += _graphemeStart[i] ? 1 : 0;
			var share = widths[clusterStart - start] / Math.Max(1, graphemes);
			for (var i = clusterStart; i < clusterEnd; i++)
				_advances[i] = _graphemeStart[i] ? share + _pieces[_piece[i]].Style.CharacterSpacing : 0;
			clusterStart = clusterEnd;
		}
		// A cluster boundary is only a break or style boundary where a grapheme starts too.
		for (var i = start; i < end; i++)
			_clusterStart[i] &= _graphemeStart[i];
		_clusterStart[start] = true;
	}

	/// <summary>
	/// Host-drawn graphemes (a script no loaded font covers, in the browser) next to each other in one word are drawn
	/// as one picture, so the host's text stack shapes them together: Arabic letters join, Indic clusters form. The
	/// word is then one cluster; its width is spread over its graphemes for caret positions.
	/// </summary>
	void RasterizeWord(int start, int end, int piece)
	{
		var graphemes = 0;
		for (var i = start; i < end; i++)
			graphemes += _graphemeStart[i] ? 1 : 0;
		if (graphemes < 2)
			return;
		var style = _pieces[piece].Style;
		var word = ImpellerFonts.Rasterize(_text[start..end], style);
		if (word is null)
			return;
		for (var i = start; i < end; i++)
			_rasters.Remove(i);
		_rasters[start] = word;
		_rasterLengths[start] = end - start;
		var share = word.Advance / graphemes;
		for (var i = start; i < end; i++)
		{
			_advances[i] = _graphemeStart[i] ? share + style.CharacterSpacing : 0;
			_clusterStart[i] = i == start;
		}
	}

	bool Wraps => _options.LineBreakMode is LineBreakMode.WordWrap or LineBreakMode.CharacterWrap
		|| (_options.MaxLines > 1 && _options.LineBreakMode is LineBreakMode.TailTruncation or LineBreakMode.HeadTruncation or LineBreakMode.MiddleTruncation);

	int MaxLines => _options.MaxLines > 0 ? _options.MaxLines
		: _options.LineBreakMode is LineBreakMode.HeadTruncation or LineBreakMode.MiddleTruncation or LineBreakMode.TailTruncation ? 1
		: int.MaxValue;

	static bool IsSpace(char c) => c is ' ' or '\t' or '　';

	static bool IsLineBreak(char c) => c is '\n' or '\r' or '\u2028' or '\u2029' or '\u0085';

	// CJK ideographs, kana and Hangul may break between any two characters.
	static bool IsIdeographic(char c) => c is >= '⺀' and <= '鿿' or >= '가' and <= '힯' or >= '豈' and <= '﫿' or >= '＀' and <= '￯';

	bool CanBreakAfter(int i)
	{
		var c = _text[i];
		if (IsSpace(c))
			return !NoBreakBeforeAfterSpaces(NextNonSpace(i + 1));
		if (c == '-' || c == '‐' || c == '/' || IsIdeographic(c))
			return true;
		return i + 1 < _text.Length && IsIdeographic(_text[i + 1]);
	}

	int NextNonSpace(int i)
	{
		while (i < _text.Length && IsSpace(_text[i]))
			i++;
		return i;
	}

	/// <summary>
	/// UAX #14 LB13 and LB15c/d, as ICU (Android's and Apple's text stacks) applies them: no break before a closing
	/// bracket, '!', '?' or '/', nor before an infix separator ('.', ',', ':', ';'), even after spaces, so "about .NET"
	/// or "word !" stay together; a separator that starts a number after a space (" .5") may still start a line.
	/// </summary>
	bool NoBreakBeforeAfterSpaces(int j)
	{
		if (j >= _text.Length)
			return false;
		var c = _text[j];
		if (c is ')' or ']' or '}' or '!' or '?' or '/')
			return true;
		if (c is '.' or ',' or ':' or ';')
			return !(j + 1 < _text.Length && char.IsAsciiDigit(_text[j + 1]));
		return false;
	}

	bool IsClusterStart(int i) => i <= 0 || i >= _text.Length || _clusterStart[i];

	// ── Line breaking ───────────────────────────────────────────────────────

	void BreakLines()
	{
		var maxWidth = _options.MaxWidth > 0 ? _options.MaxWidth : float.PositiveInfinity;
		var wraps = Wraps && float.IsFinite(maxWidth);
		var characterWrap = _options.LineBreakMode == LineBreakMode.CharacterWrap;
		var ranges = new List<(int Start, int End, int ContentEnd)>();

		var optimal = wraps && !characterWrap && _options.BreakStrategy == TextBreakStrategy.HighQuality ? OptimalLines(maxWidth) : null;
		if (optimal is not null)
			ranges.AddRange(optimal);

		var lineStart = 0;
		var done = optimal is not null;
		while (!done)
		{
			var (end, contentEnd, hard) = NextLine(lineStart, wraps, maxWidth, characterWrap);
			ranges.Add((lineStart, end, contentEnd));
			if (end >= _text.Length)
			{
				// A trailing line break starts an empty last line (the caret goes there).
				if (hard)
					ranges.Add((_text.Length, _text.Length, _text.Length));
				done = true;
			}
			lineStart = end;
		}

		if (_text.Length == 0 && ranges.Count == 0)
			ranges.Add((0, 0, 0));

		var maxLines = MaxLines;
		if (ranges.Count > maxLines)
		{
			IsTruncated = true;
			var last = ranges[maxLines - 1];
			ranges.RemoveRange(maxLines, ranges.Count - maxLines);
			// The last kept line runs to the end of the text, to be truncated below.
			ranges[^1] = (last.Start, _text.Length, TrimTrailing(last.Start, _text.Length));
		}

		var y = 0f;
		var maxLineWidth = 0f;
		for (var n = 0; n < ranges.Count; n++)
		{
			var (start, end, contentEnd) = ranges[n];
			var line = BuildLine(start, end, contentEnd);
			var isLast = n == ranges.Count - 1;
			if (isLast && float.IsFinite(maxWidth) && line.Width > maxWidth + 0.01f
				&& _options.LineBreakMode is LineBreakMode.TailTruncation or LineBreakMode.HeadTruncation or LineBreakMode.MiddleTruncation
				|| isLast && IsTruncated && _options.LineBreakMode is not (LineBreakMode.NoWrap or LineBreakMode.WordWrap or LineBreakMode.CharacterWrap))
			{
				line = Truncate(start, contentEnd, maxWidth);
				IsTruncated = true;
			}
			ApplyMetrics(line, y);
			_lines.Add(line);
			y += line.Height;
			maxLineWidth = Math.Max(maxLineWidth, line.Width);
		}

		Size = new Size(Math.Ceiling(maxLineWidth), Math.Ceiling(y));
	}

	/// <summary>
	/// The lines of word-wrapped text with breaks chosen per paragraph as Android's minikin does for high quality: the
	/// least total of (space left)² on each line but the last plus a penalty per line of font size × line width. Null when
	/// a word doesn't fit a line by itself (the simple breaker then breaks it mid-word).
	/// </summary>
	List<(int Start, int End, int ContentEnd)>? OptimalLines(float maxWidth)
	{
		var prefix = new float[_text.Length + 1];
		for (var i = 0; i < _text.Length; i++)
			prefix[i + 1] = prefix[i] + _advances[i];
		var fontSize = _spans.Length > 0 ? _spans.Max(s => s.Style.FontSize) : 14f;
		var linePenalty = fontSize * maxWidth;

		var lines = new List<(int Start, int End, int ContentEnd)>();
		var start = 0;
		var done = false;
		while (!done)
		{
			var hard = start;
			while (hard < _text.Length && !IsLineBreak(_text[hard]))
				hard++;
			var paragraph = OptimalParagraph(start, hard, maxWidth, linePenalty, prefix);
			if (paragraph is null)
				return null;
			if (hard < _text.Length)
			{
				var length = _text[hard] == '\r' && hard + 1 < _text.Length && _text[hard + 1] == '\n' ? 2 : 1;
				// The paragraph's last line ends at its line break, as the simple breaker's does.
				paragraph[^1] = (paragraph[^1].Start, hard + length, hard);
				start = hard + length;
				// A trailing line break starts an empty last line (the caret goes there).
				if (start >= _text.Length)
				{
					lines.AddRange(paragraph);
					lines.Add((_text.Length, _text.Length, _text.Length));
					done = true;
				}
				else
				{
					lines.AddRange(paragraph);
				}
			}
			else
			{
				lines.AddRange(paragraph);
				done = true;
			}
		}
		return lines;
	}

	List<(int Start, int End, int ContentEnd)>? OptimalParagraph(int from, int to, float maxWidth, float linePenalty, float[] prefix)
	{
		// Break candidates: the paragraph's start, each break opportunity inside it, and its end.
		var breaks = new List<int> { from };
		breaks.AddRange(Enumerable.Range(from + 1, Math.Max(0, to - from - 1)).Where(k => CanBreakAfter(k - 1) && IsClusterStart(k) && !IsSpace(_text[k])));
		breaks.Add(to);
		if (to == from)
			return [(from, to, to)];

		var count = breaks.Count;
		var best = new double[count];
		var previous = new int[count];
		for (var j = 1; j < count; j++)
		{
			best[j] = double.PositiveInfinity;
			var contentEnd = TrimSpaces(from, breaks[j]);
			var isLast = j == count - 1;
			var i = j - 1;
			var fits = true;
			while (i >= 0 && fits)
			{
				var lineStart = breaks[i];
				var width = prefix[contentEnd] - prefix[lineStart];
				fits = width <= maxWidth + 0.01f;
				if (fits && !double.IsPositiveInfinity(best[i]))
				{
					var slack = maxWidth - width;
					var score = best[i] + (isLast ? 0 : (double)slack * slack) + linePenalty;
					if (score < best[j])
					{
						best[j] = score;
						previous[j] = i;
					}
				}
				i--;
			}
			if (double.IsPositiveInfinity(best[j]))
				return null;
		}

		var lines = new List<(int Start, int End, int ContentEnd)>();
		for (var j = count - 1; j > 0; j = previous[j])
			lines.Insert(0, (breaks[previous[j]], breaks[j], TrimSpaces(breaks[previous[j]], breaks[j])));
		return lines;
	}

	int TrimSpaces(int start, int end)
	{
		while (end > start && IsSpace(_text[end - 1]))
			end--;
		return end;
	}

	/// <summary>Finds where the line starting at <paramref name="start"/> ends: (next line's start, end of its visible content, ended by a line break).</summary>
	(int End, int ContentEnd, bool Hard) NextLine(int start, bool wraps, float maxWidth, bool characterWrap)
	{
		var width = 0f;
		var lastBreak = -1;
		for (var i = start; i < _text.Length; i++)
		{
			var c = _text[i];
			if (IsLineBreak(c))
			{
				var length = c == '\r' && i + 1 < _text.Length && _text[i + 1] == '\n' ? 2 : 1;
				return (i + length, i, true);
			}

			var next = width + _advances[i];
			// Never inside a cluster (a ligature, an emoji sequence, a letter and its marks).
			if (wraps && next > maxWidth + 0.01f && !IsSpace(c) && i > start && IsClusterStart(i))
			{
				// Break at the last opportunity, else mid-word; spaces at the break hang off the end of the line.
				var end = !characterWrap && lastBreak > start ? lastBreak : i;
				var contentEnd = end;
				while (contentEnd > start && IsSpace(_text[contentEnd - 1]))
					contentEnd--;
				while (end < _text.Length && IsSpace(_text[end]))
					end++;
				return (end, contentEnd, false);
			}

			width = next;
			if (CanBreakAfter(i) && IsClusterStart(i + 1))
				lastBreak = i + 1;
		}
		return (_text.Length, _text.Length, false);
	}

	int TrimTrailing(int start, int end)
	{
		while (end > start && (IsSpace(_text[end - 1]) || IsLineBreak(_text[end - 1])))
			end--;
		return end;
	}

	int SnapToCluster(int index, int min)
	{
		while (index > min && index < _text.Length && !_clusterStart[index])
			index--;
		return index;
	}

	/// <summary>Builds the line holding <paramref name="start"/>..<paramref name="contentEnd"/>, its runs in visual order.</summary>
	TextLine BuildLine(int start, int end, int contentEnd)
	{
		var line = new TextLine { Start = start, End = end, ContentEnd = contentEnd, IsRightToLeft = (ParagraphLevelAt(start) & 1) == 1 };

		// Logical segments: one style (so one font) and one level each, cut only where a cluster starts. A segment
		// can span several shaping items (words).
		var segments = new List<(int From, int To)>();
		var from = start;
		while (from < contentEnd)
		{
			var to = from + 1;
			while (to < contentEnd && (!_clusterStart[to] || (_piece[to] == _piece[from] && _levels[to] == _levels[from])))
				to++;
			segments.Add((from, to));
			from = to;
		}

		var levels = segments.Select(s => _levels[s.From]).ToArray();
		var x = 0f;
		foreach (var k in Bidi.VisualOrder(levels))
		{
			var run = BuildRun(segments[k].From, segments[k].To, x);
			line.Runs.Add(run);
			x += run.Width;
		}
		line.Width = x;
		return line;
	}

	GlyphRun BuildRun(int from, int to, float x)
	{
		var piece = _piece[from];
		var (_, style) = _pieces[piece];
		var font = _fonts[_pieces[piece].Font].Font;
		var rtl = (_levels[from] & 1) == 1;

		var width = 0f;
		for (var i = from; i < to; i++)
			width += _advances[i];
		var offsets = new float[to - from + 1];
		var pen = rtl ? width : 0;
		offsets[0] = pen;
		for (var i = from; i < to; i++)
		{
			pen += rtl ? -_advances[i] : _advances[i];
			offsets[i - from + 1] = pen;
		}

		if (_items[_item[from]].Shaped is null)
			return new GlyphRun(_text[from..to], from, font, style, x, width, offsets, rtl, [], [], _items[_item[from]].Raster ? _rasters : null) { RasterLengths = _rasterLengths };

		// The glyphs whose clusters start in this run, in visual order (items right to left in a right-to-left run),
		// with character spacing per grapheme.
		var size = font.Size;
		var glyphs = new List<ushort>();
		var positions = new List<RenderPoint>();
		var penX = 0f;
		var firstItem = _item[from];
		var lastItem = _item[to - 1];
		var itemOrder = Enumerable.Range(firstItem, lastItem - firstItem + 1);
		foreach (var item in (rtl ? itemOrder.Reverse() : itemOrder).Select(i => _items[i]).Where(i => i.Shaped is not null))
		{
			var shaped = item.Shaped!;
			var previousCluster = -1;
			var count = shaped.Glyphs.Length;
			for (var g = 0; g < count; g++)
			{
				var cluster = item.Start + shaped.Clusters[g];
				if (cluster >= from && cluster < to)
				{
					if (rtl && cluster != previousCluster)
						penX += ClusterSpacing(cluster, item.End);
					glyphs.Add(shaped.Glyphs[g]);
					positions.Add(new RenderPoint(penX + shaped.OffsetX[g] * size, -shaped.OffsetY[g] * size));
					penX += shaped.Advances[g] * size;
					var lastOfCluster = g + 1 >= count || item.Start + shaped.Clusters[g + 1] != cluster;
					if (!rtl && lastOfCluster)
						penX += ClusterSpacing(cluster, item.End);
					previousCluster = cluster;
				}
			}
		}
		return new GlyphRun(_text[from..to], from, font, style, x, width, offsets, rtl, glyphs.ToArray(), positions.ToArray());
	}

	float ClusterSpacing(int clusterStart, int itemEnd)
	{
		var spacing = 0f;
		var i = clusterStart;
		do
		{
			if (_graphemeStart[i])
				spacing += _pieces[_piece[i]].Style.CharacterSpacing;
			i++;
		}
		while (i < itemEnd && !_clusterStart[i]);
		return spacing;
	}

	TextLine Truncate(int start, int end, float maxWidth)
	{
		var ellipsisPiece = start < _text.Length ? _piece[Math.Min(start, _text.Length - 1)] : -1;
		var ellipsis = EllipsisRun(ellipsisPiece);
		var available = Math.Max(0, maxWidth - ellipsis.Width);
		var rtl = (ParagraphLevelAt(start) & 1) == 1;

		switch (_options.LineBreakMode)
		{
			case LineBreakMode.HeadTruncation:
			{
				var from = end;
				var width = 0f;
				while (from > start && width + _advances[from - 1] <= available)
					width += _advances[--from];
				while (from < end && !IsClusterStart(from))
					from++;
				return Join(start, end, null, ellipsis, BuildLine(from, end, end), rtl);
			}
			case LineBreakMode.MiddleTruncation:
			{
				var half = available / 2;
				var left = start;
				var width = 0f;
				while (left < end && width + _advances[left] <= half)
					width += _advances[left++];
				left = SnapToCluster(left, start);
				width = Sum(start, left);
				var right = end;
				var rightWidth = 0f;
				while (right > left && rightWidth + _advances[right - 1] <= available - width)
					rightWidth += _advances[--right];
				while (right < end && !IsClusterStart(right))
					right++;
				return Join(start, end, BuildLine(start, left, left), ellipsis, BuildLine(right, end, end), rtl);
			}
			default:
			{
				var to = start;
				var width = 0f;
				while (to < end && width + _advances[to] <= available)
					width += _advances[to++];
				to = SnapToCluster(to, start);
				while (to > start && IsSpace(_text[to - 1]))
					to--;
				return Join(start, end, BuildLine(start, to, to), ellipsis, null, rtl);
			}
		}
	}

	float Sum(int from, int to)
	{
		var width = 0f;
		for (var i = from; i < to; i++)
			width += _advances[i];
		return width;
	}

	/// <summary>A line of <paramref name="head"/>, the ellipsis and <paramref name="tail"/> in paragraph order, laid out visually.</summary>
	static TextLine Join(int start, int end, TextLine? head, GlyphRun ellipsis, TextLine? tail, bool rtl)
	{
		var line = new TextLine { Start = start, End = end, ContentEnd = end, IsRightToLeft = rtl };
		IEnumerable<GlyphRun> headRuns = head?.Runs ?? [];
		IEnumerable<GlyphRun> tailRuns = tail?.Runs ?? [];
		// In a right-to-left paragraph the visual order is the reverse: tail, ellipsis, head.
		var ordered = rtl
			? tailRuns.Append(ellipsis).Concat(headRuns)
			: headRuns.Append(ellipsis).Concat(tailRuns);
		var x = 0f;
		foreach (var run in ordered)
		{
			run.X = x;
			line.Runs.Add(run);
			x += run.Width;
		}
		line.Width = x;
		return line;
	}

	GlyphRun EllipsisRun(int piece)
	{
		var (typeface, font, style) = piece >= 0
			? (_fonts[_pieces[piece].Font].Typeface, _fonts[_pieces[piece].Font].Font, _pieces[piece].Style)
			: DefaultFont();
		var shaped = TextShaper.Shape(typeface, Ellipsis, 0, Ellipsis.Length, false, Script.Common, ImpellerFonts.Tracking(typeface, font.Size));
		var positions = new RenderPoint[shaped.Glyphs.Length];
		var pen = 0f;
		for (var g = 0; g < positions.Length; g++)
		{
			positions[g] = new RenderPoint(pen + shaped.OffsetX[g] * font.Size, -shaped.OffsetY[g] * font.Size);
			pen += shaped.Advances[g] * font.Size;
		}
		// No glyph for it at all: measure it as shaped text.
		if (shaped.Glyphs.Length == 0 || shaped.Glyphs.All(g => g == 0))
			pen = font.MeasureText(Ellipsis);
		return new GlyphRun(Ellipsis, 0, font, style, 0, pen, [0], false, shaped.Glyphs, positions) { IsEllipsis = true };
	}

	(Typeface Typeface, TextFont Font, TextStyle Style) DefaultFont()
	{
		var typeface = ImpellerFonts.ForSize(ImpellerFonts.Resolve(_defaultStyle.FontFamily, _defaultStyle.FontWeight, _defaultStyle.Italic), _defaultStyle.FontSize);
		return (typeface, CreateFont(typeface, _defaultStyle), _defaultStyle);
	}

	void ApplyMetrics(TextLine line, float top)
	{
		float ascent = 0, descent = 0, leading = 0;
		IEnumerable<TextFont> fonts = line.Runs.Count > 0
			? line.Runs.Select(r => r.Font)
			: [_pieces.Count > 0 ? FontOf(_piece.Length > 0 ? _piece[Math.Min(line.Start, _piece.Length - 1)] : 0) : DefaultFont().Font];
		foreach (var font in fonts)
		{
			font.GetFontMetrics(out var m);
			ascent = Math.Max(ascent, -m.Ascent);
			descent = Math.Max(descent, m.Descent);
			leading = Math.Max(leading, m.Leading);
		}
		// Host-drawn graphemes (color emoji) are as tall as the font the host drew them with: lines holding them grow
		// as they would with that font in the line.
		foreach (var glyph in line.Runs.Where(r => r.Rasters is not null).SelectMany(r => r.Rasters!.Values))
		{
			ascent = Math.Max(ascent, glyph.Ascent);
			descent = Math.Max(descent, glyph.Image.Height / glyph.Scale - glyph.Ascent);
		}

		var natural = ascent + descent + leading;
		var height = _options.LineHeight > 0 ? natural * _options.LineHeight : natural;
		line.Top = top;
		line.Height = height;
		// The font's leading is split above and below; a LineHeight's extra space goes above the text on Apple
		// platforms (UIKit's lineHeightMultiple), else half above and half below.
		var extra = height - natural;
		var above = ImpellerFonts.ExtraLineHeightAbove ? extra : extra / 2;
		line.Baseline = top + above + leading / 2 + ascent;
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	/// <summary>Where line <paramref name="line"/> starts horizontally in a box <paramref name="boxWidth"/> wide.</summary>
	public float LineOffset(TextLine line, float boxWidth)
	{
		if (!float.IsFinite(boxWidth))
			return 0;
		var alignment = _options.Alignment;
		if (_options.IsRightToLeft)
		{
			alignment = alignment switch
			{
				TextAlignment.Start => TextAlignment.End,
				TextAlignment.End => TextAlignment.Start,
				_ => alignment,
			};
		}
		return alignment switch
		{
			TextAlignment.Center => (boxWidth - line.Width) / 2,
			TextAlignment.End => boxWidth - line.Width,
			_ => 0,
		};
	}

	/// <summary>Draws the text with its top-left at (<paramref name="x"/>, <paramref name="y"/>), aligned in a box <paramref name="boxWidth"/> wide.</summary>
	public void Draw(ImpellerCanvas canvas, float x, float y, float boxWidth, float opacity = 1)
		=> Draw(canvas, x, y, boxWidth, null, opacity);

	/// <summary>
	/// Draws the text in <paramref name="color"/> instead of its styles' colors (state colors: selected, pressed). Color
	/// glyphs (emoji) keep their own colors, which tinting a layer with a color filter would flatten.
	/// </summary>
	public void Draw(ImpellerCanvas canvas, float x, float y, float boxWidth, RenderColor? color, float opacity = 1)
	{
		var paint = new RenderPaint { IsAntialias = true };
		foreach (var line in _lines)
		{
			var lineX = x + LineOffset(line, boxWidth);
			foreach (var run in line.Runs)
			{
				var runX = lineX + run.X;
				var runColor = (color ?? run.Style.Color).WithOpacity(opacity);

				if (run.Style.BackgroundColor is { } background)
				{
					paint.Color = background.WithOpacity(opacity);
					canvas.DrawRect(runX, y + line.Top, run.Width, line.Height, paint);
				}

				paint.Color = runColor;
				DrawRun(canvas, run, runX, y + line.Baseline, paint);

				if (run.Style.Decorations != TextDecorations.None)
				{
					run.Font.GetFontMetrics(out var m);
					var thickness = Math.Max(1f, m.UnderlineThickness ?? run.Font.Size / 14f);
					paint.StrokeWidth = thickness;
					if (run.Style.Decorations.HasFlag(TextDecorations.Underline))
					{
						var uy = y + line.Baseline + (m.UnderlinePosition ?? run.Font.Size / 10f);
						canvas.DrawLine(runX, uy, runX + run.Width, uy, paint);
					}
					if (run.Style.Decorations.HasFlag(TextDecorations.Strikethrough))
					{
						var sy = y + line.Baseline + (m.StrikeoutPosition ?? -run.Font.Size * 0.3f);
						canvas.DrawLine(runX, sy, runX + run.Width, sy, paint);
					}
				}
			}
		}
	}

	static void DrawRun(ImpellerCanvas canvas, GlyphRun run, float x, float baseline, RenderPaint paint)
	{
		if (run.Rasters is { } rasters)
		{
			DrawRasterRun(canvas, run, rasters, x, baseline, paint);
			return;
		}
		if (run.Native is { } native)
			canvas.DrawGlyphRun(native, x, baseline, paint);
	}

	static void DrawRasterRun(ImpellerCanvas canvas, GlyphRun run, IReadOnlyDictionary<int, ImpellerRasterGlyph> rasters, float x, float baseline, RenderPaint paint)
	{
		var imagePaint = new RenderPaint { IsAntialias = true, Color = RenderColors.Black.WithAlpha(paint.Color.Alpha) };
		var sampling = new RenderSamplingOptions(RenderFilterMode.Linear, RenderMipmapMode.Linear);
		foreach (var (offset, glyph) in Enumerable.Range(0, run.Text.Length)
			.Select(i => (Offset: i, Found: rasters.TryGetValue(run.Start + i, out var g) ? g : null))
			.Where(e => e.Found is not null)
			.Select(e => (e.Offset, e.Found!)))
		{
			// A picture of a whole word starts at its leftmost caret position (its right edge in a right-to-left run).
			var length = run.RasterLengths is { } lengths && lengths.TryGetValue(run.Start + offset, out var covered) ? covered : 1;
			var last = Math.Min(offset + length, run.Offsets.Length - 1);
			var left = x + Math.Min(run.Offsets[offset], run.Offsets[last]);
			var width = glyph.Image.Width / glyph.Scale;
			var height = glyph.Image.Height / glyph.Scale;
			var top = baseline - glyph.Ascent;
			canvas.DrawImage(glyph.Image, new RenderRect(left, top, left + width, top + height), sampling, imagePaint);
		}
	}

	// ── Caret and hit testing ───────────────────────────────────────────────

	/// <summary>The line holding caret position <paramref name="index"/>.</summary>
	public int LineIndexOf(int index)
	{
		for (var n = 0; n < _lines.Count; n++)
		{
			var line = _lines[n];
			if (index < line.End || n == _lines.Count - 1)
				return n;
			// A caret at the very end of a soft-wrapped line belongs to the next line.
		}
		return Math.Max(0, _lines.Count - 1);
	}

	/// <summary>X of caret position <paramref name="index"/> within its line, relative to the line's start.</summary>
	public float CaretX(int index) => CaretXInLine(index, LineIndexOf(index));

	/// <summary>
	/// X of caret position <paramref name="index"/> on line <paramref name="lineIndex"/>, relative to the line's start.
	/// Where two runs of different direction meet, one logical position has two visual places; the caret goes after
	/// the character before it when that character runs in the paragraph's direction, else before the character after it.
	/// </summary>
	public float CaretXInLine(int index, int lineIndex)
	{
		var line = _lines[Math.Clamp(lineIndex, 0, _lines.Count - 1)];
		GlyphRun? before = null, after = null;
		foreach (var run in line.Runs.Where(r => !r.IsEllipsis))
		{
			if (index - 1 >= run.Start && index - 1 < run.End)
				before = run;
			if (index >= run.Start && index < run.End)
				after = run;
		}

		if (before is not null && (before.IsRightToLeft == line.IsRightToLeft || after is null))
			return before.X + before.Offsets[index - before.Start];
		if (after is not null)
			return after.X + after.Offsets[index - after.Start];
		var atStart = index <= line.Start;
		return atStart == line.IsRightToLeft ? line.Width : 0;
	}

	/// <summary>The caret rectangle for <paramref name="index"/>, in layout coordinates, in a box <paramref name="boxWidth"/> wide.</summary>
	public Rect CaretBounds(int index, float boxWidth)
	{
		index = Math.Clamp(index, 0, _text.Length);
		var line = _lines[LineIndexOf(index)];
		var x = LineOffset(line, boxWidth) + CaretX(index);
		return new Rect(x, line.Top, 1, line.Height);
	}

	/// <summary>Every caret position on a line (its grapheme boundaries) with its x, sorted left to right.</summary>
	List<(float X, int Index)> Stops(int lineIndex)
	{
		var line = _lines[lineIndex];
		if (line.Stops is { } cached)
			return cached;
		var stops = new List<(float X, int Index)>();
		for (var index = line.Start; index <= line.ContentEnd; index++)
		{
			if (IsGraphemeBoundary(index))
				stops.Add((CaretXInLine(index, lineIndex), index));
		}
		stops.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Index.CompareTo(b.Index));
		line.Stops = stops;
		return stops;
	}

	/// <summary>The caret position nearest to a point in layout coordinates.</summary>
	public int IndexAt(Point point, float boxWidth)
	{
		if (_lines.Count == 0)
			return 0;
		var lineIndex = _lines.FindIndex(l => point.Y < l.Top + l.Height);
		if (lineIndex < 0)
			lineIndex = _lines.Count - 1;
		var line = _lines[lineIndex];
		var x = (float)point.X - LineOffset(line, boxWidth);
		var stops = Stops(lineIndex);
		if (stops.Count == 0)
			return line.Start;
		var best = stops[0];
		foreach (var stop in stops.Where(s => Math.Abs(s.X - x) < Math.Abs(best.X - x)))
			best = stop;
		return best.Index;
	}

	/// <summary>
	/// The caret position one grapheme to the left (<paramref name="direction"/> -1) or right (+1) of
	/// <paramref name="index"/> as drawn: visual movement, as AppKit's moveLeft:/moveRight: and browsers do, so the
	/// caret walks across a right-to-left run in the direction of the arrow. Past a line's edge it continues on the
	/// line before or after (by the paragraph's direction).
	/// </summary>
	public int MoveVisually(int index, int direction)
	{
		var lineIndex = LineIndexOf(index);
		var stops = Stops(lineIndex);
		var at = stops.FindIndex(s => s.Index == index);
		if (at < 0)
			at = stops.FindIndex(s => s.Index >= index);
		var target = at + Math.Sign(direction);
		if (at >= 0 && target >= 0 && target < stops.Count)
			return stops[target].Index;

		// Off the edge: forward in the paragraph's direction goes to the next line, backward to the previous one.
		var forward = (direction > 0) != _lines[lineIndex].IsRightToLeft;
		var otherLine = lineIndex + (forward ? 1 : -1);
		if (otherLine < 0 || otherLine >= _lines.Count)
			return index;
		var other = Stops(otherLine);
		if (other.Count == 0)
			return _lines[otherLine].Start;
		// Entering the next line at its start, or the previous one at its end, as drawn.
		return direction > 0 ? other[0].Index : other[^1].Index;
	}

	/// <summary>
	/// The highlight rectangles for a selection <paramref name="start"/>..<paramref name="end"/>, in layout
	/// coordinates: one per run piece, so a selection across a direction change can be discontiguous.
	/// </summary>
	public IEnumerable<Rect> SelectionRects(int start, int end, float boxWidth)
	{
		for (var n = 0; n < _lines.Count; n++)
		{
			var line = _lines[n];
			var offset = LineOffset(line, boxWidth);
			var pieces = new List<(float Left, float Right)>();
			foreach (var run in line.Runs.Where(r => !r.IsEllipsis && Math.Max(start, r.Start) < Math.Min(end, r.End)))
			{
				var a = run.Offsets[Math.Max(start, run.Start) - run.Start];
				var b = run.Offsets[Math.Min(end, run.End) - run.Start];
				pieces.Add((run.X + Math.Min(a, b), run.X + Math.Max(a, b)));
			}
			// A selected line break shows as a little extra width at the line's end.
			if (end > line.ContentEnd && start <= line.ContentEnd && line.End > line.ContentEnd && n < _lines.Count - 1)
				pieces.Add(line.IsRightToLeft ? (-4, 0) : (line.Width, line.Width + 4));

			pieces.Sort((p, q) => p.Left.CompareTo(q.Left));
			var merged = new List<(float Left, float Right)>();
			foreach (var piece in pieces)
			{
				if (merged.Count > 0 && piece.Left <= merged[^1].Right + 0.5f)
					merged[^1] = (merged[^1].Left, Math.Max(merged[^1].Right, piece.Right));
				else
					merged.Add(piece);
			}
			foreach (var (left, right) in merged)
				yield return new Rect(offset + left, line.Top, Math.Max(1, right - left), line.Height);
		}
	}
}

internal static class CharExtensions
{
	public static int ConvertToUtf32Safe(string element)
	{
		if (element.Length == 0)
			return 0;
		return char.IsHighSurrogate(element[0]) && element.Length > 1 && char.IsLowSurrogate(element[1])
			? char.ConvertToUtf32(element[0], element[1])
			: element[0];
	}
}
