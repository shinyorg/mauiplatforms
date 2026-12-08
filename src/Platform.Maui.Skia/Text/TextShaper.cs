using System.Runtime.InteropServices;
using HarfBuzzSharp;
using SkiaSharp;
using HbBuffer = HarfBuzzSharp.Buffer;
using HbFont = HarfBuzzSharp.Font;

namespace Microsoft.Maui.Platform.Skia.Text;

/// <summary>
/// One shaped piece of text: glyphs in visual order (HarfBuzz reverses right-to-left runs), the UTF-16 index each
/// glyph's cluster starts at (relative to the piece), and advances and offsets in ems (multiply by the font size).
/// Unhinted, so one result serves every size of the typeface.
/// </summary>
public sealed class ShapedText
{
	internal ShapedText(ushort[] glyphs, int[] clusters, float[] advances, float[] offsetX, float[] offsetY)
	{
		Glyphs = glyphs;
		Clusters = clusters;
		Advances = advances;
		OffsetX = offsetX;
		OffsetY = offsetY;
	}

	public ushort[] Glyphs { get; }
	public int[] Clusters { get; }
	public float[] Advances { get; }
	public float[] OffsetX { get; }
	public float[] OffsetY { get; }
}

/// <summary>
/// Shapes text with HarfBuzz (ligatures, kerning, contextual forms: Arabic joining, Indic and Thai clusters, emoji
/// ZWJ sequences, mirrored brackets in right-to-left runs). Results are cached by typeface, direction, script and
/// text: layouts shape word by word, so a cache hit is the common case and editing reshapes one word.
/// The HarfBuzz face reads the typeface's tables through Skia (only the tables shaping needs), so system fonts
/// aren't copied whole.
/// </summary>
public static class TextShaper
{
	const int MaxCachedPerKey = 4096;
	static readonly object Gate = new();
	static readonly Dictionary<SKTypeface, (Face Face, HbFont Font, int UnitsPerEm)> Fonts = new();
	static readonly Dictionary<(SKTypeface Typeface, bool Rtl, uint Script, float Tracking), Dictionary<string, ShapedText>> Cache = new();
	static HbBuffer? _buffer;

	/// <summary>
	/// Shapes <paramref name="length"/> characters of <paramref name="text"/> from <paramref name="start"/>.
	/// <paramref name="tracking"/> (in ems) is added to every glyph's advance: the font's own size-specific tracking
	/// (<see cref="SkiaFonts.Tracking"/>), as CoreText applies it.
	/// </summary>
	public static ShapedText Shape(SKTypeface typeface, string text, int start, int length, bool rightToLeft, Script script, float tracking = 0)
	{
		var piece = text.AsSpan(start, length);
		lock (Gate)
		{
			var key = (typeface, rightToLeft, (uint)script, tracking);
			if (!Cache.TryGetValue(key, out var words))
			{
				words = new Dictionary<string, ShapedText>();
				Cache[key] = words;
			}
			var lookup = words.GetAlternateLookup<ReadOnlySpan<char>>();
			if (lookup.TryGetValue(piece, out var cached))
				return cached;

			var shaped = ShapeUncached(typeface, piece, rightToLeft, script, tracking);
			if (words.Count >= MaxCachedPerKey)
				words.Clear();
			words[piece.ToString()] = shaped;
			return shaped;
		}
	}

	/// <summary>Drops cached shaping (fonts changed).</summary>
	public static void Clear()
	{
		lock (Gate)
			Cache.Clear();
	}

	static ShapedText ShapeUncached(SKTypeface typeface, ReadOnlySpan<char> text, bool rightToLeft, Script script, float tracking)
	{
		var (_, font, unitsPerEm) = FontFor(typeface);
		var buffer = _buffer ??= new HbBuffer();
		buffer.ClearContents();
		buffer.AddUtf16(text);
		buffer.Direction = rightToLeft ? Direction.RightToLeft : Direction.LeftToRight;
		buffer.Script = script;
		buffer.GuessSegmentProperties();
		font.Shape(buffer);

		var infos = buffer.GetGlyphInfoSpan();
		var positions = buffer.GetGlyphPositionSpan();
		var count = infos.Length;
		var glyphs = new ushort[count];
		var clusters = new int[count];
		var advances = new float[count];
		var offsetX = new float[count];
		var offsetY = new float[count];
		var scale = 1f / unitsPerEm;
		for (var i = 0; i < count; i++)
		{
			glyphs[i] = (ushort)infos[i].Codepoint;
			clusters[i] = (int)infos[i].Cluster;
			advances[i] = positions[i].XAdvance * scale + tracking;
			offsetX[i] = positions[i].XOffset * scale;
			offsetY[i] = positions[i].YOffset * scale;
		}
		return new ShapedText(glyphs, clusters, advances, offsetX, offsetY);
	}

	static (Face Face, HbFont Font, int UnitsPerEm) FontFor(SKTypeface typeface)
	{
		if (Fonts.TryGetValue(typeface, out var cached))
			return cached;
		var face = new Face((_, tag) => Table(typeface, tag));
		var unitsPerEm = typeface.UnitsPerEm > 0 ? typeface.UnitsPerEm : 1000;
		face.UnitsPerEm = unitsPerEm;
		face.MakeImmutable();
		var font = new HbFont(face);
		font.SetFunctionsOpenType();
		// Font units: positions come back unscaled, as precise as the font is.
		font.SetScale(unitsPerEm, unitsPerEm);
		// A variable font shapes at the typeface's instance (its weight, its optical size: SkiaFonts.ForSize), not at
		// the font's default one: San Francisco's default optical size is its Display cut, narrower than its Text cut.
		var position = typeface.VariationDesignPosition;
		if (position.Length > 0)
			font.SetVariations(position.Select(c => new Variation { Tag = c.Axis, Value = c.Value }).ToArray());
		var entry = (face, font, unitsPerEm);
		Fonts[typeface] = entry;
		return entry;
	}

	static Blob? Table(SKTypeface typeface, Tag tag)
	{
		var size = typeface.GetTableSize(tag);
		if (size <= 0)
			return null;
		var data = Marshal.AllocHGlobal(size);
		if (!typeface.TryGetTableData(tag, 0, size, data))
		{
			Marshal.FreeHGlobal(data);
			return null;
		}
		var blob = new Blob(data, size, MemoryMode.ReadOnly, () => Marshal.FreeHGlobal(data));
		blob.MakeImmutable();
		return blob;
	}

	/// <summary>The Unicode script of a code point (Common and Inherited for characters any script uses).</summary>
	public static Script ScriptOf(int codepoint)
	{
		if (codepoint < 0x80)
			return codepoint is >= 'A' and <= 'Z' or >= 'a' and <= 'z' ? Script.Latin : Script.Common;
		return UnicodeFunctions.Default.GetScript(codepoint);
	}
}
