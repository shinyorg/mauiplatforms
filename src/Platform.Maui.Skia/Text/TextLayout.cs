using System.Globalization;
using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Text;

/// <summary>How a run of text looks.</summary>
public sealed record TextStyle
{
	public string? FontFamily { get; init; }
	public float FontSize { get; init; } = 14;
	public int FontWeight { get; init; } = 400;
	public bool Italic { get; init; }
	public SKColor Color { get; init; } = SKColors.Black;
	public TextDecorations Decorations { get; init; }
	/// <summary>Extra space after each character, in device-independent units.</summary>
	public float CharacterSpacing { get; init; }
	public SKColor? BackgroundColor { get; init; }

	public static TextStyle From(Font font, SKColor color, double characterSpacing = 0, TextDecorations decorations = TextDecorations.None) => new()
	{
		FontFamily = font.Family,
		FontSize = (float)(font.Size > 0 && double.IsFinite(font.Size) ? font.Size : SkiaTheme.Current.FontSize),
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
	public bool IsRightToLeft { get; init; }
}

/// <summary>A run of characters drawn with one font and style, on one line.</summary>
public sealed class GlyphRun
{
	internal GlyphRun(string text, int start, SKFont font, TextStyle style, float x, float[] offsets, IReadOnlyDictionary<int, SkiaRasterGlyph>? rasters = null)
	{
		Text = text;
		Start = start;
		Font = font;
		Style = style;
		X = x;
		Offsets = offsets;
		Rasters = rasters;
	}

	/// <summary>For a run of host-drawn graphemes (emoji the fonts lack): the image of each, by index in the whole text.</summary>
	public IReadOnlyDictionary<int, SkiaRasterGlyph>? Rasters { get; }

	public string Text { get; }
	/// <summary>Index of the first character in the whole text.</summary>
	public int Start { get; }
	public int End => Start + Text.Length;
	public SKFont Font { get; }
	public TextStyle Style { get; }
	/// <summary>Left edge relative to the line's start.</summary>
	public float X { get; internal set; }
	/// <summary>Caret positions before each character and after the last, relative to <see cref="X"/>.</summary>
	public float[] Offsets { get; }
	public float Width => Offsets[^1];
}

public sealed class TextLine
{
	public List<GlyphRun> Runs { get; } = new();
	public float Top { get; internal set; }
	public float Height { get; internal set; }
	public float Baseline { get; internal set; }
	public float Width { get; internal set; }
	/// <summary>Range of the whole text on this line, including a trailing line break or spaces.</summary>
	public int Start { get; internal set; }
	public int End { get; internal set; }
}

/// <summary>
/// Lays out styled text for drawing and editing: font fallback per character, word or character wrapping,
/// MaxLines, head/middle/tail truncation, alignment and line height; and maps between caret indexes and points.
/// Characters are placed by their advances (no shaping yet: ligatures and complex scripts are a HarfBuzz step to
/// come), with bidirectional text drawn in logical order.
/// </summary>
public sealed class TextLayout
{
	const string Ellipsis = "…";
	readonly List<TextLine> _lines = new();
	readonly string _text;
	readonly TextSpan[] _spans;
	readonly TextLayoutOptions _options;
	readonly TextStyle _defaultStyle;

	// Per UTF-16 character: advance (second half of a surrogate pair is 0), piece index, break-after flag.
	float[] _advances = [];
	int[] _piece = [];
	readonly List<(SKFont Font, TextStyle Style)> _pieces = new();
	readonly HashSet<int> _rasterPieces = new();
	readonly Dictionary<int, SkiaRasterGlyph> _rasters = new();

	public TextLayout(string? text, TextStyle style, TextLayoutOptions options)
		: this([new TextSpan(text ?? "", style)], options, style)
	{
	}

	public TextLayout(IReadOnlyList<TextSpan> spans, TextLayoutOptions options, TextStyle? defaultStyle = null)
	{
		_spans = spans.ToArray();
		_options = options;
		_defaultStyle = defaultStyle ?? _spans.FirstOrDefault()?.Style ?? new TextStyle();
		_text = string.Concat(_spans.Select(s => s.Text));
		Measure();
		BreakLines();
	}

	public string Text => _text;

	public IReadOnlyList<TextLine> Lines => _lines;

	public TextLayoutOptions Options => _options;

	/// <summary>The laid-out size: the widest line, and the height of all lines.</summary>
	public Size Size { get; private set; }

	/// <summary>True when lines were cut by MaxLines or truncated.</summary>
	public bool IsTruncated { get; private set; }

	// ── Measuring ───────────────────────────────────────────────────────────

	void Measure()
	{
		_advances = new float[_text.Length];
		_piece = new int[_text.Length];
		var fonts = new Dictionary<(SKTypeface, float, TextStyle), int>();
		var index = 0;
		foreach (var span in _spans)
		{
			var style = span.Style;
			var primary = SkiaFonts.Resolve(style.FontFamily, style.FontWeight, style.Italic);
			var elements = StringInfo.GetTextElementEnumerator(span.Text);
			while (elements.MoveNext())
			{
				var element = (string)elements.Current;
				var codepoint = CharExtensions.ConvertToUtf32Safe(element);
				var covered = codepoint < 0x20 || primary.ContainsGlyph(codepoint);
				var fallback = covered ? null : SkiaFonts.ResolveCharacter(codepoint, style.FontWeight, style.Italic);
				// Nothing loaded can draw it (emoji in the browser): the host draws it, if it can.
				var raster = covered || fallback is not null ? null : SkiaFonts.Rasterize(element, style);
				var typeface = fallback ?? primary;
				var key = (typeface, style.FontSize, style);
				int piece;
				if (raster is not null)
				{
					piece = RasterPiece(primary, style);
					_rasters[index] = raster;
				}
				else if (!fonts.TryGetValue(key, out piece))
				{
					piece = _pieces.Count;
					fonts[key] = piece;
					_pieces.Add((CreateFont(typeface, style), style));
				}

				var font = _pieces[piece].Font;
				var advance = element is "\n" or "\r\n" or "\r" ? 0
					: _rasters.TryGetValue(index, out var rasterGlyph) ? rasterGlyph.Advance + style.CharacterSpacing
					: font.MeasureText(element) + style.CharacterSpacing;
				for (var i = 0; i < element.Length; i++)
				{
					_advances[index + i] = i == 0 ? advance : 0;
					_piece[index + i] = piece;
				}
				index += element.Length;
			}
		}
	}

	readonly Dictionary<TextStyle, int> _rasterPieceByStyle = new();

	int RasterPiece(SKTypeface primary, TextStyle style)
	{
		if (_rasterPieceByStyle.TryGetValue(style, out var piece))
			return piece;
		piece = _pieces.Count;
		_pieces.Add((CreateFont(primary, style), style));
		_rasterPieces.Add(piece);
		_rasterPieceByStyle[style] = piece;
		return piece;
	}

	static SKFont CreateFont(SKTypeface typeface, TextStyle style)
	{
		var font = new SKFont(typeface, style.FontSize)
		{
			Subpixel = true,
			Edging = SKFontEdging.Antialias,
			Hinting = SKFontHinting.Slight,
			LinearMetrics = true,
		};
		// Synthesize what the typeface lacks.
		if (style.FontWeight >= 600 && typeface.FontWeight < 600)
			font.Embolden = true;
		if (style.Italic && typeface.FontSlant == SKFontStyleSlant.Upright)
			font.SkewX = -0.2f;
		return font;
	}

	bool Wraps => _options.LineBreakMode is LineBreakMode.WordWrap or LineBreakMode.CharacterWrap
		|| (_options.MaxLines > 1 && _options.LineBreakMode is LineBreakMode.TailTruncation or LineBreakMode.HeadTruncation or LineBreakMode.MiddleTruncation);

	int MaxLines => _options.MaxLines > 0 ? _options.MaxLines
		: _options.LineBreakMode is LineBreakMode.HeadTruncation or LineBreakMode.MiddleTruncation or LineBreakMode.TailTruncation ? 1
		: int.MaxValue;

	static bool IsSpace(char c) => c is ' ' or '\t' or '　';

	static bool IsLineBreak(char c) => c is '\n' or '\r';

	// CJK ideographs, kana and Hangul may break between any two characters.
	static bool IsIdeographic(char c) => c is >= '⺀' and <= '鿿' or >= '가' and <= '힯' or >= '豈' and <= '﫿' or >= '＀' and <= '￯';

	bool CanBreakAfter(int i)
	{
		var c = _text[i];
		if (IsSpace(c) || c == '-' || c == '‐' || c == '/' || IsIdeographic(c))
			return true;
		return i + 1 < _text.Length && IsIdeographic(_text[i + 1]);
	}

	// ── Line breaking ───────────────────────────────────────────────────────

	void BreakLines()
	{
		var maxWidth = _options.MaxWidth > 0 ? _options.MaxWidth : float.PositiveInfinity;
		var wraps = Wraps && float.IsFinite(maxWidth);
		var characterWrap = _options.LineBreakMode == LineBreakMode.CharacterWrap;
		var ranges = new List<(int Start, int End, int ContentEnd)>();

		var lineStart = 0;
		var done = false;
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
			if (wraps && next > maxWidth + 0.01f && !IsSpace(c) && i > start)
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
			if (CanBreakAfter(i))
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

	TextLine BuildLine(int start, int end, int contentEnd)
	{
		var line = new TextLine { Start = start, End = end };
		var x = 0f;
		var runStart = start;
		while (runStart < contentEnd)
		{
			var piece = _piece[runStart];
			var runEnd = runStart;
			while (runEnd < contentEnd && _piece[runEnd] == piece)
				runEnd++;
			var offsets = new float[runEnd - runStart + 1];
			for (var k = runStart; k < runEnd; k++)
				offsets[k - runStart + 1] = offsets[k - runStart] + _advances[k];
			var (font, style) = _pieces[piece];
			line.Runs.Add(new GlyphRun(_text[runStart..runEnd], runStart, font, style, x, offsets, _rasterPieces.Contains(piece) ? _rasters : null));
			x += offsets[^1];
			runStart = runEnd;
		}
		line.Width = x;
		return line;
	}

	TextLine Truncate(int start, int end, float maxWidth)
	{
		var ellipsisStyle = start < _text.Length ? _pieces[_piece[Math.Min(start, _text.Length - 1)]] : (CreateFont(SkiaFonts.Resolve(_defaultStyle.FontFamily, _defaultStyle.FontWeight, _defaultStyle.Italic), _defaultStyle), _defaultStyle);
		var ellipsisWidth = ellipsisStyle.Item1.MeasureText(Ellipsis);
		var available = Math.Max(0, maxWidth - ellipsisWidth);

		switch (_options.LineBreakMode)
		{
			case LineBreakMode.HeadTruncation:
			{
				var from = end;
				var width = 0f;
				while (from > start && width + _advances[from - 1] <= available)
					width += _advances[--from];
				var line = BuildLine(from, end, end);
				return Prepend(line, ellipsisStyle, ellipsisWidth, start);
			}
			case LineBreakMode.MiddleTruncation:
			{
				var half = available / 2;
				var left = start;
				var width = 0f;
				while (left < end && width + _advances[left] <= half)
					width += _advances[left++];
				var right = end;
				var rightWidth = 0f;
				while (right > left && rightWidth + _advances[right - 1] <= available - width)
					rightWidth += _advances[--right];
				var head = BuildLine(start, left, left);
				var tail = BuildLine(right, end, end);
				AppendEllipsis(head, ellipsisStyle, ellipsisWidth, left);
				foreach (var run in tail.Runs)
				{
					run.X += head.Width;
					head.Runs.Add(run);
				}
				head.Width += tail.Width;
				head.End = end;
				return head;
			}
			default:
			{
				var to = start;
				var width = 0f;
				while (to < end && width + _advances[to] <= available)
					width += _advances[to++];
				while (to > start && IsSpace(_text[to - 1]))
					to--;
				var line = BuildLine(start, to, to);
				AppendEllipsis(line, ellipsisStyle, ellipsisWidth, to);
				line.End = end;
				return line;
			}
		}
	}

	static void AppendEllipsis(TextLine line, (SKFont Font, TextStyle Style) style, float width, int at)
	{
		line.Runs.Add(new GlyphRun(Ellipsis, at, style.Font, style.Style, line.Width, [0, width]) { });
		line.Width += width;
	}

	static TextLine Prepend(TextLine line, (SKFont Font, TextStyle Style) style, float width, int start)
	{
		foreach (var run in line.Runs)
			run.X += width;
		line.Runs.Insert(0, new GlyphRun(Ellipsis, start, style.Font, style.Style, 0, [0, width]));
		line.Width += width;
		line.Start = start;
		return line;
	}

	void ApplyMetrics(TextLine line, float top)
	{
		float ascent = 0, descent = 0, leading = 0;
		IEnumerable<SKFont> fonts = line.Runs.Count > 0
			? line.Runs.Select(r => r.Font)
			: [_pieces.Count > 0 ? _pieces[_piece.Length > 0 ? _piece[Math.Min(line.Start, _piece.Length - 1)] : 0].Font : CreateFont(SkiaFonts.Resolve(_defaultStyle.FontFamily, _defaultStyle.FontWeight, _defaultStyle.Italic), _defaultStyle)];
		foreach (var font in fonts)
		{
			font.GetFontMetrics(out var m);
			ascent = Math.Max(ascent, -m.Ascent);
			descent = Math.Max(descent, m.Descent);
			leading = Math.Max(leading, m.Leading);
		}

		var natural = ascent + descent + leading;
		var height = _options.LineHeight > 0 ? natural * _options.LineHeight : natural;
		line.Top = top;
		line.Height = height;
		line.Baseline = top + (height - (ascent + descent)) / 2 + ascent;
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
	public void Draw(SKCanvas canvas, float x, float y, float boxWidth, float opacity = 1)
	{
		using var paint = new SKPaint { IsAntialias = true };
		foreach (var line in _lines)
		{
			var lineX = x + LineOffset(line, boxWidth);
			foreach (var run in line.Runs)
			{
				var runX = lineX + run.X;
				var color = run.Style.Color.WithOpacity(opacity);

				if (run.Style.BackgroundColor is { } background)
				{
					paint.Color = background.WithOpacity(opacity);
					canvas.DrawRect(runX, y + line.Top, run.Width, line.Height, paint);
				}

				paint.Color = color;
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

	static void DrawRun(SKCanvas canvas, GlyphRun run, float x, float baseline, SKPaint paint)
	{
		if (run.Rasters is { } rasters)
		{
			DrawRasterRun(canvas, run, rasters, x, baseline, paint);
			return;
		}
		var glyphs = run.Font.GetGlyphs(run.Text);
		if (glyphs.Length == 0)
			return;
		// One glyph per code point: place each at its character's offset.
		var positions = new float[glyphs.Length];
		var g = 0;
		for (var i = 0; i < run.Text.Length && g < positions.Length; i++)
		{
			positions[g++] = run.Offsets[i];
			if (char.IsHighSurrogate(run.Text[i]))
				i++;
		}
		using var blob = SKTextBlob.CreateHorizontal(System.Runtime.InteropServices.MemoryMarshal.AsBytes(glyphs.AsSpan()), SKTextEncoding.GlyphId, run.Font, positions, 0);
		if (blob is not null)
			canvas.DrawText(blob, x, baseline, paint);
	}

	static void DrawRasterRun(SKCanvas canvas, GlyphRun run, IReadOnlyDictionary<int, SkiaRasterGlyph> rasters, float x, float baseline, SKPaint paint)
	{
		using var imagePaint = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(paint.Color.Alpha) };
		var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
		foreach (var (offset, glyph) in Enumerable.Range(0, run.Text.Length)
			.Select(i => (Offset: i, Found: rasters.TryGetValue(run.Start + i, out var g) ? g : null))
			.Where(e => e.Found is not null)
			.Select(e => (e.Offset, e.Found!)))
		{
			var left = x + run.Offsets[offset];
			var width = glyph.Image.Width / glyph.Scale;
			var height = glyph.Image.Height / glyph.Scale;
			var top = baseline - glyph.Ascent;
			canvas.DrawImage(glyph.Image, new SKRect(left, top, left + width, top + height), sampling, imagePaint);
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
	public float CaretX(int index)
	{
		var line = _lines[LineIndexOf(index)];
		foreach (var run in line.Runs)
		{
			if (index >= run.Start && index <= run.End)
				return run.X + run.Offsets[Math.Clamp(index - run.Start, 0, run.Offsets.Length - 1)];
		}
		return index <= line.Start ? 0 : line.Width;
	}

	/// <summary>X of caret position <paramref name="index"/> on line <paramref name="lineIndex"/>, relative to the line's start.</summary>
	public float CaretXInLine(int index, int lineIndex)
	{
		var line = _lines[Math.Clamp(lineIndex, 0, _lines.Count - 1)];
		foreach (var run in line.Runs.Where(r => index >= r.Start && index <= r.End))
			return run.X + run.Offsets[Math.Clamp(index - run.Start, 0, run.Offsets.Length - 1)];
		return index <= line.Start ? 0 : line.Width;
	}

	/// <summary>The caret rectangle for <paramref name="index"/>, in layout coordinates, in a box <paramref name="boxWidth"/> wide.</summary>
	public Rect CaretBounds(int index, float boxWidth)
	{
		index = Math.Clamp(index, 0, _text.Length);
		var line = _lines[LineIndexOf(index)];
		var x = LineOffset(line, boxWidth) + CaretX(index);
		return new Rect(x, line.Top, 1, line.Height);
	}

	/// <summary>The caret position nearest to a point in layout coordinates.</summary>
	public int IndexAt(Point point, float boxWidth)
	{
		if (_lines.Count == 0)
			return 0;
		var line = _lines.FirstOrDefault(l => point.Y < l.Top + l.Height) ?? _lines[^1];
		var x = (float)point.X - LineOffset(line, boxWidth);
		if (line.Runs.Count == 0 || x <= 0)
			return line.Start;

		var hit = line.Runs.FirstOrDefault(r => x <= r.X + r.Width);
		return hit is not null ? NearestOffset(hit, x - hit.X) : line.Runs[^1].End;
	}

	static int NearestOffset(GlyphRun run, float x)
	{
		for (var i = 0; i < run.Offsets.Length - 1; i++)
		{
			var mid = (run.Offsets[i] + run.Offsets[i + 1]) / 2;
			if (x < mid && !char.IsLowSurrogate(run.Text[i]))
				return run.Start + i;
		}
		return run.End;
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
