using Microsoft.Win32;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// The system's fonts on Windows, from the registry's font list (HKLM and the user's own HKCU installs): a family
/// resolves to the faces of its files, the closest weight and slant wins, and Segoe UI Variable is set to the asked
/// weight and the optical size its name says (Small, Text, Display). Characters the font lacks come from Windows' own
/// fallback chain for Segoe UI (the FontLink\SystemLink list GDI and DirectWrite use: CJK, Indic, Thai...) after
/// Segoe UI Emoji and Segoe UI Symbol.
/// </summary>
public sealed class WindowsFontProvider : IImpellerFontProvider
{
	const string FontsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";
	const string SystemLinkKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\FontLink\SystemLink";
	const uint Wght = 0x77676874, Opsz = 0x6F70737A;

	static readonly string FontsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");

	readonly object _gate = new();
	readonly List<(string[] Families, string Path)> _entries;
	readonly Dictionary<string, List<Typeface>> _faces = new(StringComparer.OrdinalIgnoreCase);
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();
	List<(string Path, string? Family)>? _fallbacks;

	public WindowsFontProvider() => _entries = ReadFontList();

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		family ??= "Segoe UI";
		if (family is "sans-serif" or "system-ui")
			family = "Segoe UI";
		else if (family == "serif")
			family = "Times New Roman";
		else if (family == "monospace")
			family = "Consolas";
		var key = (family, weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			var result = Resolve(family, weight, italic);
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
			_fallbacks ??= ReadFallbacks();
			var result = _fallbacks
				.Select(f => Best(Faces(f.Path).Where(t => f.Family is null || SameFamily(t, f.Family)).ToList(), weight, italic))
				.FirstOrDefault(t => t is not null && t.ContainsGlyph(codepoint));
			_characters[key] = result;
			return result;
		}
	}

	Typeface? Resolve(string family, int weight, bool italic)
	{
		// The registry names a file's families ("Segoe UI Bold", "Cambria & Cambria Math"): the files whose names start
		// with the family hold its faces. Segoe UI Variable Text is the Segoe UI Variable file at a text optical size.
		var files = _entries
			.Where(e => e.Families.Any(f => family.StartsWith(f, StringComparison.OrdinalIgnoreCase) || f.StartsWith(family, StringComparison.OrdinalIgnoreCase)))
			.Select(e => e.Path)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		var faces = files.SelectMany(Faces).ToList();
		var exact = faces.Where(t => SameFamily(t, family)).ToList();
		var best = Best(exact, weight, italic);
		if (best is not null)
			return best;
		// A variable family's named instance (Segoe UI Variable Text): the variable face, at that instance.
		var variable = faces.FirstOrDefault(t => t.VariationDesignParameterCount > 0 && family.StartsWith(t.FamilyName, StringComparison.OrdinalIgnoreCase));
		if (variable is null)
			return null;
		var suffix = family[variable.FamilyName.Length..].Trim().ToLowerInvariant();
		var coordinates = new List<TypefaceCoordinate>();
		if (variable.VariationDesignParameters.Any(a => a.Tag == Wght))
			coordinates.Add(new TypefaceCoordinate(Wght, weight));
		var opsz = suffix switch { "small" => 8f, "text" => 10.5f, "display" => 36f, _ => 0f };
		if (opsz > 0 && variable.VariationDesignParameters.Any(a => a.Tag == Opsz))
			coordinates.Add(new TypefaceCoordinate(Opsz, opsz));
		return coordinates.Count > 0 ? variable.Clone(coordinates) : variable;
	}

	static bool SameFamily(Typeface typeface, string family) => string.Equals(typeface.FamilyName, family, StringComparison.OrdinalIgnoreCase);

	static Typeface? Best(List<Typeface> faces, int weight, bool italic)
		=> faces
			.OrderBy(t => (t.FontSlant != TypefaceSlant.Upright) == italic ? 0 : 1)
			.ThenBy(t => Math.Abs(t.FontWeight - weight))
			.FirstOrDefault();

	/// <summary>Every face of a font file (each face of a collection), read once.</summary>
	List<Typeface> Faces(string path)
	{
		if (_faces.TryGetValue(path, out var cached))
			return cached;
		var faces = new List<Typeface>();
		try
		{
			if (File.Exists(path))
			{
				var bytes = File.ReadAllBytes(path);
				var count = bytes.Length >= 12 && bytes[0] == 't' && bytes[1] == 't' && bytes[2] == 'c' && bytes[3] == 'f'
					? bytes[8] << 24 | bytes[9] << 16 | bytes[10] << 8 | bytes[11]
					: 1;
				faces.AddRange(Enumerable.Range(0, Math.Max(1, count)).Select(i => Typeface.FromData(bytes, i)).OfType<Typeface>());
			}
		}
		catch (IOException ex)
		{
			Console.Error.WriteLine($"[maui-impeller] Couldn't read the font {path}: {ex.Message}");
		}
		_faces[path] = faces;
		return faces;
	}

	static List<(string[] Families, string Path)> ReadFontList()
	{
		var result = new List<(string[], string)>();
		foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
		{
			using var key = hive.OpenSubKey(FontsKey);
			var entries = (key?.GetValueNames() ?? [])
				.Select(name => (Name: name, File: key!.GetValue(name) as string))
				.Where(e => e.File is { Length: > 0 });
			foreach (var (name, file) in entries)
			{
				var display = name;
				var paren = display.LastIndexOf(" (", StringComparison.Ordinal);
				if (paren > 0)
					display = display[..paren];
				var families = display.Split(" & ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
				result.Add((families, Path.IsPathRooted(file) ? file! : Path.Combine(FontsDir, file!)));
			}
		}
		return result;
	}

	/// <summary>Segoe UI Emoji and Symbol, then Segoe UI's font-link chain ("MSYH.TTC,Microsoft YaHei UI", ...).</summary>
	static List<(string Path, string? Family)> ReadFallbacks()
	{
		var result = new List<(string, string?)>
		{
			(Path.Combine(FontsDir, "seguiemj.ttf"), null),
			(Path.Combine(FontsDir, "seguisym.ttf"), null),
		};
		using var key = Registry.LocalMachine.OpenSubKey(SystemLinkKey);
		if (key?.GetValue("Segoe UI") is string[] links)
		{
			foreach (var link in links)
			{
				var parts = link.Split(',', StringSplitOptions.TrimEntries);
				if (parts.Length > 0 && parts[0].Length > 0)
					result.Add((Path.IsPathRooted(parts[0]) ? parts[0] : Path.Combine(FontsDir, parts[0]), parts.Length > 1 ? parts[1] : null));
			}
		}
		return result;
	}
}
