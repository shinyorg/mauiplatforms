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
		FontsChanged?.Invoke(null, EventArgs.Empty);
	}

	/// <summary>The typeface for a MAUI family name, weight and slant.</summary>
	public static SKTypeface Resolve(string? family, int weight, bool italic)
	{
		family = Normalize(family) ?? Normalize(SkiaTheme.Current.FontFamily) ?? DefaultFamily;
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

		SKTypeface? result = Fallbacks.FirstOrDefault(f => f.ContainsGlyph(codepoint));
		if (result is null)
		{
			var style = new SKFontStyle(weight, (int)SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
			result = SKFontManager.Default.MatchCharacter(null, style, null, codepoint);
		}
		CharacterFallbacks[key] = result;
		return result;
	}

	/// <summary>The color emoji typeface, if one is loaded or on the system (null in the browser, where the host draws emoji).</summary>
	public static SKTypeface? ResolveEmoji(int weight, bool italic) => ResolveCharacter(0x1F600, weight, italic);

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

	/// <summary>Loads a typeface from a stream, or null when the data isn't a font.</summary>
	public static SKTypeface? Load(Stream stream)
	{
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		using var data = SKData.CreateCopy(memory.ToArray());
		return SKTypeface.FromData(data);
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
