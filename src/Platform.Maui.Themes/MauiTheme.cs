namespace Platform.Maui.Themes;

/// <summary>One variant of a theme: its colors and how the drawn backends draw its controls.</summary>
public sealed record ThemeVariant(ThemePalette Palette, ThemeControls Controls);

/// <summary>
/// A full theme: light and dark colors, a type ramp, shapes, and the drawn backends' control look. Apply one with
/// <see cref="MauiThemes.Apply"/>; the built-in ones are on <see cref="MauiThemes"/>. A theme of your own is a
/// <c>new MauiTheme { ... }</c>, or a built-in one changed with <c>with</c> (another accent, another font).
/// </summary>
public sealed record MauiTheme
{
	/// <summary>A stable id to save the choice under ("cupertino", "material", ...).</summary>
	public required string Id { get; init; }
	public required string Name { get; init; }
	public string Description { get; init; } = "";

	public required ThemeVariant Light { get; init; }
	public required ThemeVariant Dark { get; init; }

	/// <summary>The drawn backends' variants under the system's increased contrast; null derives them (<see cref="ThemePalette.WithIncreasedContrast"/>).</summary>
	public ThemeVariant? HighContrastLight { get; init; }
	public ThemeVariant? HighContrastDark { get; init; }

	public ThemeTypography Typography { get; init; } = ThemeTypography.System;
	public ThemeShape Shape { get; init; } = new();

	/// <summary>The light or dark variant.</summary>
	public ThemeVariant Variant(bool dark) => dark ? Dark : Light;

	/// <summary>The variant under increased contrast: the theme's own, else one derived from <see cref="Variant"/>.</summary>
	public ThemeVariant HighContrastVariant(bool dark)
		=> (dark ? HighContrastDark : HighContrastLight)
			?? Variant(dark) with { Palette = Variant(dark).Palette.WithIncreasedContrast() };

	public override string ToString() => Name;
}
