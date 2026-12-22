using System.Runtime.CompilerServices;
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Text;

namespace Platform.Maui.Graphics.Tests.Text;

/// <summary>
/// The test font (Open Sans, copied next to the tests). The core has no system fonts of its own (a host sets
/// <see cref="MgFonts.Provider"/>), so the tests register it as an app font and as the fallback every view without
/// a family resolves to, and set <see cref="TestFontProvider"/> for the system fonts a few tests look for (an Arabic,
/// Hebrew or Devanagari font, a font that kerns). HarfBuzz reads them; no platform canvas is touched.
/// </summary>
static class TestFonts
{
	public const string OpenSans = "TestOpenSans";

	static readonly Lazy<Typeface> OpenSansTypeface = new(() =>
	{
		var path = Path.Combine(AppContext.BaseDirectory, "Fonts", "OpenSans-Regular.ttf");
		var typeface = Typeface.FromFile(path) ?? throw new InvalidOperationException("OpenSans-Regular.ttf is missing from the test output.");
		MgFonts.AddFont(typeface, OpenSans);
		MgFonts.AddFallback(typeface);
		MgFonts.Provider = new TestFontProvider();
		return typeface;
	});

	/// <summary>
	/// Registers the fonts before any test runs: a test that lays out text without asking for the test font (a text
	/// box's caret moves) would otherwise find no font at all when it happens to run first.
	/// </summary>
	[ModuleInitializer]
	internal static void Register() => _ = OpenSansFace;

	/// <summary>Registers the font (once).</summary>
	public static Typeface OpenSansFace => OpenSansTypeface.Value;

	public static TextStyle Style(float size = 20)
	{
		_ = OpenSansFace;
		return new() { FontFamily = OpenSans, FontSize = size, Color = RenderColors.Black };
	}

	/// <summary>A system typeface that covers <paramref name="codepoint"/>, or null on a host without one.</summary>
	public static Typeface? ForCharacter(int codepoint)
	{
		_ = OpenSansFace;
		return MgFonts.Provider?.MatchCharacter(codepoint, 400, false);
	}

	/// <summary>A system typeface of <paramref name="family"/>, or null on a host without it.</summary>
	public static Typeface? ForFamily(string family)
	{
		_ = OpenSansFace;
		return MgFonts.Provider?.MatchFamily(family, 400, false);
	}

	public static TextLayout Layout(string text, bool rtl = false, float maxWidth = float.PositiveInfinity)
	{
		_ = OpenSansFace;
		return new TextLayout(text, Style(), new TextLayoutOptions
		{
			IsRightToLeft = rtl,
			MaxWidth = maxWidth,
			LineBreakMode = float.IsFinite(maxWidth) ? Microsoft.Maui.LineBreakMode.WordWrap : Microsoft.Maui.LineBreakMode.NoWrap,
		});
	}
}

/// <summary>
/// The host's fonts for the tests, from a short list of well-known font files (macOS, Linux, Windows) rather than a scan
/// of every font on the machine. A family resolves only by name, never to a default: a view without a family keeps the
/// test font, so measurements don't depend on the machine.
/// </summary>
sealed class TestFontProvider : IMgFontProvider
{
	static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

	/// <summary>Files that cover many scripts, in the order a character is looked for in them.</summary>
	static readonly string[] CharacterFiles =
	[
		"/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
		"/System/Library/Fonts/ArialHB.ttc",
		"/System/Library/Fonts/GeezaPro.ttc",
		"/System/Library/Fonts/Kohinoor.ttc",
		"/System/Library/Fonts/Supplemental/DevanagariMT.ttc",
		"/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
		"/usr/share/fonts/truetype/noto/NotoSansArabic-Regular.ttf",
		"/usr/share/fonts/truetype/noto/NotoSansHebrew-Regular.ttf",
		"/usr/share/fonts/truetype/noto/NotoSansDevanagari-Regular.ttf",
		Path.Combine(Windows, "arial.ttf"),
		Path.Combine(Windows, "Nirmala.ttc"),
	];

	static readonly Dictionary<string, string[]> FamilyFiles = new(StringComparer.OrdinalIgnoreCase)
	{
		["Times New Roman"] = ["/System/Library/Fonts/Supplemental/Times New Roman.ttf", Path.Combine(Windows, "times.ttf")],
		["Arial"] = ["/System/Library/Fonts/Supplemental/Arial.ttf", Path.Combine(Windows, "arial.ttf")],
		["Helvetica"] = ["/System/Library/Fonts/Helvetica.ttc"],
		["DejaVu Sans"] = ["/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"],
		// The system UI fonts, variable with an optical size axis.
		[".AppleSystemUIFont"] = ["/System/Library/Fonts/SFNS.ttf"],
		["Segoe UI Variable Text"] = [Path.Combine(Windows, "SegUIVar.ttf")],
	};

	readonly Dictionary<string, Typeface?> _files = new();
	readonly Dictionary<int, Typeface?> _characters = new();

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		if (family is null || !FamilyFiles.TryGetValue(family, out var paths))
			return null;
		return paths.Select(Load).FirstOrDefault(t => t is not null);
	}

	public Typeface? MatchCharacter(int codepoint, int weight, bool italic)
	{
		if (_characters.TryGetValue(codepoint, out var cached))
			return cached;
		var result = CharacterFiles.Select(Load).FirstOrDefault(t => t?.ContainsGlyph(codepoint) == true);
		_characters[codepoint] = result;
		return result;
	}

	Typeface? Load(string path)
	{
		if (_files.TryGetValue(path, out var cached))
			return cached;
		var typeface = File.Exists(path) ? Typeface.FromFile(path) : null;
		_files[path] = typeface;
		return typeface;
	}
}
