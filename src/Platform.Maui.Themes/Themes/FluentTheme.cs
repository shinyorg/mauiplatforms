using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using static Platform.Maui.Themes.Definitions.ThemePlatform;

namespace Platform.Maui.Themes.Definitions;

/// <summary>
/// Microsoft's Fluent 2 as Windows 11 (WinUI 3) draws it: the default Windows accent, Mica-like backgrounds, 4 px
/// control corners and 8 px overlays, the Windows type ramp, compact 32 px controls; on the drawn backends WinUI's
/// toggle switch (40 x 20, outlined while off), 20 px check boxes and outlined text boxes.
/// </summary>
static class FluentTheme
{
	public static MauiTheme Create() => new()
	{
		Id = "fluent",
		Name = "Fluent 2",
		Description = "Microsoft's Windows 11 look: the Windows accent, 4 px corners, compact controls, Segoe UI.",
		Typography = SystemOrInter(IsWindows) with
		{
			// Title Large, Title, Subtitle, Body Strong, Body, Caption.
			Display = new(40, true),
			Headline = new(28, true),
			Title = new(20, true),
			Subtitle = new(14, true),
			Body = new(14),
			Caption = new(12),
			Button = new(14),
		},
		Shape = new()
		{
			ButtonRadius = 4,
			ButtonPadding = new Thickness(12, 5),
			ButtonMinHeight = 32,
			CardRadius = 8,
			CardStroke = true,
			ControlRadius = 8,
			ControlHeight = 32,
		},
		Light = new(
			new ThemePalette
			{
				// Mica (base), card background, subtle fill.
				Background = Hex("#F3F3F3"),
				Surface = Hex("#FFFFFF"),
				SurfaceContainer = Hex("#FBFBFB"),
				SurfaceVariant = Hex("#EBEBEB"),
				OnSurface = Hex("#1B1B1B"),
				OnSurfaceVariant = Hex("#5F5F5F"),
				Outline = Hex("#8A8A8A"),
				OutlineVariant = Hex("#E5E5E5"),
				Primary = Hex("#005FB8"),
				OnPrimary = Hex("#FFFFFF"),
				PrimaryContainer = Hex("#E0EEF9"),
				OnPrimaryContainer = Hex("#003E73"),
				Secondary = Hex("#5F5F5F"),
				OnSecondary = Hex("#FFFFFF"),
				Error = Hex("#C42B1C"),
				OnError = Hex("#FFFFFF"),
				Success = Hex("#0F7B0F"),
				Warning = Hex("#9D5D00"),
				Scrim = Colors.Black.WithAlpha(0.3f),
				NavigationBar = Hex("#F3F3F3"),
				OnNavigationBar = Hex("#1B1B1B"),
				TabBar = Hex("#F3F3F3"),
			},
			Controls(dark: false)),
		Dark = new(
			new ThemePalette
			{
				Background = Hex("#202020"),
				Surface = Hex("#2C2C2C"),
				SurfaceContainer = Hex("#2B2B2B"),
				SurfaceVariant = Hex("#383838"),
				OnSurface = Hex("#FFFFFF"),
				OnSurfaceVariant = Hex("#CFCFCF"),
				Outline = Hex("#9A9A9A"),
				OutlineVariant = Hex("#3D3D3D"),
				Primary = Hex("#60CDFF"),
				OnPrimary = Hex("#000000"),
				PrimaryContainer = Hex("#0F3A57"),
				OnPrimaryContainer = Hex("#99EBFF"),
				Secondary = Hex("#CFCFCF"),
				OnSecondary = Hex("#000000"),
				Error = Hex("#FF99A4"),
				OnError = Hex("#000000"),
				Success = Hex("#6CCB5F"),
				Warning = Hex("#FCE100"),
				Scrim = Colors.Black.WithAlpha(0.5f),
				NavigationBar = Hex("#202020"),
				OnNavigationBar = Hex("#FFFFFF"),
				TabBar = Hex("#202020"),
			},
			Controls(dark: true)),
	};

	static ThemeControls Controls(bool dark)
	{
		var textBox = new ThemeFieldFrame
		{
			Kind = ThemeFieldFrameKind.Outline,
			CornerRadius = 4,
			Color = dark ? Hex("#3F3F3F") : Hex("#D9D9D9"),
			Fill = dark ? Hex("#2D2D2D") : Hex("#FFFFFF"),
			Padding = new Thickness(11, 6),
			MinHeight = 32,
		};
		return new ThemeControls
		{
			BaseLook = ThemeLook.Drawn,
			CheckBoxShape = ThemeCheckBoxShape.Square,
			CheckBoxSize = 20,
			CheckBoxViewSize = 32,
			CheckBoxHalo = false,
			CheckBoxUncheckedColor = dark ? Hex("#9A9A9A") : Hex("#8A8A8A"),
			// WinUI's ToggleSwitch: outlined with a small dark knob while off, the accent with a light knob when on.
			SwitchShape = ThemeSwitchShape.Material,
			SwitchWidth = 40,
			SwitchHeight = 20,
			SwitchOffColor = Colors.Transparent,
			NavigationBarSeparator = false,
			EntryFrame = textBox,
			EditorFrame = textBox with { Padding = new Thickness(11, 8) },
			PickerFrame = textBox with { Padding = null },
			SearchBarFrame = textBox with { Padding = new Thickness(34, 6, 11, 6), IconCenter = 17 },
			HoverOpacity = 0.05,
			PressedOpacity = 0.1,
		};
	}
}
