using Microsoft.Maui.Controls;

namespace Platform.Maui.Themes;

/// <summary>One step of a type ramp: a size, whether it uses the emphasis face, and its tracking.</summary>
public sealed record ThemeFont(double Size, bool Emphasis = false, double CharacterSpacing = 0);

/// <summary>
/// A theme's type: the font families and the ramp the Label style classes use (Display, Headline, Title, Subtitle,
/// Body, Caption). A family of "" is the platform's own font (San Francisco on Apple, Segoe on Windows, Roboto on
/// Android); the embedded families are registered by UseMauiThemes (<see cref="ThemeFonts"/>).
/// </summary>
public sealed record ThemeTypography
{
	/// <summary>The text face; "" is the platform's font.</summary>
	public string FontFamily { get; init; } = "";

	/// <summary>The face for emphasized steps (titles, buttons); "" is the platform's font.</summary>
	public string EmphasisFontFamily { get; init; } = "";

	/// <summary>
	/// How emphasized steps get their weight: <see cref="FontAttributes.Bold"/> when the emphasis face is the same family
	/// as the text (the platform's font), none when it is its own weight (Roboto Medium, Inter SemiBold).
	/// </summary>
	public FontAttributes EmphasisAttributes { get; init; } = FontAttributes.Bold;

	public ThemeFont Display { get; init; } = new(34, true);
	public ThemeFont Headline { get; init; } = new(28, true);
	public ThemeFont Title { get; init; } = new(20, true);
	public ThemeFont Subtitle { get; init; } = new(16, true);
	public ThemeFont Body { get; init; } = new(15);
	public ThemeFont Caption { get; init; } = new(12);
	public ThemeFont Button { get; init; } = new(15, true);

	/// <summary>Button text casing (Material 2 used capitals; every theme here keeps the text as written).</summary>
	public TextTransform ButtonTextTransform { get; init; } = TextTransform.None;

	/// <summary>The family a step is drawn in.</summary>
	public string FamilyOf(ThemeFont font) => font.Emphasis ? EmphasisFontFamily : FontFamily;

	/// <summary>The attributes a step is drawn with.</summary>
	public FontAttributes AttributesOf(ThemeFont font) => font.Emphasis ? EmphasisAttributes : FontAttributes.None;

	/// <summary>Inter, with Inter SemiBold for emphasis.</summary>
	public static ThemeTypography Inter => new()
	{
		FontFamily = ThemeFonts.Inter,
		EmphasisFontFamily = ThemeFonts.InterSemiBold,
		EmphasisAttributes = FontAttributes.None,
	};

	/// <summary>Roboto, with Roboto Medium for emphasis.</summary>
	public static ThemeTypography Roboto => new()
	{
		FontFamily = ThemeFonts.Roboto,
		EmphasisFontFamily = ThemeFonts.RobotoMedium,
		EmphasisAttributes = FontAttributes.None,
	};

	/// <summary>The platform's font, bold for emphasis.</summary>
	public static ThemeTypography System => new();
}
