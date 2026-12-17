using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using static Platform.Maui.Themes.Definitions.ThemePlatform;

namespace Platform.Maui.Themes.Definitions;

/// <summary>
/// GNOME's libadwaita (the GNOME 47 named colors): GNOME blue, flat rounded controls on tinted fills, cards with a
/// hairline, Adwaita Sans (Inter, which it is based on); on the drawn backends GTK's switch (a filled pill), small
/// rounded check boxes and filled entries.
/// </summary>
static class AdwaitaTheme
{
	public static MauiTheme Create() => new()
	{
		Id = "adwaita",
		Name = "Adwaita",
		Description = "GNOME's libadwaita: GNOME blue, flat rounded controls, cards with hairlines, Adwaita Sans.",
		Typography = ThemeTypography.Inter with
		{
			// title-1, title-2, title-4, heading, body, caption.
			Display = new(28, true),
			Headline = new(22, true),
			Title = new(18, true),
			Subtitle = new(15, true),
			Body = new(15),
			Caption = new(12),
			Button = new(15, true),
		},
		Shape = new()
		{
			ButtonRadius = 8,
			ButtonPadding = new Thickness(16, 7),
			ButtonMinHeight = 34,
			CardRadius = 12,
			CardStroke = true,
			ControlRadius = 12,
			ControlHeight = 34,
		},
		Light = new(
			new ThemePalette
			{
				// window_bg, view_bg, card_bg, headerbar_bg.
				Background = Hex("#FAFAFB"),
				Surface = Hex("#FFFFFF"),
				SurfaceContainer = Hex("#FFFFFF"),
				SurfaceVariant = Hex("#E8E8EA"),
				OnSurface = Hex("#323233"),
				OnSurfaceVariant = Hex("#77777A"),
				Outline = Hex("#C0C0C2"),
				OutlineVariant = Hex("#E3E3E5"),
				Primary = Hex("#3584E4"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#DCE8F8"),
				OnPrimaryContainer = Hex("#1C71D8"),
				Secondary = Hex("#77777A"),
				OnSecondary = Hex("#FFFFFF"),
				Error = Hex("#E01B24"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#26A269"),
				Warning = Hex("#AE7B03"),
				Scrim = Colors.Black.WithAlpha(0.3f),
				NavigationBar = Hex("#FFFFFF"),
				OnNavigationBar = Hex("#323233"),
				TabBar = Hex("#FFFFFF"),
				SwitchOn = Hex("#3584E4"),
				SwitchThumb = Colors.White,
			},
			Controls(dark: false)),
		Dark = new(
			new ThemePalette
			{
				Background = Hex("#222226"),
				Surface = Hex("#1D1D20"),
				SurfaceContainer = Hex("#2E2E32"),
				SurfaceVariant = Hex("#3A3A3E"),
				OnSurface = Hex("#FFFFFF"),
				OnSurfaceVariant = Hex("#A6A6A9"),
				Outline = Hex("#5C5C60"),
				OutlineVariant = Hex("#3A3A3E"),
				Primary = Hex("#3584E4"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#1E3A5F"),
				OnPrimaryContainer = Hex("#78AEED"),
				Secondary = Hex("#A6A6A9"),
				OnSecondary = Hex("#000000"),
				Error = Hex("#FF7B63"),
				OnError = Hex("#000000"),
				Success = Hex("#8FF0A4"),
				Warning = Hex("#F8E45C"),
				Scrim = Colors.Black.WithAlpha(0.5f),
				NavigationBar = Hex("#2E2E32"),
				OnNavigationBar = Hex("#FFFFFF"),
				TabBar = Hex("#2E2E32"),
				TabBarSelected = Hex("#78AEED"),
				SwitchOn = Hex("#3584E4"),
				SwitchThumb = Colors.White,
			},
			Controls(dark: true)),
	};

	static ThemeControls Controls(bool dark)
	{
		var entry = new ThemeFieldFrame
		{
			Kind = ThemeFieldFrameKind.Filled,
			Width = 0,
			CornerRadius = 6,
			Fill = dark ? Hex("#3A3A3E") : Hex("#E8E8EA"),
			Padding = new Thickness(9, 7),
			MinHeight = 34,
		};
		return new ThemeControls
		{
			BaseLook = ThemeLook.Drawn,
			CheckBoxShape = ThemeCheckBoxShape.Square,
			CheckBoxSize = 16,
			CheckBoxViewSize = 32,
			CheckBoxHalo = false,
			CheckBoxUncheckedColor = dark ? Hex("#7C7C80") : Hex("#AEAEB0"),
			SwitchShape = ThemeSwitchShape.Cupertino,
			SwitchWidth = 46,
			SwitchHeight = 26,
			SwitchThumbWidth = 0,
			SwitchThumbShadow = true,
			SwitchOnColor = Hex("#3584E4"),
			SwitchOffColor = dark ? Hex("#545458") : Hex("#D6D6D8"),
			SwitchThumbColor = Colors.White,
			NavigationBarSeparator = true,
			EntryFrame = entry,
			EditorFrame = entry with { Padding = new Thickness(9) },
			PickerFrame = entry with { Padding = null },
			SearchBarFrame = entry with { Padding = new Thickness(32, 7, 9, 7), IconCenter = 16 },
			HoverOpacity = 0.05,
			PressedOpacity = 0.12,
		};
	}
}
