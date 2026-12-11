using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// The system's fonts on Android. From Android 10 the NDK's font matcher (AFontMatcher, the matcher Minikin uses for
/// TextView) picks the file for a family, weight and slant, and the fallback font for a character in the user's
/// locales, with the variation axes of the instance it chose (variable Roboto): text resolves as native text does.
/// Older versions read /system/etc/fonts.xml: its families by name, and its fallback chain in order.
/// </summary>
public sealed partial class AndroidFontProvider : IImpellerFontProvider
{
	const string FontsXml = "/system/etc/fonts.xml";
	const string FontsDir = "/system/fonts";

	readonly object _gate = new();
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(string Path, int Index, string Axes), Typeface?> _files = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();
	readonly HashSet<string> _systemNames;
	readonly List<FontsXmlFamily> _xml;
	readonly string _locales;

	public AndroidFontProvider()
	{
		_xml = ReadFontsXml();
		_systemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"sans-serif", "serif", "monospace", "cursive", "fantasy", "system-ui", "serif-monospace", "casual", "sans-serif-smallcaps",
		};
		_systemNames.UnionWith(_xml.Select(f => f.Name).OfType<string>());
		_systemNames.UnionWith(Aliases(FontsXml).Select(a => a.Name));
		var locales = global::Android.OS.LocaleList.Default;
		_locales = locales is null ? "" : string.Join(",", Enumerable.Range(0, locales.Size()).Select(i => locales.Get(i)?.ToLanguageTag()).OfType<string>());
	}

	/// <summary>Whether the NDK's font matcher is there (Android 10 and later).</summary>
	static bool HasMatcher => OperatingSystem.IsAndroidVersionAtLeast(29);

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		family ??= "sans-serif";
		var key = (family, weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			Typeface? result = null;
			// A family the system doesn't have: Minikin would substitute sans-serif, which is no match here.
			if (_systemNames.Contains(family))
				result = HasMatcher ? Match(family, "a", AliasWeight(family) ?? weight, italic) : FromXml(family, weight, italic);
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
			var result = HasMatcher
				? Match("sans-serif", char.ConvertFromUtf32(codepoint), weight, italic)
				: FallbackFromXml(codepoint, weight, italic);
			if (result is not null && !result.ContainsGlyph(codepoint))
				result = null;
			_characters[key] = result;
			return result;
		}
	}

	// ── NDK font matcher (Android 10+) ──────────────────────────────────────

	unsafe Typeface? Match(string family, string text, int weight, bool italic)
	{
		var matcher = AFontMatcher_create();
		if (matcher == 0)
			return null;
		try
		{
			AFontMatcher_setStyle(matcher, (ushort)Math.Clamp(weight, 1, 1000), italic);
			if (_locales.Length > 0)
				AFontMatcher_setLocales(matcher, _locales);
			uint run;
			nint font;
			fixed (char* chars = text)
				font = AFontMatcher_match(matcher, family, (ushort*)chars, (uint)text.Length, &run);
			if (font == 0)
				return null;
			try
			{
				var path = Marshal.PtrToStringUTF8(AFont_getFontFilePath(font));
				if (path is null)
					return null;
				var axes = Enumerable.Range(0, (int)AFont_getAxisCount(font))
					.Select(i => new TypefaceCoordinate(AFont_getAxisTag(font, (uint)i), AFont_getAxisValue(font, (uint)i)))
					.ToList();
				return Load(path, (int)AFont_getCollectionIndex(font), axes, weight, italic);
			}
			finally
			{
				AFont_close(font);
			}
		}
		finally
		{
			AFontMatcher_destroy(matcher);
		}
	}

	const uint Wght = 0x77676874;
	const uint Ital = 0x6974616c;

	/// <summary>
	/// A font file (the face of a collection) as a typeface, at the variation instance asked for. Color emoji fonts are
	/// left out: they're drawn by the platform instead (<see cref="AndroidGlyphRasterizer"/>).
	/// </summary>
	/// <remarks>
	/// A variable font's wght and ital axes that <paramref name="axes"/> doesn't set are set from the style asked for,
	/// as Minikin sets them when it draws. Android 15 and later declare variable Roboto with
	/// <c>supportedAxes="wght,ital"</c> instead of a font per weight and style, and AFontMatcher hands back that one
	/// font as declared (weight 400, only its wdth axis): at its default instance every weight drew at 400, so medium
	/// text came out regular and bold was synthesized from regular, lighter than the real bold.
	/// </remarks>
	Typeface? Load(string path, int index, IReadOnlyList<TypefaceCoordinate> axes, int weight, bool italic)
	{
		if (Path.GetFileName(path).Contains("Emoji", StringComparison.OrdinalIgnoreCase))
			return null;
		var file = LoadFile(path, index);
		if (file is null)
			return null;
		var styled = file.VariationDesignParameters
			.Where(a => (a.Tag == Wght || a.Tag == Ital) && axes.All(c => c.Axis != a.Tag))
			.Select(a => new TypefaceCoordinate(a.Tag, Math.Clamp(a.Tag == Wght ? weight : italic ? 1 : 0, a.Min, a.Max)));
		var position = axes.Concat(styled).ToList();
		if (position.Count == 0)
			return file;
		var key = (path, index, string.Concat(position.Select(a => $"|{a.Axis:x}={a.Value}")));
		if (_files.TryGetValue(key, out var cached))
			return cached;
		var result = file.Clone(position);
		_files[key] = result;
		return result;
	}

	/// <summary>A font file's face at its default instance, read once: its variation instances share the bytes.</summary>
	Typeface? LoadFile(string path, int index)
	{
		var key = (path, index, "");
		if (_files.TryGetValue(key, out var cached))
			return cached;
		Typeface? result = null;
		try
		{
			if (File.Exists(path))
				result = Typeface.FromData(File.ReadAllBytes(path), index);
		}
		catch (IOException ex)
		{
			Console.Error.WriteLine($"[maui-impeller] Couldn't read the font {path}: {ex.Message}");
		}
		_files[key] = result;
		return result;
	}

	// ── fonts.xml (Android 8 and 9) ─────────────────────────────────────────

	sealed record FontsXmlFont(string File, int Weight, bool Italic, int Index, IReadOnlyList<TypefaceCoordinate> Axes);

	sealed record FontsXmlFamily(string? Name, string? Lang, IReadOnlyList<FontsXmlFont> Fonts);

	Typeface? FromXml(string family, int weight, bool italic)
	{
		var alias = Aliases(FontsXml).FirstOrDefault(a => a.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
		if (alias is not null)
		{
			family = alias.To;
			weight = alias.Weight ?? weight;
		}
		var match = _xml.FirstOrDefault(f => string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase));
		return match is null ? null : Best(match, weight, italic);
	}

	/// <summary>
	/// The weight an alias stands for (sans-serif-medium is sans-serif at 500). The matcher finds the alias's family but
	/// hands back its font as declared, so a variable font's weight comes from here (see <see cref="Load"/>).
	/// </summary>
	static int? AliasWeight(string family)
		=> Aliases(FontsXml).FirstOrDefault(a => a.Name.Equals(family, StringComparison.OrdinalIgnoreCase))?.Weight;

	Typeface? FallbackFromXml(int codepoint, int weight, bool italic)
		=> _xml.Where(f => f.Name is null)
			.Select(f => Best(f, weight, italic))
			.FirstOrDefault(t => t is not null && t.ContainsGlyph(codepoint));

	Typeface? Best(FontsXmlFamily family, int weight, bool italic)
	{
		var font = family.Fonts
			.OrderBy(f => f.Italic == italic ? 0 : 1)
			.ThenBy(f => Math.Abs(f.Weight - weight))
			.FirstOrDefault();
		return font is null ? null : Load(Path.Combine(FontsDir, font.File), font.Index, font.Axes, font.Weight, font.Italic);
	}

	static List<FontsXmlFamily> ReadFontsXml()
	{
		var result = new List<FontsXmlFamily>();
		if (!File.Exists(FontsXml))
			return result;
		var xml = File.ReadAllText(FontsXml);
		foreach (Match family in FamilyRegex().Matches(xml))
		{
			var attributes = family.Groups[1].Value;
			var fonts = FontRegex().Matches(family.Groups[2].Value)
				.Select(f =>
				{
					var fa = f.Groups[1].Value;
					var axes = AxisRegex().Matches(f.Groups[2].Value)
						.Select(a => new TypefaceCoordinate(Tag(a.Groups[1].Value), float.Parse(a.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)))
						.ToList();
					var file = TagText().Replace(f.Groups[2].Value, "").Trim();
					return new FontsXmlFont(file, int.TryParse(Attribute(fa, "weight"), out var w) ? w : 400,
						Attribute(fa, "style") == "italic", int.TryParse(Attribute(fa, "index"), out var i) ? i : 0, axes);
				})
				.Where(f => f.File.Length > 0)
				.ToList();
			result.Add(new FontsXmlFamily(Attribute(attributes, "name"), Attribute(attributes, "lang"), fonts));
		}
		return result;
	}

	sealed record FontsXmlAlias(string Name, string To, int? Weight);

	static List<FontsXmlAlias>? s_aliases;

	static List<FontsXmlAlias> Aliases(string file)
	{
		if (s_aliases is not null)
			return s_aliases;
		var xml = File.Exists(file) ? File.ReadAllText(file) : "";
		s_aliases = AliasRegex().Matches(xml)
			.Select(m => (Name: Attribute(m.Groups[1].Value, "name"), To: Attribute(m.Groups[1].Value, "to"), Weight: Attribute(m.Groups[1].Value, "weight")))
			.Where(a => a.Name is not null && a.To is not null)
			.Select(a => new FontsXmlAlias(a.Name!, a.To!, int.TryParse(a.Weight, out var w) ? w : null))
			.ToList();
		return s_aliases;
	}

	static string? Attribute(string attributes, string name)
	{
		var match = Regex.Match(attributes, $@"\b{name}\s*=\s*""([^""]*)""");
		return match.Success ? match.Groups[1].Value : null;
	}

	static uint Tag(string tag) => tag.Length == 4 ? (uint)(tag[0] << 24 | tag[1] << 16 | tag[2] << 8 | tag[3]) : 0;

	[GeneratedRegex(@"<family\b([^>]*)>(.*?)</family>", RegexOptions.Singleline)]
	private static partial Regex FamilyRegex();

	[GeneratedRegex(@"<font\b([^>]*)>(.*?)</font>", RegexOptions.Singleline)]
	private static partial Regex FontRegex();

	[GeneratedRegex(@"<axis\s+tag=""(\w{4})""\s+stylevalue=""([\d.]+)""\s*/>")]
	private static partial Regex AxisRegex();

	[GeneratedRegex(@"<[^>]*>")]
	private static partial Regex TagText();

	[GeneratedRegex(@"<alias\b([^>]*)/>")]
	private static partial Regex AliasRegex();

	// ── libandroid font matcher ─────────────────────────────────────────────

	const string LibAndroid = "libandroid.so";

	[LibraryImport(LibAndroid)]
	private static partial nint AFontMatcher_create();

	[LibraryImport(LibAndroid)]
	private static partial void AFontMatcher_destroy(nint matcher);

	[LibraryImport(LibAndroid)]
	private static partial void AFontMatcher_setStyle(nint matcher, ushort weight, [MarshalAs(UnmanagedType.U1)] bool italic);

	[LibraryImport(LibAndroid, StringMarshalling = StringMarshalling.Utf8)]
	private static partial void AFontMatcher_setLocales(nint matcher, string languageTags);

	[LibraryImport(LibAndroid, StringMarshalling = StringMarshalling.Utf8)]
	private static unsafe partial nint AFontMatcher_match(nint matcher, string familyName, ushort* text, uint textLength, uint* runLengthOut);

	[LibraryImport(LibAndroid)]
	private static partial void AFont_close(nint font);

	[LibraryImport(LibAndroid)]
	private static partial nint AFont_getFontFilePath(nint font);

	[LibraryImport(LibAndroid)]
	private static partial nuint AFont_getCollectionIndex(nint font);

	[LibraryImport(LibAndroid)]
	private static partial nuint AFont_getAxisCount(nint font);

	[LibraryImport(LibAndroid)]
	private static partial uint AFont_getAxisTag(nint font, uint axisIndex);

	[LibraryImport(LibAndroid)]
	private static partial float AFont_getAxisValue(nint font, uint axisIndex);
}
