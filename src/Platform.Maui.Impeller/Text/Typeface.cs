using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using HarfBuzzSharp;
using Microsoft.Maui.Platform.Impeller.Interop;
using HbFont = HarfBuzzSharp.Font;

namespace Microsoft.Maui.Platform.Impeller;

public enum TypefaceSlant
{
	Upright,
	Italic,
	Oblique,
}

/// <summary>A variation axis of a variable font ('wght', 'opsz', ...), in the font's design units.</summary>
public readonly record struct TypefaceAxis(uint Tag, float Min, float Default, float Max);

/// <summary>A position on one variation axis.</summary>
public readonly record struct TypefaceCoordinate(uint Axis, float Value);

/// <summary>Font-wide vertical metrics at a size, as Skia reports them: ascent negative (above the baseline), descent positive.</summary>
public struct FontMetrics
{
	public float Ascent;
	public float Descent;
	public float Leading;
	public float CapHeight;
	public float XHeight;
	public float? UnderlinePosition;
	public float? UnderlineThickness;
	public float? StrikeoutPosition;
	public float? StrikeoutThickness;
}

/// <summary>
/// One face of a font file, managed: the bytes stay in native memory for the life of the app, and HarfBuzz reads the
/// tables, coverage, metrics and variation axes from them. The renderer's native typeface is made from the same
/// bytes (<see cref="NativeTypeface"/>). A variable font's instances (<see cref="Clone"/>) share the bytes.
/// </summary>
public sealed unsafe class Typeface
{
	static int s_nextId;

	readonly FontData _data;
	readonly TypefaceCoordinate[] _position;
	readonly Face _face;
	readonly HbFont _font;
	ImpellerFontFace _native;

	Typeface(FontData data, TypefaceCoordinate[] position)
	{
		Id = Interlocked.Increment(ref s_nextId);
		_data = data;
		_position = position;
		_face = data.Face;
		_font = new HbFont(_face);
		_font.SetFunctionsOpenType();
		UnitsPerEm = _face.UnitsPerEm > 0 ? _face.UnitsPerEm : 1000;
		_font.SetScale(UnitsPerEm, UnitsPerEm);
		if (position.Length > 0)
			_font.SetVariations(position.Select(c => new Variation { Tag = c.Axis, Value = c.Value }).ToArray());

		var os2 = GetTableData(Tags.OS2);
		var weight = os2.Length >= 6 ? BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(4)) : 400;
		var width = os2.Length >= 8 ? BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(6)) : 5;
		var selection = os2.Length >= 64 ? BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(62)) : 0;
		var wght = position.FirstOrDefault(c => c.Axis == Tags.Wght);
		FontWeight = wght.Axis == Tags.Wght ? (int)Math.Round(wght.Value) : weight;
		FontWidth = width;
		// A variable font's italic instance (Roboto's ital axis at 1) is italic, though its OS/2 table describes the default.
		var ital = position.FirstOrDefault(c => c.Axis == Tags.Ital);
		var italicInstance = ital.Axis == Tags.Ital && ital.Value >= 0.5f;
		FontSlant = (selection & 1) != 0 || italicInstance ? TypefaceSlant.Italic : (selection & (1 << 9)) != 0 ? TypefaceSlant.Oblique : TypefaceSlant.Upright;
		var maxp = GetTableData(Tags.Maxp);
		GlyphCount = maxp.Length >= 6 ? BinaryPrimitives.ReadUInt16BigEndian(maxp.AsSpan(4)) : _face.GlyphCount;
		FamilyName = ReadFamilyName(GetTableData(Tags.Name)) ?? "";
	}

	/// <summary>Unique per instance (a variation clone is its own typeface).</summary>
	public int Id { get; }

	public string FamilyName { get; }

	public int FontWeight { get; }

	public int FontWidth { get; }

	public TypefaceSlant FontSlant { get; }

	public int GlyphCount { get; }

	public int UnitsPerEm { get; }

	/// <summary>The face within its file (a .ttc collection holds several).</summary>
	public int FaceIndex => _data.Index;

	/// <summary>The whole font file, in native memory that lives as long as the app.</summary>
	public ReadOnlySpan<byte> Data => new(_data.Pointer, _data.Length);

	/// <summary>The HarfBuzz font at this instance's variations, scaled to font units.</summary>
	public HbFont HarfBuzzFont => _font;

	public Face HarfBuzzFace => _face;

	/// <summary>Loads a font file's face, or null when the bytes aren't a font HarfBuzz can read.</summary>
	public static Typeface? FromData(byte[] data, int index = 0) => FromData(data.AsSpan(), index);

	public static Typeface? FromData(ReadOnlySpan<byte> data, int index = 0)
	{
		if (data.Length < 12)
			return null;
		// A collection (.ttc): its one face becomes a font file of its own. Impeller's typefaces read single fonts only,
		// and a face of a large collection (PingFang, Apple SD Gothic) is a fraction of the file.
		if (IsCollection(data))
		{
			var face = ExtractFace(data, index);
			if (face is null)
				return null;
			data = face;
			index = 0;
		}
		var fontData = FontData.Create(data, index);
		if (fontData is null)
			return null;
		var typeface = new Typeface(fontData, []);
		return typeface.GlyphCount > 0 ? typeface : null;
	}

	static bool IsCollection(ReadOnlySpan<byte> data) => data.Length >= 12 && data[0] == 't' && data[1] == 't' && data[2] == 'c' && data[3] == 'f';

	/// <summary>
	/// One face of a font collection as a standalone font file: its table directory with each table copied after it
	/// (4-byte aligned, offsets rewritten). Null when the index or the tables are out of range.
	/// </summary>
	internal static byte[]? ExtractFace(ReadOnlySpan<byte> collection, int index)
	{
		var count = BinaryPrimitives.ReadInt32BigEndian(collection[8..]);
		if (index < 0 || index >= count || 12 + count * 4 > collection.Length)
			return null;
		var faceOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(collection[(12 + index * 4)..]);
		if (faceOffset + 12 > collection.Length)
			return null;
		var tableCount = BinaryPrimitives.ReadUInt16BigEndian(collection[(faceOffset + 4)..]);
		var directoryLength = 12 + tableCount * 16;
		if (faceOffset + directoryLength > collection.Length)
			return null;

		var tables = new (uint Tag, uint Checksum, int Offset, int Length)[tableCount];
		var size = directoryLength;
		for (var i = 0; i < tableCount; i++)
		{
			var record = collection[(faceOffset + 12 + i * 16)..];
			var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
			var length = (int)BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
			if (offset < 0 || length < 0 || offset + (long)length > collection.Length)
				return null;
			tables[i] = (BinaryPrimitives.ReadUInt32BigEndian(record), BinaryPrimitives.ReadUInt32BigEndian(record[4..]), offset, length);
			size += (length + 3) & ~3;
		}

		var font = new byte[size];
		// The face's own header (sfnt version, table count, search fields), then the rewritten records.
		collection.Slice(faceOffset, 12).CopyTo(font);
		var position = directoryLength;
		for (var i = 0; i < tableCount; i++)
		{
			var (tag, checksum, offset, length) = tables[i];
			var record = font.AsSpan(12 + i * 16);
			BinaryPrimitives.WriteUInt32BigEndian(record, tag);
			BinaryPrimitives.WriteUInt32BigEndian(record[4..], checksum);
			BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)position);
			BinaryPrimitives.WriteUInt32BigEndian(record[12..], (uint)length);
			collection.Slice(offset, length).CopyTo(font.AsSpan(position));
			position += (length + 3) & ~3;
		}
		return font;
	}

	public static Typeface? FromStream(Stream stream)
	{
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return FromData(memory.GetBuffer().AsSpan(0, (int)memory.Length));
	}

	/// <summary>
	/// A font file's face, read in place from the file mapped into memory (<see cref="MappedFontFiles"/>); a face of a
	/// collection (.ttc) is copied out. Falls back to reading the file where it can't be mapped.
	/// </summary>
	public static Typeface? FromFile(string path, int index = 0)
	{
		if (!File.Exists(path))
			return null;
		if (!MappedFontFiles.TryMap(path, out var pointer, out var length))
			return FromData(File.ReadAllBytes(path), index);
		var data = new ReadOnlySpan<byte>((void*)pointer, length);
		if (data.Length < 12 || IsCollection(data))
			return FromData(data, index);
		var fontData = FontData.Wrap((byte*)pointer, length, index);
		if (fontData is null)
			return null;
		var typeface = new Typeface(fontData, []);
		return typeface.GlyphCount > 0 ? typeface : null;
	}

	/// <summary>A font file's bytes in place (mapped), or empty when it can't be mapped.</summary>
	internal static ReadOnlySpan<byte> MapFile(string path)
		=> MappedFontFiles.TryMap(path, out var pointer, out var length) ? new ReadOnlySpan<byte>((void*)pointer, length) : default;

	/// <summary>
	/// Whether the renderer draws a variable font's instances (the pinned native build takes variation coordinates:
	/// ImpellerFontFaceCreateInstanceNew). When off, instances aren't made (<see cref="Clone"/> returns the typeface):
	/// text shapes and draws at the default instance, and a missing weight is synthesized.
	/// </summary>
	public static bool RendererSupportsVariations { get; set; } = true;

	/// <summary>
	/// The instance at <paramref name="position"/> (other axes keep this instance's values), sharing the bytes; this
	/// typeface itself unless <see cref="RendererSupportsVariations"/>.
	/// </summary>
	public Typeface Clone(IEnumerable<TypefaceCoordinate> position)
	{
		if (!RendererSupportsVariations)
			return this;
		var merged = _position.ToDictionary(c => c.Axis, c => c.Value);
		foreach (var coordinate in position)
			merged[coordinate.Axis] = coordinate.Value;
		return new Typeface(_data, merged.Select(kv => new TypefaceCoordinate(kv.Key, kv.Value)).ToArray());
	}

	/// <summary>This instance's variation coordinates (empty for the default instance).</summary>
	public IReadOnlyList<TypefaceCoordinate> VariationDesignPosition => _position;

	/// <summary>The variation axes of a variable font (empty otherwise).</summary>
	public IReadOnlyList<TypefaceAxis> VariationDesignParameters => _data.Axes;

	public int VariationDesignParameterCount => _data.Axes.Length;

	/// <summary>The glyph for a code point, or 0 when the face has none.</summary>
	public ushort GetGlyph(int codepoint) => _font.TryGetNominalGlyph((uint)codepoint, out var glyph) ? (ushort)glyph : (ushort)0;

	public bool ContainsGlyph(int codepoint) => GetGlyph(codepoint) != 0;

	public int GetTableSize(uint tag)
	{
		using var blob = _face.ReferenceTable(tag);
		return blob.Length;
	}

	/// <summary>A copy of a table's bytes (empty when the face has no such table).</summary>
	public byte[] GetTableData(uint tag)
	{
		using var blob = _face.ReferenceTable(tag);
		return blob.Length == 0 ? [] : blob.AsSpan().ToArray();
	}

	/// <summary>Vertical metrics at <paramref name="size"/>.</summary>
	public FontMetrics GetMetrics(float size)
	{
		if (PlatformUnitMetrics is { } unit)
		{
			return new FontMetrics
			{
				Ascent = unit.Ascent * size,
				Descent = unit.Descent * size,
				Leading = unit.Leading * size,
				CapHeight = unit.CapHeight * size,
				XHeight = unit.XHeight * size,
				UnderlinePosition = unit.UnderlinePosition * size,
				UnderlineThickness = unit.UnderlineThickness * size,
				StrikeoutPosition = unit.StrikeoutPosition * size,
				StrikeoutThickness = unit.StrikeoutThickness * size,
			};
		}
		var m = _data.Metrics;
		var scale = size / UnitsPerEm;
		return new FontMetrics
		{
			Ascent = -m.Ascender * scale,
			Descent = -m.Descender * scale,
			Leading = m.LineGap * scale,
			CapHeight = m.CapHeight * scale,
			XHeight = m.XHeight * scale,
			UnderlinePosition = m.HasUnderline ? -m.UnderlinePosition * scale : null,
			UnderlineThickness = m.HasUnderline ? m.UnderlineThickness * scale : null,
			StrikeoutPosition = m.HasStrikeout ? -m.StrikeoutPosition * scale : null,
			StrikeoutThickness = m.HasStrikeout ? m.StrikeoutThickness * scale : null,
		};
	}

	bool _unitMetricsResolved;
	FontMetrics? _unitMetrics;

	/// <summary>The platform's metrics per unit of size (<see cref="IImpellerFontProvider.GetUnitMetrics"/>), asked once.</summary>
	FontMetrics? PlatformUnitMetrics
	{
		get
		{
			if (_unitMetricsResolved)
				return _unitMetrics;
			_unitMetrics = ImpellerFonts.Provider?.GetUnitMetrics(this);
			_unitMetricsResolved = true;
			return _unitMetrics;
		}
	}

	/// <summary>Whether the renderer can draw this typeface (Impeller loads it); text falls back past it otherwise.</summary>
	public bool IsDrawable => !NativeTypeface.IsNull;

	/// <summary>
	/// The renderer's font face for these bytes (at this typeface's variation instance), made on first use.
	/// </summary>
	public ImpellerFontFace NativeTypeface
	{
		get
		{
			if (!_native.IsNull || _nativeFailed)
				return _native;
			lock (_data)
			{
				if (_native.IsNull && !_nativeFailed)
				{
					_native = _position.Length == 0 ? DefaultInstance() : VariationInstance();
					_nativeFailed = _native.IsNull;
				}
			}
			return _native;
		}
	}

	ImpellerFontFace _nativeVariation;
	bool _nativeFailed;

	/// <summary>The default instance, shared by every typeface over the same bytes.</summary>
	ImpellerFontFace DefaultInstance()
	{
		if (_data.Native.IsNull && !_data.NativeFailed)
		{
			var mapping = new ImpellerMapping { data = _data.Pointer, length = (ulong)_data.Length };
			// The bytes live in native memory as long as the typeface data (which owns this face too): no release callback.
			_data.Native = ImpellerApi.ImpellerFontFaceCreateWithContentsNew(&mapping, 0, (uint)_data.Index);
			if (_data.Native.IsNull)
			{
				// Drawn as nothing rather than crashing: text measures and lays out, its glyphs are skipped.
				_data.NativeFailed = true;
				Console.Error.WriteLine($"[maui-impeller] Impeller can't load the font '{FamilyName}' (face {_data.Index}, {_data.Length} bytes): its text isn't drawn.");
			}
		}
		return _data.Native;
	}

	/// <summary>This instance's own typeface at its variation coordinates (falls back to the default instance).</summary>
	ImpellerFontFace VariationInstance()
	{
		var variations = stackalloc ImpellerFontVariation[_position.Length];
		for (var i = 0; i < _position.Length; i++)
			variations[i] = new ImpellerFontVariation { axis_tag = _position[i].Axis, value = _position[i].Value };
		var face = DefaultInstance();
		if (face.IsNull)
			return face;
		_nativeVariation = ImpellerApi.ImpellerFontFaceCreateInstanceNew(face, variations, (uint)_position.Length);
		return _nativeVariation.IsNull ? face : _nativeVariation;
	}

	~Typeface()
	{
		if (!_nativeVariation.IsNull)
			ImpellerApi.ImpellerFontFaceRelease(_nativeVariation);
	}

	public override string ToString() => $"{FamilyName} {FontWeight}{(FontSlant != TypefaceSlant.Upright ? " italic" : "")}";

	static string? ReadFamilyName(byte[] name)
	{
		if (name.Length < 6)
			return null;
		var span = name.AsSpan();
		var count = BinaryPrimitives.ReadUInt16BigEndian(span[2..]);
		var stringOffset = BinaryPrimitives.ReadUInt16BigEndian(span[4..]);
		string? family = null;
		string? typographic = null;
		for (var i = 0; i < count; i++)
		{
			var record = 6 + i * 12;
			if (record + 12 > name.Length)
				break;
			var platform = BinaryPrimitives.ReadUInt16BigEndian(span[record..]);
			var encoding = BinaryPrimitives.ReadUInt16BigEndian(span[(record + 2)..]);
			var language = BinaryPrimitives.ReadUInt16BigEndian(span[(record + 4)..]);
			var nameId = BinaryPrimitives.ReadUInt16BigEndian(span[(record + 6)..]);
			var length = BinaryPrimitives.ReadUInt16BigEndian(span[(record + 8)..]);
			var offset = BinaryPrimitives.ReadUInt16BigEndian(span[(record + 10)..]);
			var start = stringOffset + offset;
			var wanted = nameId is 1 or 16;
			var english = platform == 3 ? language == 0x409 : platform == 1 ? language == 0 : platform == 0;
			if (wanted && english && start + length <= name.Length)
			{
				var bytes = span.Slice(start, length);
				var text = platform == 1 ? Encoding.Latin1.GetString(bytes) : Encoding.BigEndianUnicode.GetString(bytes);
				_ = encoding;
				if (nameId == 16)
					typographic ??= text;
				else
					family ??= text;
			}
		}
		return typographic ?? family;
	}

	/// <summary>The shared bytes, HarfBuzz face and font-wide data of one face of a file.</summary>
	sealed class FontData
	{
		public byte* Pointer;
		public int Length;
		public int Index;
		public required Face Face;
		public TypefaceAxis[] Axes = [];
		public VerticalMetrics Metrics;
		public ImpellerFontFace Native;
		public bool NativeFailed;

		public static FontData? Create(ReadOnlySpan<byte> bytes, int index)
		{
			// Native memory for the life of the app: HarfBuzz and the renderer both read it in place.
			var pointer = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
			bytes.CopyTo(new Span<byte>(pointer, bytes.Length));
			var data = Wrap(pointer, bytes.Length, index);
			if (data is null)
				NativeMemory.Free(pointer);
			return data;
		}

		/// <summary>Bytes that live as long as the app (copied for it, or a mapped file), read in place.</summary>
		public static FontData? Wrap(byte* pointer, int length, int index)
		{
			var blob = new Blob((nint)pointer, length, MemoryMode.ReadOnly);
			blob.MakeImmutable();
			var face = new Face(blob, index);
			if (face.GlyphCount <= 0)
			{
				face.Dispose();
				blob.Dispose();
				return null;
			}
			face.MakeImmutable();
			var data = new FontData { Pointer = pointer, Length = length, Index = index, Face = face };
			data.Axes = ReadAxes(face);
			data.Metrics = VerticalMetrics.Read(face);
			return data;
		}

		static TypefaceAxis[] ReadAxes(Face face)
		{
			using var blob = face.ReferenceTable(Tags.Fvar);
			var fvar = blob.AsSpan();
			if (fvar.Length < 16)
				return [];
			var axesOffset = BinaryPrimitives.ReadUInt16BigEndian(fvar[4..]);
			var axisCount = BinaryPrimitives.ReadUInt16BigEndian(fvar[8..]);
			var axisSize = BinaryPrimitives.ReadUInt16BigEndian(fvar[10..]);
			var axes = new List<TypefaceAxis>(axisCount);
			for (var i = 0; i < axisCount; i++)
			{
				var o = axesOffset + i * axisSize;
				if (o + 20 > fvar.Length)
					break;
				axes.Add(new TypefaceAxis(
					BinaryPrimitives.ReadUInt32BigEndian(fvar[o..]),
					Fixed(fvar[(o + 4)..]),
					Fixed(fvar[(o + 8)..]),
					Fixed(fvar[(o + 12)..])));
			}
			return axes.ToArray();

			static float Fixed(ReadOnlySpan<byte> s) => BinaryPrimitives.ReadInt32BigEndian(s) / 65536f;
		}
	}

	/// <summary>Font-wide vertical metrics in font units (y up), chosen as Skia's FreeType backend does.</summary>
	struct VerticalMetrics
	{
		public float Ascender, Descender, LineGap, CapHeight, XHeight;
		public float UnderlinePosition, UnderlineThickness, StrikeoutPosition, StrikeoutThickness;
		public bool HasUnderline, HasStrikeout;

		public static VerticalMetrics Read(Face face)
		{
			var m = new VerticalMetrics();
			using var hheaBlob = face.ReferenceTable(Tags.Hhea);
			using var os2Blob = face.ReferenceTable(Tags.OS2);
			using var postBlob = face.ReferenceTable(Tags.Post);
			var hhea = hheaBlob.AsSpan();
			var os2 = os2Blob.AsSpan();
			var post = postBlob.AsSpan();

			float hAsc = 0, hDesc = 0, hGap = 0;
			if (hhea.Length >= 10)
			{
				hAsc = BinaryPrimitives.ReadInt16BigEndian(hhea[4..]);
				hDesc = BinaryPrimitives.ReadInt16BigEndian(hhea[6..]);
				hGap = BinaryPrimitives.ReadInt16BigEndian(hhea[8..]);
			}
			float tAsc = 0, tDesc = 0, tGap = 0, winAsc = 0, winDesc = 0;
			var useTypo = false;
			if (os2.Length >= 78)
			{
				useTypo = (BinaryPrimitives.ReadUInt16BigEndian(os2[62..]) & (1 << 7)) != 0;
				tAsc = BinaryPrimitives.ReadInt16BigEndian(os2[68..]);
				tDesc = BinaryPrimitives.ReadInt16BigEndian(os2[70..]);
				tGap = BinaryPrimitives.ReadInt16BigEndian(os2[72..]);
				winAsc = BinaryPrimitives.ReadUInt16BigEndian(os2[74..]);
				winDesc = BinaryPrimitives.ReadUInt16BigEndian(os2[76..]);
				m.StrikeoutThickness = BinaryPrimitives.ReadInt16BigEndian(os2[26..]);
				m.StrikeoutPosition = BinaryPrimitives.ReadInt16BigEndian(os2[28..]);
				m.HasStrikeout = m.StrikeoutThickness > 0;
			}
			if (os2.Length >= 90)
			{
				m.XHeight = BinaryPrimitives.ReadInt16BigEndian(os2[86..]);
				m.CapHeight = BinaryPrimitives.ReadInt16BigEndian(os2[88..]);
			}

			if (useTypo && (tAsc != 0 || tDesc != 0))
				(m.Ascender, m.Descender, m.LineGap) = (tAsc, tDesc, tGap);
			else if (hAsc != 0 || hDesc != 0)
				(m.Ascender, m.Descender, m.LineGap) = (hAsc, hDesc, hGap);
			else if (tAsc != 0 || tDesc != 0)
				(m.Ascender, m.Descender, m.LineGap) = (tAsc, tDesc, tGap);
			else
				(m.Ascender, m.Descender, m.LineGap) = (winAsc, -winDesc, 0);

			if (post.Length >= 12)
			{
				m.UnderlinePosition = BinaryPrimitives.ReadInt16BigEndian(post[8..]);
				m.UnderlineThickness = BinaryPrimitives.ReadInt16BigEndian(post[10..]);
				m.HasUnderline = m.UnderlineThickness > 0;
			}
			return m;
		}
	}

	static class Tags
	{
		public const uint OS2 = 0x4F532F32; // 'OS/2'
		public const uint Hhea = 0x68686561; // 'hhea'
		public const uint Post = 0x706F7374; // 'post'
		public const uint Maxp = 0x6D617870; // 'maxp'
		public const uint Name = 0x6E616D65; // 'name'
		public const uint Fvar = 0x66766172; // 'fvar'
		public const uint Wght = 0x77676874; // 'wght'
		public const uint Ital = 0x6974616c; // 'ital'
	}
}

/// <summary>A typeface at a size with synthetic styling: what a run of text draws with (the counterpart of a Skia font).</summary>
public sealed class TextFont
{
	public TextFont(Typeface typeface, float size)
	{
		Typeface = typeface;
		Size = size;
	}

	public Typeface Typeface { get; }

	public float Size { get; set; }

	/// <summary>Synthetic bold (a family with no bold face).</summary>
	public bool Embolden { get; set; }

	/// <summary>Synthetic oblique: negative leans right.</summary>
	public float SkewX { get; set; }

	public FontMetrics GetFontMetrics() => Typeface.GetMetrics(Size);

	public void GetFontMetrics(out FontMetrics metrics) => metrics = Typeface.GetMetrics(Size);

	/// <summary>One line of text shaped with this font alone (no fallback, no bidi): glyphs, their origins from the start of the baseline, and the advance.</summary>
	public (ushort[] Glyphs, RenderPoint[] Positions, float Advance) ShapeLine(string text)
	{
		if (text.Length == 0)
			return ([], [], 0);
		var shaped = Text.TextShaper.Shape(Typeface, text, 0, text.Length, false, Text.TextShaper.ScriptOf(char.ConvertToUtf32(text, 0)));
		var positions = new RenderPoint[shaped.Glyphs.Length];
		var pen = 0f;
		for (var i = 0; i < positions.Length; i++)
		{
			positions[i] = new RenderPoint(pen + shaped.OffsetX[i] * Size, -shaped.OffsetY[i] * Size);
			pen += shaped.Advances[i] * Size;
		}
		return (shaped.Glyphs, positions, pen);
	}

	/// <summary>The shaped advance of <paramref name="text"/> at this size.</summary>
	public float MeasureText(string text)
	{
		if (text.Length == 0)
			return 0;
		var shaped = Text.TextShaper.Shape(Typeface, text, 0, text.Length, false, Text.TextShaper.ScriptOf(char.ConvertToUtf32(text, 0)));
		var width = 0f;
		foreach (var advance in shaped.Advances)
			width += advance;
		return width * Size;
	}
}
