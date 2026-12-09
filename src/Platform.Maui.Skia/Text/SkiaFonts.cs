using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// Typeface resolution for the Skia backend: app fonts registered through MAUI's ConfigureFonts (embedded or as
/// files), system fonts, and fallback fonts for characters the chosen font lacks. A host without system fonts (the
/// browser) registers its own defaults with <see cref="AddFallback"/>.
/// </summary>
public static class SkiaFonts
{
	static readonly Dictionary<string, SKTypeface> AppFonts = new(StringComparer.OrdinalIgnoreCase);
	static readonly List<SKTypeface> Fallbacks = new();
	static readonly Dictionary<(string Family, int Weight, bool Italic), SKTypeface> Cache = new();
	static readonly Dictionary<(int Codepoint, int Weight, bool Italic), SKTypeface?> CharacterFallbacks = new();

	/// <summary>Bumped whenever a font arrives, so cached text measurements are discarded.</summary>
	public static int Generation { get; private set; }

	/// <summary>Raised after a font is added; windows re-run layout.</summary>
	public static event EventHandler? FontsChanged;

	/// <summary>
	/// Draws a grapheme no loaded typeface covers (emoji, scripts the bundled fonts lack) with the platform's own text
	/// stack, for hosts without system fonts in Skia (the browser draws it on a 2D canvas). Set by the host.
	/// </summary>
	public static Func<string, Text.TextStyle, SkiaRasterGlyph?>? GlyphRasterizer { get; set; }

	static readonly Dictionary<(string Text, float Size, int Weight, bool Italic, uint Color), SkiaRasterGlyph?> RasterCache = new();

	/// <summary>A cached rasterized grapheme, or null when the host can't draw it.</summary>
	public static SkiaRasterGlyph? Rasterize(string text, Text.TextStyle style)
	{
		if (GlyphRasterizer is not { } rasterizer)
			return null;
		var key = (text, style.FontSize, style.FontWeight, style.Italic, (uint)style.Color);
		if (RasterCache.TryGetValue(key, out var cached))
			return cached;
		SkiaRasterGlyph? glyph = null;
		try
		{
			glyph = rasterizer(text, style);
		}
		catch (Exception ex)
		{
			// A host that can't draw it shows nothing for this grapheme, never a failed frame.
			Console.Error.WriteLine($"[maui-skia] Glyph rasterizer failed: {ex.Message}");
		}
		RasterCache[key] = glyph;
		return glyph;
	}

	/// <summary>The family used when a view sets none (the theme's, else the host's UI font, else Skia's default).</summary>
	public static string? DefaultFamily { get; set; }

	/// <summary>Loads a font file the host can't read synchronously (the browser fetches it). Set by the host.</summary>
	public static Func<string, Task<Stream?>>? AssetLoader { get; set; }

	/// <summary>Adds a font that renders when nothing else matches: the default UI font on hosts without system fonts.</summary>
	public static void AddFallback(SKTypeface typeface)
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
	public static void AddFont(SKTypeface typeface, params string?[] names)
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
	public static SKTypeface Resolve(string? family, int weight, bool italic)
	{
		family = Normalize(family) ?? Normalize(SkiaTheme.Current.FontFamily) ?? DefaultFamily;
		(family, weight) = FromSystemFontName(family, weight);
		var key = (family ?? "", weight, italic);
		if (Cache.TryGetValue(key, out var cached))
			return cached;

		var typeface = ResolveUncached(family, weight, italic);
		Cache[key] = typeface;
		return typeface;
	}

	static SKTypeface ResolveUncached(string? family, int weight, bool italic)
	{
		var style = new SKFontStyle(weight, (int)SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);

		if (family is not null && AppFonts.TryGetValue(family, out var app))
			return app;

		var system = family is null
			? SKFontManager.Default.MatchFamily(null, style)
			: SKFontManager.Default.MatchFamily(family, style);
		if (system is not null && system.GlyphCount > 0)
			return system;

		// Hosts without system fonts: the closest registered fallback by weight.
		var fallback = Fallbacks.OrderBy(f => Math.Abs(f.FontWeight - weight)).FirstOrDefault();
		return fallback ?? SKTypeface.Default;
	}

	/// <summary>A typeface that can draw <paramref name="codepoint"/> when the chosen one can't, or null.</summary>
	public static SKTypeface? ResolveCharacter(int codepoint, int weight, bool italic)
	{
		var key = (codepoint, weight, italic);
		if (CharacterFallbacks.TryGetValue(key, out var cached))
			return cached;

		SKTypeface? result = Fallbacks.FirstOrDefault(f => HasGlyph(f, codepoint));
		if (result is null)
		{
			var style = new SKFontStyle(weight, (int)SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
			result = SKFontManager.Default.MatchCharacter(null, style, null, codepoint);
		}
		CharacterFallbacks[key] = result;
		return result;
	}

	/// <summary>Whether <paramref name="typeface"/> has a glyph for <paramref name="codepoint"/>.</summary>
	internal static bool HasGlyph(SKTypeface typeface, int codepoint)
	{
		using var font = new SKFont(typeface);
		return font.ContainsGlyph(codepoint);
	}

	/// <summary>The color emoji typeface, if one is loaded or on the system (null in the browser, where the host draws emoji).</summary>
	public static SKTypeface? ResolveEmoji(int weight, bool italic) => ResolveCharacter(0x1F600, weight, italic);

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

	public static int ToSkiaWeight(FontWeight weight) => (int)weight;

	// ── Optical size and tracking ───────────────────────────────────────────

	const uint OpszTag = 0x6F70737A; // 'opsz'
	const uint TrakTag = 0x7472616B; // 'trak'
	static readonly object SizedGate = new();
	static readonly Dictionary<(SKTypeface Typeface, float Size), SKTypeface> Sized = new();
	static readonly Dictionary<SKTypeface, TrackingTable?> TrackingTables = new();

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
	public static SKTypeface ForSize(SKTypeface typeface, float size)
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
				var clone = differs ? typeface.Clone([new SKFontVariationPositionCoordinate { Axis = OpszTag, Value = opsz }]) : null;
				result = clone ?? typeface;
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
	public static float Tracking(SKTypeface typeface, float size)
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
	public static SKTypeface? Load(Stream stream)
	{
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		using var data = SKData.CreateCopy(memory.ToArray());
		return SKTypeface.FromData(data);
	}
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
public sealed record SkiaRasterGlyph(SKImage Image, float Advance, float Ascent, float Scale);

/// <summary>MAUI's IFontRegistrar for the Skia backend: fonts added in ConfigureFonts become Skia typefaces.</summary>
public sealed class SkiaFontRegistrar : IFontRegistrar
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
			Add(SkiaFonts.Load(file), filename, alias);
			return;
		}

		// Remember the names now so text asks for this family; the font arrives when the host has fetched it.
		Remember(filename, alias);
		SkiaFonts.AddPending(LoadAsync(filename, alias), alias, filename, Path.GetFileNameWithoutExtension(filename));
	}

	async Task LoadAsync(string filename, string? alias)
	{
		try
		{
			var loader = SkiaFonts.AssetLoader;
			using var stream = loader is null ? null : await loader(filename);
			if (stream is null)
			{
				Console.Error.WriteLine($"[maui-skia] Font '{filename}' was not found.");
				return;
			}
			Add(SkiaFonts.Load(stream), filename, alias);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-skia] Font '{filename}' failed to load: {ex.Message}");
		}
	}

	void Add(SKTypeface? typeface, string filename, string? alias)
	{
		Remember(filename, alias);
		if (typeface is null)
		{
			Console.Error.WriteLine($"[maui-skia] '{filename}' is not a font Skia can read.");
			return;
		}
		SkiaFonts.AddFont(typeface, alias, filename, Path.GetFileNameWithoutExtension(filename));
	}

	void Remember(string filename, string? alias)
	{
		var name = string.IsNullOrWhiteSpace(alias) ? Path.GetFileNameWithoutExtension(filename) : alias;
		_names[filename] = name;
		_names[name] = name;
	}

	public string? GetFont(string font) => _names.TryGetValue(font, out var name) ? name : null;
}

public sealed class SkiaFontManager : IFontManager
{
	public const double DefaultSize = 14;

	public double DefaultFontSize => SkiaTheme.Current.FontSize > 0 ? SkiaTheme.Current.FontSize : DefaultSize;

	public double GetFontSize(Font font) => font.Size > 0 && double.IsFinite(font.Size) ? font.Size : DefaultFontSize;
}

#pragma warning disable CS0612, CS0618 // IFontNamedSizeService is obsolete but Controls still resolves it for named sizes.
internal sealed class SkiaFontNamedSizeService : Microsoft.Maui.Controls.Internals.IFontNamedSizeService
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
		_ => SkiaFontManager.DefaultSize,
	};
}
#pragma warning restore CS0612, CS0618
