using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using static Platform.Maui.Themes.Definitions.ThemePlatform;

namespace Platform.Maui.Themes.Definitions;

/// <summary>
/// Apple's iOS (Human Interface Guidelines): the system colors, grouped backgrounds, the Dynamic Type ramp at its
/// default size, rounded-rect buttons, and on the drawn backends UIKit's own controls (UISwitch, round check box,
/// rounded-rect fields, capsule search field).
/// </summary>
static class CupertinoTheme
{
	public static MauiTheme Create() => new()
	{
		Id = "cupertino",
		Name = "Cupertino",
		Description = "Apple's iOS look: system blue, grouped backgrounds, a green UISwitch, San Francisco.",
		Typography = SystemOrInter(IsApple) with
		{
			// Large Title, Title 1, Title 3, Headline, Body, Footnote.
			Display = new(34, true),
			Headline = new(28, true),
			Title = new(20, true),
			Subtitle = new(17, true),
			Body = new(17),
			Caption = new(13),
			Button = new(17, true),
		},
		Shape = new()
		{
			ButtonRadius = 12,
			ButtonPadding = new Thickness(20, 12),
			ButtonMinHeight = 44,
			CardRadius = 10,
			CardPadding = new Thickness(16, 12),
			ControlRadius = 10,
			ControlHeight = 44,
			DividerThickness = 0.5,
		},
		Light = new(
			new ThemePalette
			{
				// systemGroupedBackground, secondarySystemGroupedBackground, systemGray5/6.
				Background = Hex("#F2F2F7"),
				Surface = Hex("#FFFFFF"),
				SurfaceContainer = Hex("#FFFFFF"),
				SurfaceVariant = Hex("#E5E5EA"),
				OnSurface = Hex("#000000"),
				// secondaryLabel (#3C3C43 at 60%) over white.
				OnSurfaceVariant = Hex("#8A8A8E"),
				Outline = Hex("#C7C7CC"),
				OutlineVariant = Hex("#C6C6C8"),
				Primary = Hex("#007AFF"),
				OnPrimary = Hex("#FFFFFF"),
				// The tinted button: system blue at 15%.
				PrimaryContainer = Hex("#D9EBFF"),
				OnPrimaryContainer = Hex("#007AFF"),
				Secondary = Hex("#5856D6"),
				OnSecondary = Hex("#FFFFFF"),
				Error = Hex("#FF3B30"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#34C759"),
				Warning = Hex("#FF9500"),
				Scrim = Colors.Black.WithAlpha(0.4f),
				NavigationBar = Hex("#F9F9F9"),
				OnNavigationBar = Hex("#000000"),
				TabBar = Hex("#F9F9F9"),
				TabBarUnselected = Hex("#8E8E93"),
				SwitchOn = Hex("#34C759"),
				SwitchThumb = Colors.White,
				ActivityIndicator = Hex("#8E8E93"),
			},
			new ThemeControls { BaseLook = ThemeLook.Cupertino }),
		Dark = new(
			new ThemePalette
			{
				Background = Hex("#000000"),
				Surface = Hex("#1C1C1E"),
				SurfaceContainer = Hex("#1C1C1E"),
				SurfaceVariant = Hex("#2C2C2E"),
				OnSurface = Hex("#FFFFFF"),
				// secondaryLabel (#EBEBF5 at 60%) over black.
				OnSurfaceVariant = Hex("#8D8D93"),
				Outline = Hex("#48484A"),
				OutlineVariant = Hex("#38383A"),
				Primary = Hex("#0A84FF"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#0A2A4D"),
				OnPrimaryContainer = Hex("#409CFF"),
				Secondary = Hex("#5E5CE6"),
				OnSecondary = Hex("#FFFFFF"),
				Error = Hex("#FF453A"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#30D158"),
				Warning = Hex("#FF9F0A"),
				Scrim = Colors.Black.WithAlpha(0.6f),
				NavigationBar = Hex("#161616"),
				OnNavigationBar = Hex("#FFFFFF"),
				TabBar = Hex("#161616"),
				TabBarUnselected = Hex("#8D8D93"),
				SwitchOn = Hex("#30D158"),
				SwitchThumb = Colors.White,
				ActivityIndicator = Hex("#8D8D93"),
			},
			new ThemeControls { BaseLook = ThemeLook.Cupertino }),
	};
}
