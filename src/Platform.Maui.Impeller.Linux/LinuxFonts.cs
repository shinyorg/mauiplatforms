using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Impeller.Linux;

/// <summary>
/// The system's fonts through fontconfig, as GTK and Pango find them: a family, weight and slant resolve to a file (the
/// face of a collection; for a variable font the weight is set on its wght axis), and characters the chosen font lacks
/// come from fontconfig's fallback order for the user's language (CJK, Arabic, emoji...).
/// </summary>
public sealed unsafe partial class LinuxFontProvider : IImpellerFontProvider
{
	const string Lib = "libfontconfig.so.1";

	readonly object _gate = new();
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(string Path, int Index, int Weight), Typeface?> _files = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		family ??= "sans-serif";
		var key = (family, weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			var result = Match(family, weight, italic, null, requireFamily: !IsGeneric(family));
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
			var result = Match("sans-serif", weight, italic, codepoint, requireFamily: false);
			if (result is not null && !result.ContainsGlyph(codepoint))
				result = null;
			_characters[key] = result;
			return result;
		}
	}

	static bool IsGeneric(string family)
		=> family is "sans-serif" or "serif" or "monospace" or "system-ui" or "cursive" or "fantasy" or "emoji";

	Typeface? Match(string family, int weight, bool italic, int? codepoint, bool requireFamily)
	{
		var pattern = FcPatternCreate();
		if (pattern == 0)
			return null;
		nint charset = 0;
		try
		{
			FcPatternAddString(pattern, "family", family);
			FcPatternAddInteger(pattern, "weight", FcWeightFromOpenType(Math.Clamp(weight, 1, 1000)));
			FcPatternAddInteger(pattern, "slant", italic ? 100 : 0);
			if (codepoint is { } c)
			{
				charset = FcCharSetCreate();
				FcCharSetAddChar(charset, (uint)c);
				FcPatternAddCharSet(pattern, "charset", charset);
			}
			FcConfigSubstitute(0, pattern, 0);
			FcDefaultSubstitute(pattern);
			int result;
			var match = FcFontMatch(0, pattern, &result);
			if (match == 0)
				return null;
			try
			{
				byte* file, matchedFamily;
				if (FcPatternGetString(match, "file", 0, &file) != 0)
					return null;
				// fontconfig substitutes its default font for an unknown family: that's no match here.
				if (requireFamily && (FcPatternGetString(match, "family", 0, &matchedFamily) != 0
					|| !string.Equals(Marshal.PtrToStringUTF8((nint)matchedFamily), family, StringComparison.OrdinalIgnoreCase)))
					return null;
				int index = 0, fcWeight = 80;
				FcPatternGetInteger(match, "index", 0, &index);
				FcPatternGetInteger(match, "weight", 0, &fcWeight);
				var path = Marshal.PtrToStringUTF8((nint)file);
				return path is null ? null : Load(path, index & 0xFFFF, (int)Math.Round(FcWeightToOpenType(fcWeight)), weight);
			}
			finally
			{
				FcPatternDestroy(match);
			}
		}
		finally
		{
			if (charset != 0)
				FcCharSetDestroy(charset);
			FcPatternDestroy(pattern);
		}
	}

	/// <summary>A font file (the face of a collection) as a typeface; a variable one at the asked weight.</summary>
	Typeface? Load(string path, int index, int matchedWeight, int weight)
	{
		var key = (path, index, weight);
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
		const uint Wght = 0x77676874;
		if (result is not null && result.VariationDesignParameters.Any(a => a.Tag == Wght))
			result = result.Clone([new TypefaceCoordinate(Wght, weight)]);
		_files[key] = result;
		return result;
	}

	[LibraryImport(Lib)]
	private static partial nint FcPatternCreate();

	[LibraryImport(Lib)]
	private static partial void FcPatternDestroy(nint pattern);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int FcPatternAddString(nint pattern, string obj, string value);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int FcPatternAddInteger(nint pattern, string obj, int value);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int FcPatternAddCharSet(nint pattern, string obj, nint charset);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int FcPatternGetString(nint pattern, string obj, int n, byte** value);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int FcPatternGetInteger(nint pattern, string obj, int n, int* value);

	[LibraryImport(Lib)]
	private static partial int FcConfigSubstitute(nint config, nint pattern, int kind);

	[LibraryImport(Lib)]
	private static partial void FcDefaultSubstitute(nint pattern);

	[LibraryImport(Lib)]
	private static partial nint FcFontMatch(nint config, nint pattern, int* result);

	[LibraryImport(Lib)]
	private static partial nint FcCharSetCreate();

	[LibraryImport(Lib)]
	private static partial void FcCharSetDestroy(nint charset);

	[LibraryImport(Lib)]
	private static partial int FcCharSetAddChar(nint charset, uint ucs4);

	[LibraryImport(Lib)]
	private static partial int FcWeightFromOpenType(int weight);

	[LibraryImport(Lib)]
	private static partial double FcWeightToOpenType(int weight);
}
