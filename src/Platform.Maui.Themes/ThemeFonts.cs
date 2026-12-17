using Microsoft.Maui.Hosting;

namespace Platform.Maui.Themes;

/// <summary>
/// The fonts the themes embed: Inter (Adwaita, and the Apple and Microsoft themes off their own platforms, whose system
/// fonts can't be redistributed) and Roboto (Material). Both are SIL OFL 1.1, subset to Latin, Greek and Cyrillic.
/// </summary>
public static class ThemeFonts
{
	public const string Inter = "ThemeInter";
	public const string InterSemiBold = "ThemeInterSemiBold";
	public const string Roboto = "ThemeRoboto";
	public const string RobotoMedium = "ThemeRobotoMedium";

	/// <summary>Each embedded font: its resource (file) name and the alias the themes use.</summary>
	public static IReadOnlyList<(string File, string Alias)> All { get; } =
	[
		("Inter-Regular.ttf", Inter),
		("Inter-SemiBold.ttf", InterSemiBold),
		("Roboto-Regular.ttf", Roboto),
		("Roboto-Medium.ttf", RobotoMedium),
	];

	/// <summary>
	/// Opens an embedded font by file name (<see cref="All"/>), for a backend that loads fonts from streams (the drawn
	/// backends' bridges); null when there is no such font.
	/// </summary>
	// This library's own manifest resources: no type inspection, trim- and AOT-safe. The drawn backends' zero-reflection
	// rule bans the Assembly type outright, so its only use is here, outside them.
#pragma warning disable RS0030
	public static Stream? Open(string file) => Self.GetManifestResourceStream(file);

	/// <summary>Registers the embedded fonts with MAUI's font registrar (native MAUI and Platform.Maui.Web).</summary>
	internal static void Register(IFontCollection fonts)
	{
		foreach (var (file, alias) in All)
			fonts.AddEmbeddedResourceFont(Self, file, alias);
	}

	static System.Reflection.Assembly Self => typeof(ThemeFonts).Assembly;
#pragma warning restore RS0030
}

/// <summary>Registration of the themes.</summary>
public static class ThemesHostBuilderExtensions
{
	/// <summary>
	/// Registers the themes' fonts. Then apply a theme where the app is created: <c>MauiThemes.Apply(MauiThemes.Material)</c>
	/// in the App constructor. On a drawn backend call its bridge instead (UseSkiaThemes, UseImpellerThemes,
	/// UseMauiGraphicsThemes), which loads the fonts into that backend.
	/// </summary>
	/// <param name="registerFonts">False when something else loads <see cref="ThemeFonts"/> (a drawn backend's bridge).</param>
	public static MauiAppBuilder UseMauiThemes(this MauiAppBuilder builder, bool registerFonts = true)
	{
		if (registerFonts)
			builder.ConfigureFonts(ThemeFonts.Register);
		return builder;
	}
}
