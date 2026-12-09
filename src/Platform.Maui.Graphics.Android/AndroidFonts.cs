using System.Xml.Linq;

namespace Microsoft.Maui.Platform.MauiGraphics.Android;

/// <summary>
/// Android's system fonts for the backend, read from the platform's font configuration (/system/etc/font_fallback.xml
/// on Android 15+, fonts.xml before): named families (sans-serif is Roboto, serif, monospace...) and their aliases for
/// <see cref="MatchFamily"/>, and the fallback chain, in the system's order, for <see cref="MatchCharacter"/>. Fonts are
/// read from /system/fonts the first time they're needed; a variable font's entry comes back at its configured axes.
/// </summary>
public sealed class AndroidFontProvider : IMgFontProvider
{
	const string FontDirectory = "/system/fonts";

	sealed record FontEntry(string Path, int Index, int Weight, bool Italic, TypefaceCoordinate[] Axes);

	sealed record FontFamily(string? Name, List<FontEntry> Fonts);

	readonly object _gate = new();
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();
	readonly Dictionary<FontEntry, Typeface?> _loaded = new();
	List<FontFamily>? _configured;
	Dictionary<string, (string Target, int? Weight)>? _aliases;

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		var key = (family ?? "", weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			var result = FindFamily(family ?? "sans-serif", weight, italic);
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
			var result = Families()
				.Select(f => Closest(f.Fonts, weight, italic))
				.Where(e => e is not null)
				.Select(e => Load(e!))
				.FirstOrDefault(t => t is not null && t.ContainsGlyph(codepoint));
			_characters[key] = result;
			return result;
		}
	}

	Typeface? FindFamily(string family, int weight, bool italic)
	{
		var name = family;
		if (Aliases().TryGetValue(name, out var alias))
		{
			name = alias.Target;
			weight = alias.Weight ?? weight;
		}
		var configured = Families().FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
		if (configured is not null && Closest(configured.Fonts, weight, italic) is { } entry)
			return Load(entry);
		// Not a configured name: a font file named after the family (Roboto, NotoSerif...).
		var stem = family.Replace(" ", "", StringComparison.Ordinal);
		var files = Families().SelectMany(f => f.Fonts).Where(e => System.IO.Path.GetFileName(e.Path).StartsWith(stem, StringComparison.OrdinalIgnoreCase)).ToList();
		return Closest(files, weight, italic) is { } file ? Load(file) : null;
	}

	static FontEntry? Closest(List<FontEntry> fonts, int weight, bool italic)
		=> fonts.OrderBy(e => e.Italic == italic ? 0 : 1).ThenBy(e => Math.Abs(e.Weight - weight)).FirstOrDefault();

	Typeface? Load(FontEntry entry)
	{
		if (_loaded.TryGetValue(entry, out var cached))
			return cached;
		Typeface? typeface = null;
		try
		{
			if (File.Exists(entry.Path))
				typeface = Typeface.FromData(File.ReadAllBytes(entry.Path), entry.Index);
			if (typeface is not null && entry.Axes.Length > 0)
				typeface = typeface.Clone(entry.Axes);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-graphics] Font {entry.Path} failed to load: {ex.Message}");
		}
		_loaded[entry] = typeface;
		return typeface;
	}

	List<FontFamily> Families()
	{
		if (_configured is null)
			ReadConfiguration();
		return _configured!;
	}

	Dictionary<string, (string Target, int? Weight)> Aliases()
	{
		if (_aliases is null)
			ReadConfiguration();
		return _aliases!;
	}

	void ReadConfiguration()
	{
		_configured = new();
		_aliases = new(StringComparer.OrdinalIgnoreCase);
		var file = new[] { "/system/etc/font_fallback.xml", "/system/etc/fonts.xml" }.FirstOrDefault(File.Exists);
		if (file is null)
		{
			ScanDirectory();
			return;
		}
		try
		{
			var root = XDocument.Load(file).Root;
			foreach (var family in root?.Elements("family") ?? [])
			{
				var fonts = family.Elements("font").Select(Entry).Where(e => e is not null).Select(e => e!).ToList();
				if (fonts.Count > 0)
					_configured.Add(new FontFamily((string?)family.Attribute("name"), fonts));
			}
			foreach (var alias in root?.Elements("alias") ?? [])
			{
				var name = (string?)alias.Attribute("name");
				var to = (string?)alias.Attribute("to");
				if (name is not null && to is not null)
					_aliases[name] = (to, (int?)alias.Attribute("weight"));
			}
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-graphics] {file} couldn't be read ({ex.Message}): scanning {FontDirectory}.");
			ScanDirectory();
		}
	}

	static FontEntry? Entry(XElement font)
	{
		// The file name is the element's own text (a postScriptName or axis children may sit beside it).
		var name = string.Concat(font.Nodes().OfType<XText>().Select(t => t.Value)).Trim();
		if (name.Length == 0)
			return null;
		var axes = font.Elements("axis")
			.Select(a => (Tag: (string?)a.Attribute("tag"), Value: (float?)a.Attribute("stylevalue")))
			.Where(a => a.Tag is { Length: 4 } && a.Value is not null)
			.Select(a => new TypefaceCoordinate(Tag(a.Tag!), a.Value!.Value))
			.ToArray();
		return new FontEntry(System.IO.Path.Combine(FontDirectory, name), (int?)font.Attribute("index") ?? 0,
			(int?)font.Attribute("weight") ?? 400, (string?)font.Attribute("style") == "italic", axes);
	}

	static uint Tag(string tag) => (uint)(tag[0] << 24 | tag[1] << 16 | tag[2] << 8 | tag[3]);

	/// <summary>No configuration file: every font in /system/fonts, Roboto first, as one unnamed fallback list.</summary>
	void ScanDirectory()
	{
		if (!Directory.Exists(FontDirectory))
			return;
		var files = Directory.EnumerateFiles(FontDirectory)
			.Where(f => f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
			.OrderBy(f => System.IO.Path.GetFileName(f).StartsWith("Roboto", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
			.Select(f => new FontEntry(f, 0, f.Contains("Bold", StringComparison.OrdinalIgnoreCase) ? 700 : 400, f.Contains("Italic", StringComparison.OrdinalIgnoreCase), []))
			.ToList();
		_configured!.Add(new FontFamily("sans-serif", files.Where(f => System.IO.Path.GetFileName(f.Path).StartsWith("Roboto-", StringComparison.OrdinalIgnoreCase)).ToList()));
		_configured.Add(new FontFamily(null, files));
	}
}
