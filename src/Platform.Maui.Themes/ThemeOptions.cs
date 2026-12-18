using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes;

/// <summary>
/// A theme of your own in a few choices, for <see cref="MauiThemes.Create"/>: a built-in theme to start from and what to
/// change on it. Anything left null keeps the base theme's. The rest follows from these for light, dark and increased
/// contrast: the text colors on each fill, tonal containers, the accent everywhere the base used its own (tabs,
/// switches, check boxes, sliders), field and card corners.
/// </summary>
public sealed record ThemeOptions
{
	/// <summary>A stable id to save the choice under, such as "contoso". Lower case, no spaces.</summary>
	public required string Id { get; init; }

	/// <summary>The name a theme picker shows.</summary>
	public required string Name { get; init; }

	public string Description { get; init; } = "";

	/// <summary>
	/// The built-in theme this one starts from (null: <see cref="MauiThemes.Material"/>). It brings the shapes, type ramp,
	/// neutral colors and the drawn backends' control look: Cupertino for iOS-style controls, Material for Android's,
	/// Fluent, Adwaita and macOS for their desktops.
	/// </summary>
	public MauiTheme? BasedOn { get; init; }

	/// <summary>
	/// The brand color: buttons, links, switches, focus edges, the selected tab. Used as given in light mode; dark mode
	/// gets a lighter tone of it, and both get a tonal container (tonal buttons, selections) and readable text on each.
	/// </summary>
	public Color? Primary { get; init; }

	/// <summary>The second accent (StyleClass Secondary fills); derived like <see cref="Primary"/>.</summary>
	public Color? Secondary { get; init; }

	/// <summary>Errors and destructive buttons.</summary>
	public Color? Error { get; init; }

	/// <summary>
	/// How much of <see cref="Primary"/> to mix into the backgrounds and surfaces, 0 (the base theme's neutrals) to 1;
	/// 0.04 to 0.1 gives a branded tint, as Material You does.
	/// </summary>
	public double SurfaceTint { get; init; }

	/// <summary>
	/// The font for all text (register it with ConfigureFonts under this alias); null keeps the base theme's. "" uses the
	/// platform's font.
	/// </summary>
	public string? FontFamily { get; init; }

	/// <summary>A heavier face for titles and buttons; null uses <see cref="FontFamily"/> with bold.</summary>
	public string? EmphasisFontFamily { get; init; }

	/// <summary>Scales every size of the type ramp (1.1 is 10% larger).</summary>
	public double FontScale { get; init; } = 1;

	/// <summary>
	/// The corner radius of buttons, fields, menus and dialogs (cards get half again); 0 is square, a large value makes
	/// pill buttons. A capsule search field stays a capsule.
	/// </summary>
	public float? CornerRadius { get; init; }

	/// <summary>The drawn backends' control look (switch, check box, field shapes); null keeps the base theme's.</summary>
	public ThemeLook? Look { get; init; }

	/// <summary>A last word on each variant's colors (the palette and whether it is the dark one), for any role not above.</summary>
	public Func<ThemePalette, bool, ThemePalette>? Palette { get; init; }
}
