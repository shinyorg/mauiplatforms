using CoreText;
using Foundation;

namespace Microsoft.Maui.Platform.Impeller.Apple;

/// <summary>
/// The system's fonts through CoreText (macOS and iOS): a family and style resolve to a font file, read as a
/// <see cref="Typeface"/> (the face of a collection found by PostScript name), and characters the chosen font lacks
/// come from CoreText's own fallback (CTFontCreateForString), so text falls back as it does in native apps.
/// </summary>
public sealed unsafe class AppleFontProvider : IImpellerFontProvider
{
	readonly object _gate = new();
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(string Path, string Instance), Typeface?> _files = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();

	/// <summary>The family name of the platform's UI font (San Francisco), for <see cref="ImpellerFonts.DefaultFamily"/>.</summary>
	public static string SystemFamilyName
	{
		get
		{
			using var font = SystemFont(400, false);
			return font.FamilyName ?? ".AppleSystemUIFont";
		}
	}

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		var key = (family ?? "", weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			Typeface? result;
			using (var font = family is null || IsSystemName(family) ? SystemFont(weight, italic) : FamilyFont(family, weight, italic))
				result = font is null ? null : Load(font);
			_families[key] = result;
			return result;
		}
	}

	public Typeface? MatchCharacter(int codepoint, int weight, bool italic)
	{
		var key = (codepoint, weight, italic);
		lock (_gate)
		{
			if (_characters.TryGetValue(key, out var cached))
				return cached;
			var text = char.ConvertFromUtf32(codepoint);
			using var baseFont = SystemFont(weight, italic);
			using var fallback = baseFont.ForString(text, new NSRange(0, text.Length));
			var result = fallback is null ? null : Load(fallback);
			if (result is not null && !result.ContainsGlyph(codepoint))
				result = null;
			_characters[key] = result;
			return result;
		}
	}

	/// <summary>
	/// CoreText's ascent, descent and leading for the typeface's bytes (what Skia's CoreText backend reported on Apple),
	/// so lines are as tall as in native apps and in the Skia backend.
	/// </summary>
	public FontMetrics? GetUnitMetrics(Typeface typeface)
	{
		const float size = 1000;
		// The typeface's bytes live as long as the app: CoreText reads them in place, not a copy.
		using var data = BytesNoCopy(typeface.Data);
		using var provider = new CoreGraphics.CGDataProvider(data);
		using var cgFont = CoreGraphics.CGFont.CreateFromProvider(provider);
		if (cgFont is null)
			return null;
		using var font = new CTFont(cgFont, size, null!);
		var underline = (float)font.UnderlinePosition;
		var thickness = (float)font.UnderlineThickness;
		return new FontMetrics
		{
			Ascent = -(float)font.AscentMetric / size,
			Descent = (float)font.DescentMetric / size,
			Leading = (float)font.LeadingMetric / size,
			CapHeight = (float)font.CapHeightMetric / size,
			XHeight = (float)font.XHeightMetric / size,
			UnderlinePosition = -underline / size,
			UnderlineThickness = thickness / size,
			StrikeoutPosition = -(float)font.XHeightMetric / 2 / size,
			StrikeoutThickness = thickness / size,
		};
	}

	static bool IsSystemName(string family)
		=> family.StartsWith(".AppleSystemUIFont", StringComparison.OrdinalIgnoreCase)
			|| family.StartsWith(".SF", StringComparison.OrdinalIgnoreCase)
			|| family.Equals("system-ui", StringComparison.OrdinalIgnoreCase);

	static CTFont SystemFont(int weight, bool italic)
	{
		var system = new CTFont(CTFontUIFontType.System, 12, null!);
		if (weight == 400 && !italic)
			return system;
		using var descriptor = system.GetFontDescriptor();
		using var styled = descriptor.WithAttributes(new CTFontDescriptorAttributes { Traits = Traits(weight, italic) });
		if (styled is null)
			return system;
		system.Dispose();
		return new CTFont(styled, 12);
	}

	static CTFont? FamilyFont(string family, int weight, bool italic)
	{
		var attributes = new CTFontDescriptorAttributes { FamilyName = family, Traits = Traits(weight, italic) };
		using var descriptor = new CTFontDescriptor(attributes);
		var font = new CTFont(descriptor, 12);
		// CoreText substitutes its default font for an unknown family: that's no match here.
		if (string.Equals(font.FamilyName, family, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(font.PostScriptName, family, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(font.FullName, family, StringComparison.OrdinalIgnoreCase))
			return font;
		font.Dispose();
		return null;
	}

	static CTFontTraits Traits(int weight, bool italic) => new()
	{
		Weight = weight switch
		{
			<= 100 => -0.8f,
			<= 200 => -0.6f,
			<= 300 => -0.4f,
			<= 400 => 0f,
			<= 500 => 0.23f,
			<= 600 => 0.3f,
			<= 700 => 0.4f,
			<= 800 => 0.56f,
			_ => 0.62f,
		},
		SymbolicTraits = italic ? CTFontSymbolicTraits.Italic : CTFontSymbolicTraits.None,
	};

	/// <summary>
	/// The font's file as a typeface. A variable font (San Francisco) comes back at its default instance: the
	/// renderer draws only that, so text shapes and draws alike and the backend synthesizes a missing bold.
	/// </summary>
	Typeface? Load(CTFont font)
	{
		// Apple Color Emoji (sbix bitmaps, 190 MB) is a font Impeller can't draw: emoji are rasterized by CoreText
		// instead (AppleGlyphRasterizer), and the file is never read.
		if (font.FamilyName?.Contains("Color Emoji", StringComparison.OrdinalIgnoreCase) == true)
			return null;
		using var descriptor = font.GetFontDescriptor();
		if (descriptor.GetAttribute(CTFontDescriptorAttributeKey.Url) is not NSUrl { Path: { } path })
			return null;
		var postScript = font.PostScriptName ?? "";
		var variations = Variations(font);
		var key = (path, postScript + string.Concat(variations.Select(v => $"|{v.Axis:x}={v.Value}")));
		if (_files.TryGetValue(key, out var cached))
			return cached;

		Typeface? result = null;
		if (File.Exists(path))
		{
			// Mapped and read in place; a collection's face (PingFang) is copied out of it.
			var mapped = Typeface.MapFile(path);
			if (mapped.IsEmpty)
			{
				var bytes = File.ReadAllBytes(path);
				result = FaceIndex(bytes, postScript) is { } index ? Typeface.FromData(bytes, index) : Typeface.FromData(bytes);
			}
			else
			{
				result = Typeface.FromFile(path, FaceIndex(mapped, postScript) ?? 0);
			}
		}
		// A variable font (San Francisco) at the instance CoreText chose: its weight and optical size, drawn for real.
		if (result is not null && variations.Count > 0)
			result = result.Clone(variations);
		_files[key] = result;
		return result;
	}

	/// <summary>The variation coordinates of a CoreText font instance (empty for a static font).</summary>
	static List<TypefaceCoordinate> Variations(CTFont font)
	{
		var result = new List<TypefaceCoordinate>();
		if (font.GetVariation()?.Dictionary is not { } dictionary)
			return result;
		foreach (var (axis, value) in dictionary)
		{
			if (axis is NSNumber tag && value is NSNumber position)
				result.Add(new TypefaceCoordinate(tag.UInt32Value, position.FloatValue));
		}
		return result;
	}

	/// <summary>The face of a collection (.ttc) whose PostScript name matches, or null for a single font.</summary>
	static int? FaceIndex(ReadOnlySpan<byte> bytes, string postScript)
	{
		// 'ttcf' header: a collection.
		if (bytes.Length < 12 || bytes[0] != 't' || bytes[1] != 't' || bytes[2] != 'c' || bytes[3] != 'f')
			return null;
		var count = bytes[8] << 24 | bytes[9] << 16 | bytes[10] << 8 | bytes[11];
		fixed (byte* data = bytes)
		{
			using var blob = new HarfBuzzSharp.Blob((nint)data, bytes.Length, HarfBuzzSharp.MemoryMode.ReadOnly);
			for (var i = 0; i < count; i++)
			{
				using var face = new HarfBuzzSharp.Face(blob, i);
				using var name = face.ReferenceTable(0x6E616D65);
				if (PostScriptName(name.AsSpan()) == postScript)
					return i;
			}
		}
		return 0;
	}

	static string? PostScriptName(ReadOnlySpan<byte> name)
	{
		if (name.Length < 6)
			return null;
		var count = name[2] << 8 | name[3];
		var storage = name[4] << 8 | name[5];
		for (var i = 0; i < count && 6 + i * 12 + 12 <= name.Length; i++)
		{
			var r = name.Slice(6 + i * 12, 12);
			var platform = r[0] << 8 | r[1];
			var nameId = r[6] << 8 | r[7];
			var length = r[8] << 8 | r[9];
			var offset = r[10] << 8 | r[11];
			var start = storage + offset;
			if (nameId == 6 && start + length <= name.Length)
			{
				var bytes = name.Slice(start, length);
				return platform == 1 ? System.Text.Encoding.Latin1.GetString(bytes) : System.Text.Encoding.BigEndianUnicode.GetString(bytes);
			}
		}
		return null;
	}

	static NSData BytesNoCopy(ReadOnlySpan<byte> bytes)
	{
		fixed (byte* pointer = bytes)
			return NSData.FromBytesNoCopy((nint)pointer, (nuint)bytes.Length, false);
	}
}
