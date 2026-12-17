using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using static Platform.Maui.Themes.Definitions.ThemePlatform;

namespace Platform.Maui.Themes.Definitions;

/// <summary>
/// Google's Material 3 with its baseline scheme (seed #6750A4): tonal surfaces, pill buttons, the M3 type scale in
/// Roboto, and on the drawn backends the Material controls with M3 outlined text fields and a filled search bar.
/// </summary>
static class MaterialTheme
{
	public static MauiTheme Create() => new()
	{
		Id = "material",
		Name = "Material 3",
		Description = "Google's Material You baseline: tonal purple, pill buttons, outlined fields, Roboto.",
		Typography = ThemeTypography.Roboto with
		{
			// Display Small, Headline Medium, Title Large, Title Medium, Body Large, Body Small, Label Large.
			Display = new(36),
			Headline = new(28),
			Title = new(22),
			Subtitle = new(16, true),
			Body = new(16),
			Caption = new(12),
			Button = new(14, true),
		},
		Shape = new()
		{
			ButtonRadius = 20,
			ButtonPadding = new Thickness(24, 10),
			ButtonMinHeight = 40,
			CardRadius = 12,
			ControlRadius = 12,
			ControlHeight = 40,
		},
		Light = new(
			new ThemePalette
			{
				Background = Hex("#FEF7FF"),
				Surface = Hex("#FEF7FF"),
				SurfaceContainer = Hex("#F3EDF7"),
				SurfaceVariant = Hex("#E6E0E9"),
				OnSurface = Hex("#1D1B20"),
				OnSurfaceVariant = Hex("#49454F"),
				Outline = Hex("#79747E"),
				OutlineVariant = Hex("#CAC4D0"),
				Primary = Hex("#6750A4"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#EADDFF"),
				OnPrimaryContainer = Hex("#4F378B"),
				Secondary = Hex("#625B71"),
				OnSecondary = Hex("#FFFFFF"),
				Error = Hex("#B3261E"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#386A20"),
				Warning = Hex("#7D5700"),
				Scrim = Colors.Black.WithAlpha(0.32f),
				NavigationBar = Hex("#FEF7FF"),
				OnNavigationBar = Hex("#1D1B20"),
				TabBar = Hex("#F3EDF7"),
				TabBarSelected = Hex("#4A4458"),
				TabBarUnselected = Hex("#49454F"),
			},
			Controls(dark: false)),
		Dark = new(
			new ThemePalette
			{
				Background = Hex("#141218"),
				Surface = Hex("#141218"),
				SurfaceContainer = Hex("#211F26"),
				SurfaceVariant = Hex("#36343B"),
				OnSurface = Hex("#E6E0E9"),
				OnSurfaceVariant = Hex("#CAC4D0"),
				Outline = Hex("#938F99"),
				OutlineVariant = Hex("#49454F"),
				Primary = Hex("#D0BCFF"),
				OnPrimary = Hex("#381E72"),
				PrimaryContainer = Hex("#4F378B"),
				OnPrimaryContainer = Hex("#EADDFF"),
				Secondary = Hex("#CCC2DC"),
				OnSecondary = Hex("#332D41"),
				Error = Hex("#F2B8B5"),
				OnError = Hex("#601410"),
				Success = Hex("#9CD67D"),
				Warning = Hex("#F8BD2A"),
				Scrim = Colors.Black.WithAlpha(0.32f),
				NavigationBar = Hex("#141218"),
				OnNavigationBar = Hex("#E6E0E9"),
				TabBar = Hex("#211F26"),
				TabBarSelected = Hex("#E8DEF8"),
				TabBarUnselected = Hex("#CAC4D0"),
			},
			Controls(dark: true)),
	};

	// The Material controls with M3's outlined text field (4 px corners, 56 tall, 16 in) and its search bar (a 56 tall
	// capsule on surfaceContainerHigh with the magnifying glass 28 in).
	static ThemeControls Controls(bool dark)
	{
		var outlined = new ThemeFieldFrame
		{
			Kind = ThemeFieldFrameKind.Outline,
			CornerRadius = 4,
			Padding = new Thickness(16, 14),
			MinHeight = 56,
		};
		return new ThemeControls
		{
			BaseLook = ThemeLook.Material,
			EntryFrame = outlined,
			EditorFrame = outlined with { Padding = new Thickness(16) },
			PickerFrame = outlined with { Padding = null },
			SearchBarFrame = new ThemeFieldFrame
			{
				Kind = ThemeFieldFrameKind.Filled,
				Width = 0,
				CornerRadius = 28,
				Fill = dark ? Hex("#2B2930") : Hex("#ECE6F0"),
				Padding = new Thickness(56, 16, 16, 16),
				MinHeight = 56,
				IconCenter = 28,
				IconColor = dark ? Hex("#CAC4D0") : Hex("#49454F"),
			},
		};
	}
}
