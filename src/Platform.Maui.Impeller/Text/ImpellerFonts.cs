
namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// Typeface resolution for the Impeller backend: app fonts registered through MAUI's ConfigureFonts (embedded or as
/// files), system fonts, and fallback fonts for characters the chosen font lacks. A host without system fonts (the
/// browser) registers its own defaults with <see cref="AddFallback"/>.
/// </summary>
public static class ImpellerFonts
{
	static readonly Dictionary<string, Typeface> AppFonts = new(StringComparer.OrdinalIgnoreCase);
	static readonly List<Typeface> Fallbacks = new();
	static readonly Dictionary<(string Family, int Weight, bool Italic), Typeface> Cache = new();
	static readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> CharacterFallbacks = new();

	/// <summary>Bumped whenever a font arrives, so cached text measurements are discarded.</summary>
	public static int Generation { get; private set; }

	/// <summary>Raised after a font is added; windows re-run layout.</summary>
	public static event EventHandler? FontsChanged;

	/// <summary>
	/// Draws a grapheme no loaded typeface covers (emoji, scripts the bundled fonts lack) with the platform's own text
	/// stack, for hosts without system fonts in Impeller (the browser draws it on a 2D canvas). Set by the host.
	/// </summary>
	public static Func<string, Text.TextStyle, ImpellerRasterGlyph?>? GlyphRasterizer { get; set; }

	static readonly Dictionary<(string Text, float Size, int Weight, bool Italic, uint Color), ImpellerRasterGlyph?> RasterCache = new();

	/// <summary>A cached rasterized grapheme, or null when the host can't draw it.</summary>
	public static ImpellerRasterGlyph? Rasterize(string text, Text.TextStyle style)
	{
		if (GlyphRasterizer is not { } rasterizer)
			return null;
		var key = (text, style.FontSize, style.FontWeight, style.Italic, (uint)style.Color);
		if (RasterCache.TryGetValue(key, out var cached))
			return cached;
		ImpellerRasterGlyph? glyph = null;
		try
		{
			glyph = rasterizer(text, style);
		}
		catch (Exception ex)
		{
			// A host that can't draw it shows nothing for this grapheme, never a failed frame.
			Console.Error.WriteLine($"[maui-impeller] Glyph rasterizer failed: {ex.Message}");
		}
		RasterCache[key] = glyph;
		return glyph;
	}

	/// <summary>The family used when a view sets none (the theme's, else the host's UI font, else the provider's default).</summary>
	public static string? DefaultFamily { get; set; }

	/// <summary>
	/// The platform's fonts: family matching and per-character fallback (CoreText on Apple, fontconfig on Linux,
	/// DirectWrite on Windows, the system font list on Android). Set by the host before the first window.
	/// </summary>
	public static IImpellerFontProvider? Provider { get; set; }

	/// <summary>Loads a font file the host can't read synchronously (the browser fetches it). Set by the host.</summary>
	public static Func<string, Task<Stream?>>? AssetLoader { get; set; }

	/// <summary>Adds a font that renders when nothing else matches: the default UI font on hosts without system fonts.</summary>
	public static void AddFallback(Typeface typeface)
	{
		Fallbacks.Add(typeface);
		Changed();
	}

	static readonly Dictionary<string, Task> PendingFonts = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Records a font the host is still fetching (the browser), under the names it will be registered with.</summary>
	internal static void AddPending(Task load, params string?[] names)
	{
		foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)))
			PendingFonts[name!] = load;
	}

	/// <summary>
	/// Completes once a font the host is still fetching under <paramref name="family"/> has arrived (or failed), at once
	/// otherwise. Pictures drawn from a font (FontImageSource) wait for it, as text re-measures when it arrives.
	/// </summary>
	public static Task WhenFontLoaded(string? family) =>
		family is not null && PendingFonts.TryGetValue(family, out var load) ? load : Task.CompletedTask;

	/// <summary>Registers a font under one or more names (its alias, file name, and family name).</summary>
	public static void AddFont(Typeface typeface, params string?[] names)
	{
		foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)))
			AppFonts[name!] = typeface;
		if (!string.IsNullOrEmpty(typeface.FamilyName))
			AppFonts.TryAdd(typeface.FamilyName, typeface);
		Changed();
	}

	/// <summary>The system's text size or bold text setting changed: text measures and layouts are stale (typefaces aren't).</summary>
	internal static void InvalidateForSettings()
	{
		Generation++;
		RasterCache.Clear();
		FontsChanged?.Invoke(null, EventArgs.Empty);
	}

	static void Changed()
	{
		Generation++;
		Cache.Clear();
		CharacterFallbacks.Clear();
		lock (SizedGate)
		{
			Sized.Clear();
			TrackingTables.Clear();
		}
		FontsChanged?.Invoke(null, EventArgs.Empty);
	}

	/// <summary>The typeface for a MAUI family name, weight and slant.</summary>
	public static Typeface Resolve(string? family, int weight, bool italic)
	{
		family = Normalize(family) ?? Normalize(ImpellerTheme.Current.FontFamily) ?? DefaultFamily;
		(family, weight) = FromSystemFontName(family, weight);
		var key = (family ?? "", weight, italic);
		if (Cache.TryGetValue(key, out var cached))
			return cached;

		var typeface = ResolveUncached(family, weight, italic);
		Cache[key] = typeface;
		return typeface;
	}

	static Typeface ResolveUncached(string? family, int weight, bool italic)
	{
		if (family is not null && AppFonts.TryGetValue(family, out var app))
			return app;

		var system = Provider?.MatchFamily(family, weight, italic);
		if (system is not null && system.GlyphCount > 0)
			return system;

		// No system match: the closest registered fallback by weight, else the provider's default UI font.
		var fallback = Fallbacks.OrderBy(f => Math.Abs(f.FontWeight - weight)).FirstOrDefault();
		return fallback ?? Provider?.MatchFamily(null, weight, italic) ?? throw new InvalidOperationException(
			"No font: the Impeller host sets ImpellerFonts.Provider (or registers a fallback font) before drawing text.");
	}

	/// <summary>A typeface that can draw <paramref name="codepoint"/> when the chosen one can't, or null.</summary>
	public static Typeface? ResolveCharacter(int codepoint, int weight, bool italic)
	{
		var key = (codepoint, weight, italic);
		if (CharacterFallbacks.TryGetValue(key, out var cached))
			return cached;

		Typeface? result = Fallbacks.FirstOrDefault(f => f.ContainsGlyph(codepoint));
		result ??= Provider?.MatchCharacter(codepoint, weight, italic);
		// A face the renderer can't load covers nothing: the host's rasterizer draws the character instead.
		if (result is { IsDrawable: false })
			result = null;
		CharacterFallbacks[key] = result;
		return result;
	}

	/// <summary>The color emoji typeface, if one is loaded or on the system (null in the browser, where the host draws emoji).</summary>
	public static Typeface? ResolveEmoji(int weight, bool italic) => ResolveCharacter(0x1F600, weight, italic);

	/// <summary>
	/// Apple's private names for the system font with a weight (".SFUI-Semibold", ".SFUIText-Bold"), which MAUI apps set
	/// on iOS and UIFont resolves: the host's UI font at that weight (or the requested one, when heavier).
	/// </summary>
	static (string? Family, int Weight) FromSystemFontName(string? family, int weight)
	{
		if (family is null || !family.StartsWith(".SF", StringComparison.OrdinalIgnoreCase) || AppFonts.ContainsKey(family))
			return (family, weight);
		var dash = family.LastIndexOf('-');
		var named = (dash < 0 ? "" : family[(dash + 1)..]).ToLowerInvariant() switch
		{
			"ultralight" => 100,
			"thin" => 200,
			"light" => 300,
			"medium" => 500,
			"semibold" => 600,
			"bold" => 700,
			"heavy" => 800,
			"black" => 900,
			_ => 400,
		};
		return (DefaultFamily, Math.Max(weight, named));
	}

	/// <summary>"File.ttf#Family" (the Forms form) names the family after the '#'.</summary>
	static string? Normalize(string? family)
	{
		if (string.IsNullOrWhiteSpace(family))
			return null;
		if (AppFonts.ContainsKey(family))
			return family;
		var hash = family.IndexOf('#');
		return hash > 0 ? family[(hash + 1)..] : family;
	}

	public static int ToImpellerWeight(FontWeight weight) => (int)weight;

	// ── Optical size and tracking ───────────────────────────────────────────

	const uint OpszTag = 0x6F70737A; // 'opsz'
	const uint TrakTag = 0x7472616B; // 'trak'
	static readonly object SizedGate = new();
	static readonly Dictionary<(Typeface Typeface, float Size), Typeface> Sized = new();
	static readonly Dictionary<Typeface, TrackingTable?> TrackingTables = new();

	/// <summary>
	/// The platform's text stack applies a font's size-specific tracking (its AAT 'trak' table), as Apple's CoreText
	/// does: San Francisco is tightened at body sizes and loosened at small ones. Set by the Apple hosts; HarfBuzz
	/// doesn't apply it to OpenType fonts.
	/// </summary>
	public static bool ApplyTrackingTables { get; set; }

	/// <summary>
	/// A line taller than its font (a Label's LineHeight) gets the extra space above its text, as UIKit's
	/// lineHeightMultiple does, instead of half above and half below (CSS). Set by the Apple hosts.
	/// </summary>
	public static bool ExtraLineHeightAbove { get; set; }

	/// <summary>
	/// The typeface as drawn at <paramref name="size"/>: a variable font with an optical size axis is set to the size
	/// (within the axis' range), as CoreText and browsers do automatically (San Francisco is its Text cut at body
	/// sizes and its Display cut from 28 on). Other typefaces come back as they are.
	/// </summary>
	public static Typeface ForSize(Typeface typeface, float size)
	{
		if (!(size > 0) || typeface.VariationDesignParameterCount <= 0)
			return typeface;
		lock (SizedGate)
		{
			if (Sized.TryGetValue((typeface, size), out var cached))
				return cached;
			var result = typeface;
			var axis = typeface.VariationDesignParameters.FirstOrDefault(a => a.Tag == OpszTag);
			if (axis.Tag == OpszTag)
			{
				var opsz = Math.Clamp(size, axis.Min, axis.Max);
				var current = typeface.VariationDesignPosition.FirstOrDefault(c => c.Axis == OpszTag);
				var differs = current.Axis != OpszTag || Math.Abs(current.Value - opsz) > 0.001f;
				result = differs ? typeface.Clone([new TypefaceCoordinate(OpszTag, opsz)]) : typeface;
			}
			Sized[(typeface, size)] = result;
			return result;
		}
	}

	/// <summary>
	/// The typeface's own tracking at <paramref name="size"/>, in ems, added to every glyph's advance: its 'trak'
	/// table's normal track, interpolated between the sizes it lists, under <see cref="ApplyTrackingTables"/>; 0
	/// otherwise.
	/// </summary>
	public static float Tracking(Typeface typeface, float size)
	{
		if (!ApplyTrackingTables || !(size > 0))
			return 0;
		TrackingTable? table;
		lock (SizedGate)
		{
			if (!TrackingTables.TryGetValue(typeface, out table))
			{
				table = typeface.GetTableSize(TrakTag) > 0 ? TrackingTable.Parse(typeface.GetTableData(TrakTag)) : null;
				TrackingTables[typeface] = table;
			}
		}
		var unitsPerEm = typeface.UnitsPerEm > 0 ? typeface.UnitsPerEm : 1000;
		return table is null ? 0 : table.At(size) / unitsPerEm;
	}

	/// <summary>Loads a typeface from a stream, or null when the data isn't a font.</summary>
	public static Typeface? Load(Stream stream) => Typeface.FromStream(stream);
}

/// <summary>
/// The normal (0) horizontal track of an AAT 'trak' table: tracking in font units at each listed point size, linear
/// between them and held beyond the ends, as CoreText applies it.
/// </summary>
internal sealed class TrackingTable
{
	readonly float[] _sizes;
	readonly float[] _values;

	TrackingTable(float[] sizes, float[] values)
	{
		_sizes = sizes;
		_values = values;
	}

	/// <summary>The table, or null when it has no horizontal normal track (or isn't a 'trak' table).</summary>
	public static TrackingTable? Parse(byte[] data)
	{
		static int U16(byte[] d, int o) => d[o] << 8 | d[o + 1];
		static int I32(byte[] d, int o) => d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3];
		try
		{
			// Header: version (Fixed), format, horizOffset, vertOffset, reserved.
			if (data.Length < 12)
				return null;
			var horizontal = U16(data, 6);
			if (horizontal == 0)
				return null;
			// TrackData: nTracks, nSizes, sizeTableOffset, then per track: track (Fixed), nameIndex, offset.
			var tracks = U16(data, horizontal);
			var count = U16(data, horizontal + 2);
			var sizeTable = I32(data, horizontal + 4);
			if (count == 0)
				return null;
			var sizes = new float[count];
			for (var i = 0; i < count; i++)
				sizes[i] = I32(data, sizeTable + i * 4) / 65536f;
			var normal = Enumerable.Range(0, tracks)
				.Select(t => horizontal + 8 + t * 8)
				.Where(entry => I32(data, entry) == 0)
				.Select(entry => U16(data, entry + 6))
				.DefaultIfEmpty(-1)
				.First();
			if (normal < 0)
				return null;
			var values = new float[count];
			for (var i = 0; i < count; i++)
				values[i] = (short)U16(data, normal + i * 2);
			return new TrackingTable(sizes, values);
		}
		catch (IndexOutOfRangeException)
		{
			// A truncated table tracks nothing.
			return null;
		}
	}

	/// <summary>The tracking at <paramref name="size"/> points, in font units.</summary>
	public float At(float size)
	{
		if (size <= _sizes[0])
			return _values[0];
		var upper = Array.FindIndex(_sizes, s => s >= size);
		if (upper < 0)
			return _values[^1];
		var lower = upper - 1;
		var t = (size - _sizes[lower]) / (_sizes[upper] - _sizes[lower]);
		return _values[lower] + (_values[upper] - _values[lower]) * t;
	}
}

/// <summary>A grapheme drawn by the host: the image (at <see cref="Scale"/> pixels per unit), its advance and ascent in units.</summary>
public sealed record ImpellerRasterGlyph(RenderImage Image, float Advance, float Ascent, float Scale);

/// <summary>The platform's fonts, for <see cref="ImpellerFonts.Provider"/>.</summary>
public interface IImpellerFontProvider
{
	/// <summary>The face of <paramref name="family"/> (null: the platform's UI font) closest to the weight and slant, or null.</summary>
	Typeface? MatchFamily(string? family, int weight, bool italic);

	/// <summary>A face that has a glyph for <paramref name="codepoint"/>, as the platform's fallback picks it, or null.</summary>
	Typeface? MatchCharacter(int codepoint, int weight, bool italic);

	/// <summary>
	/// The platform text stack's vertical metrics for a typeface, per unit of font size (ascent negative), so lines
	/// are as tall as native text's (CoreText on Apple); null keeps the font file's own hhea / OS/2 metrics.
	/// </summary>
	FontMetrics? GetUnitMetrics(Typeface typeface) => null;
}

/// <summary>MAUI's IFontRegistrar for the Impeller backend: fonts added in ConfigureFonts become Impeller typefaces.</summary>
public sealed class ImpellerFontRegistrar : IFontRegistrar
{
	readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Embedded-resource fonts would mean reading manifest resources off the assembly (reflection), which this backend
	/// never does: the font is loaded by file name, like a MauiFont item, from disk or through the host's asset loader.
	/// </summary>
	public void Register(string filename, string? alias, System.Reflection.Assembly assembly) => Register(filename, alias);

	public void Register(string filename, string? alias)
	{
		var path = new[] { filename, Path.Combine(AppContext.BaseDirectory, filename), Path.Combine(AppContext.BaseDirectory, "Fonts", filename) }
			.FirstOrDefault(File.Exists);
		if (path is not null)
		{
			using var file = File.OpenRead(path);
			Add(ImpellerFonts.Load(file), filename, alias);
			return;
		}

		// Remember the names now so text asks for this family; the font arrives when the host has fetched it.
		Remember(filename, alias);
		ImpellerFonts.AddPending(LoadAsync(filename, alias), alias, filename, Path.GetFileNameWithoutExtension(filename));
	}

	async Task LoadAsync(string filename, string? alias)
	{
		try
		{
			var loader = ImpellerFonts.AssetLoader;
			using var stream = loader is null ? null : await loader(filename);
			if (stream is null)
			{
				Console.Error.WriteLine($"[maui-impeller] Font '{filename}' was not found.");
				return;
			}
			Add(ImpellerFonts.Load(stream), filename, alias);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-impeller] Font '{filename}' failed to load: {ex.Message}");
		}
	}

	void Add(Typeface? typeface, string filename, string? alias)
	{
		Remember(filename, alias);
		if (typeface is null)
		{
			Console.Error.WriteLine($"[maui-impeller] '{filename}' is not a font Impeller can read.");
			return;
		}
		ImpellerFonts.AddFont(typeface, alias, filename, Path.GetFileNameWithoutExtension(filename));
	}

	void Remember(string filename, string? alias)
	{
		var name = string.IsNullOrWhiteSpace(alias) ? Path.GetFileNameWithoutExtension(filename) : alias;
		_names[filename] = name;
		_names[name] = name;
	}

	public string? GetFont(string font) => _names.TryGetValue(font, out var name) ? name : null;
}

public sealed class ImpellerFontManager : IFontManager
{
	public const double DefaultSize = 14;

	public double DefaultFontSize => ImpellerTheme.Current.FontSize > 0 ? ImpellerTheme.Current.FontSize : DefaultSize;

	public double GetFontSize(Font font) => font.Size > 0 && double.IsFinite(font.Size) ? font.Size : DefaultFontSize;
}

#pragma warning disable CS0612, CS0618 // IFontNamedSizeService is obsolete but Controls still resolves it for named sizes.
internal sealed class ImpellerFontNamedSizeService : Microsoft.Maui.Controls.Internals.IFontNamedSizeService
{
	public double GetNamedSize(Microsoft.Maui.Controls.NamedSize size, Type targetElementType, bool useOldSizes) => size switch
	{
		Microsoft.Maui.Controls.NamedSize.Micro => 10,
		Microsoft.Maui.Controls.NamedSize.Small => 12,
		Microsoft.Maui.Controls.NamedSize.Medium => 16,
		Microsoft.Maui.Controls.NamedSize.Large => 20,
		Microsoft.Maui.Controls.NamedSize.Body => 14,
		Microsoft.Maui.Controls.NamedSize.Caption => 12,
		Microsoft.Maui.Controls.NamedSize.Header => 14,
		Microsoft.Maui.Controls.NamedSize.Subtitle => 18,
		Microsoft.Maui.Controls.NamedSize.Title => 24,
		_ => ImpellerFontManager.DefaultSize,
	};
}
#pragma warning restore CS0612, CS0618
