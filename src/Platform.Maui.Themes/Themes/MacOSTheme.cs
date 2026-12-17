using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using static Platform.Maui.Themes.Definitions.ThemePlatform;

namespace Platform.Maui.Themes.Definitions;

/// <summary>
/// macOS (AppKit): the desktop Apple look rather than iOS's. The system colors, a 13 pt body, small push buttons with
/// 6 px corners, and on the drawn backends NSSwitch (38 x 22 in the accent color), 14 px check boxes, bezelled text
/// fields with an accent focus edge, and pop-up buttons.
/// </summary>
static class MacOSTheme
{
	public static MauiTheme Create() => new()
	{
		Id = "macos",
		Name = "macOS",
		Description = "The desktop Apple look: smaller controls, an accent-blue switch, a 13 pt body.",
		Typography = SystemOrInter(IsApple) with
		{
			// Large Title, Title 1, Title 3, Headline, Body, Caption 1.
			Display = new(26, true),
			Headline = new(22, true),
			Title = new(15, true),
			Subtitle = new(13, true),
			Body = new(13),
			Caption = new(11),
			Button = new(13),
		},
		Shape = new()
		{
			ButtonRadius = 6,
			ButtonPadding = new Thickness(14, 4),
			ButtonMinHeight = 24,
			CardRadius = 10,
			CardStroke = true,
			ControlRadius = 6,
			ControlHeight = 24,
			FocusRingWidth = 3,
		},
		Light = new(
			new ThemePalette
			{
				// windowBackgroundColor, controlBackgroundColor, quaternarySystemFill.
				Background = Hex("#ECECEC"),
				Surface = Hex("#FFFFFF"),
				SurfaceContainer = Hex("#F6F6F6"),
				SurfaceVariant = Hex("#E2E2E2"),
				OnSurface = Hex("#262626"),
				OnSurfaceVariant = Hex("#808080"),
				Outline = Hex("#C1C1C1"),
				OutlineVariant = Hex("#D9D9D9"),
				Primary = Hex("#007AFF"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#DCEBFE"),
				OnPrimaryContainer = Hex("#0063E1"),
				Secondary = Hex("#808080"),
				OnSecondary = Hex("#FFFFFF"),
				Error = Hex("#FF3B30"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#28CD41"),
				Warning = Hex("#FF9500"),
				Scrim = Colors.Black.WithAlpha(0.25f),
				NavigationBar = Hex("#E8E8E8"),
				OnNavigationBar = Hex("#262626"),
				TabBar = Hex("#E8E8E8"),
				SwitchOn = Hex("#007AFF"),
				SwitchThumb = Colors.White,
				ActivityIndicator = Hex("#808080"),
			},
			Controls(dark: false)),
		Dark = new(
			new ThemePalette
			{
				Background = Hex("#1E1E1E"),
				Surface = Hex("#2D2D2D"),
				SurfaceContainer = Hex("#282828"),
				SurfaceVariant = Hex("#3A3A3A"),
				OnSurface = Hex("#DFDFDF"),
				OnSurfaceVariant = Hex("#9A9A9A"),
				Outline = Hex("#5A5A5A"),
				OutlineVariant = Hex("#3D3D3D"),
				Primary = Hex("#0A84FF"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#0F3460"),
				OnPrimaryContainer = Hex("#6CB4FF"),
				Secondary = Hex("#9A9A9A"),
				OnSecondary = Hex("#000000"),
				Error = Hex("#FF453A"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#32D74B"),
				Warning = Hex("#FF9F0A"),
				Scrim = Colors.Black.WithAlpha(0.4f),
				NavigationBar = Hex("#2A2A2A"),
				OnNavigationBar = Hex("#DFDFDF"),
				TabBar = Hex("#2A2A2A"),
				SwitchOn = Hex("#0A84FF"),
				SwitchThumb = Colors.White,
				ActivityIndicator = Hex("#9A9A9A"),
			},
			Controls(dark: true)),
	};

	static ThemeControls Controls(bool dark)
	{
		var textField = new ThemeFieldFrame
		{
			Kind = ThemeFieldFrameKind.Outline,
			CornerRadius = 5,
			Color = dark ? Hex("#5A5A5A") : Hex("#C8C8C8"),
			Fill = dark ? Hex("#2D2D2D") : Hex("#FFFFFF"),
			Padding = new Thickness(6, 4),
			MinHeight = 24,
		};
		return new ThemeControls
		{
			BaseLook = ThemeLook.Drawn,
			CheckBoxShape = ThemeCheckBoxShape.Square,
			CheckBoxSize = 14,
			CheckBoxViewSize = 22,
			CheckBoxHalo = false,
			CheckBoxUncheckedColor = dark ? Hex("#7A7A7A") : Hex("#B4B4B4"),
			SwitchShape = ThemeSwitchShape.Cupertino,
			SwitchWidth = 38,
			SwitchHeight = 22,
			SwitchThumbWidth = 0,
			SwitchThumbShadow = true,
			SwitchOnColor = dark ? Hex("#0A84FF") : Hex("#007AFF"),
			SwitchOffColor = dark ? Hex("#4A4A4A") : Hex("#E2E2E2"),
			SwitchThumbColor = dark ? Hex("#CACACA") : Colors.White,
			NavigationBarSeparator = true,
			EntryFrame = textField,
			EditorFrame = textField with { Padding = new Thickness(6) },
			// NSPopUpButton: a raised rounded rect that doesn't change on focus.
			PickerFrame = new ThemeFieldFrame
			{
				Kind = ThemeFieldFrameKind.RoundedRect,
				CornerRadius = 6,
				Width = 0.5f,
				Color = dark ? Hex("#6A6A6A") : Hex("#C8C8C8"),
				Fill = dark ? Hex("#5A5A5A") : Hex("#FFFFFF"),
				MinHeight = 24,
			},
			SearchBarFrame = new ThemeFieldFrame
			{
				Kind = ThemeFieldFrameKind.Filled,
				CornerRadius = 6,
				Width = 0.5f,
				Color = dark ? Hex("#4A4A4A") : Hex("#D4D4D4"),
				Fill = dark ? Hex("#323232") : Hex("#F2F2F2"),
				Padding = new Thickness(24, 4, 8, 4),
				MinHeight = 24,
				IconCenter = 13,
			},
			HoverOpacity = 0.05,
			PressedOpacity = 0.1,
		};
	}
}
