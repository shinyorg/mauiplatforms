using Microsoft.Maui;
using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes.Definitions;

/// <summary>
/// An accessibility theme in the spirit of Windows' contrast themes: black on white with a deep blue accent, or white
/// on black with yellow; every edge 2 px in the text color, larger text, 44 px targets, strong hover and press layers.
/// It is its own high-contrast variant.
/// </summary>
static class HighContrastTheme
{
	public static MauiTheme Create()
	{
		var light = new ThemeVariant(
			new ThemePalette
			{
				Background = Hex("#FFFFFF"),
				Surface = Hex("#FFFFFF"),
				SurfaceContainer = Hex("#FFFFFF"),
				SurfaceVariant = Hex("#D6D6D6"),
				OnSurface = Hex("#000000"),
				OnSurfaceVariant = Hex("#1A1A1A"),
				Outline = Hex("#000000"),
				OutlineVariant = Hex("#000000"),
				Primary = Hex("#0000C8"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#E0E4FF"),
				OnPrimaryContainer = Hex("#000080"),
				Secondary = Hex("#6B00B3"),
				OnSecondary = Hex("#FFFFFF"),
				Error = Hex("#B00000"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#006400"),
				Warning = Hex("#7A4A00"),
				Scrim = Colors.Black.WithAlpha(0.8f),
				NavigationBar = Hex("#FFFFFF"),
				OnNavigationBar = Hex("#000000"),
				TabBar = Hex("#FFFFFF"),
				TabBarSelected = Hex("#0000C8"),
				TabBarUnselected = Hex("#000000"),
			},
			Controls(dark: false));
		var dark = new ThemeVariant(
			new ThemePalette
			{
				Background = Hex("#000000"),
				Surface = Hex("#000000"),
				SurfaceContainer = Hex("#000000"),
				SurfaceVariant = Hex("#3A3A3A"),
				OnSurface = Hex("#FFFFFF"),
				OnSurfaceVariant = Hex("#F0F0F0"),
				Outline = Hex("#FFFFFF"),
				OutlineVariant = Hex("#FFFFFF"),
				Primary = Hex("#FFFF00"),
				OnPrimary = Hex("#000000"),
				PrimaryContainer = Hex("#333300"),
				OnPrimaryContainer = Hex("#FFFF00"),
				Secondary = Hex("#00FFFF"),
				OnSecondary = Hex("#000000"),
				Error = Hex("#FF6B6B"),
				OnError = Hex("#000000"),
				Success = Hex("#3FF23F"),
				Warning = Hex("#FFB000"),
				Scrim = Colors.Black.WithAlpha(0.85f),
				NavigationBar = Hex("#000000"),
				OnNavigationBar = Hex("#FFFFFF"),
				TabBar = Hex("#000000"),
				TabBarSelected = Hex("#FFFF00"),
				TabBarUnselected = Hex("#FFFFFF"),
			},
			Controls(dark: true));

		return new MauiTheme
		{
			Id = "high-contrast",
			Name = "High Contrast",
			Description = "Black and white, 2 px edges, larger text and 44 px targets; yellow accents in the dark.",
			Typography = ThemeTypography.System with
			{
				Display = new(34, true),
				Headline = new(28, true),
				Title = new(22, true),
				Subtitle = new(18, true),
				Body = new(17),
				Caption = new(14),
				Button = new(17, true),
			},
			Shape = new()
			{
				ButtonRadius = 4,
				ButtonPadding = new Thickness(18, 10),
				ButtonMinHeight = 44,
				BorderWidth = 2,
				CardRadius = 4,
				CardStroke = true,
				ControlRadius = 4,
				ControlHeight = 44,
				FocusRingWidth = 3,
				DividerThickness = 2,
			},
			Light = light,
			Dark = dark,
			HighContrastLight = light,
			HighContrastDark = dark,
		};
	}

	static Color Hex(string hex) => Color.FromArgb(hex);

	static ThemeControls Controls(bool dark)
	{
		var ink = dark ? Colors.White : Colors.Black;
		var field = new ThemeFieldFrame
		{
			Kind = ThemeFieldFrameKind.Outline,
			CornerRadius = 4,
			Width = 2,
			Color = ink,
			Fill = dark ? Colors.Black : Colors.White,
			Padding = new Thickness(12, 10),
			MinHeight = 44,
		};
		return new ThemeControls
		{
			BaseLook = ThemeLook.Drawn,
			CheckBoxShape = ThemeCheckBoxShape.Square,
			CheckBoxSize = 20,
			CheckBoxViewSize = 44,
			CheckBoxUncheckedColor = ink,
			SwitchShape = ThemeSwitchShape.Material,
			SwitchOffColor = dark ? Colors.Black : Colors.White,
			EntryFrame = field,
			EditorFrame = field,
			PickerFrame = field with { Padding = null },
			SearchBarFrame = field with { Padding = new Thickness(40, 10, 12, 10), IconCenter = 20, IconColor = ink },
			HoverOpacity = 0.16,
			PressedOpacity = 0.28,
		};
	}
}
