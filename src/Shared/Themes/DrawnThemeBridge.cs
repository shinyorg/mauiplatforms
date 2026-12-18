// Compiled into each drawn backend's themes bridge (Platform.Maui.Themes.Skia / .Impeller / .Graphics). The backend's
// types arrive under shared names (BackendTheme, BackendControlStyle, ...) from the project's BackendAliases.cs.
using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;

namespace Platform.Maui.Themes.Drawn;

/// <summary>
/// Keeps a drawn backend's design tokens on the applied <see cref="MauiThemes"/> theme: its colors, radii, sizes, font
/// and control look (switch, check box and field shapes, hover layers), for light, dark and increased contrast.
/// Removing the theme restores the backend's own tokens.
/// </summary>
static class DrawnThemeBridge
{
	static bool s_started;
	static (BackendTheme Light, BackendTheme Dark, BackendTheme HighContrastLight, BackendTheme HighContrastDark)? s_builtIn;
	static MauiTheme? s_synced;

	/// <summary>Registers the fonts and follows the applied theme; once per process.</summary>
	public static void Start()
	{
		if (s_started)
			return;
		s_started = true;
		LoadFonts();
		MapFields();
		MauiThemes.Changed += static (_, _) => Sync();
		Sync();
	}

	/// <summary>
	/// Draws each text and picker field, with its drop-down, calendar or clock, in the theme its style carries
	/// (<see cref="ThemeField"/>): the theme's own frame (outlined, underlined, filled, rounded) and colors, also where
	/// the theme styles only part of the app.
	/// </summary>
	static void MapFields()
	{
		var key = ThemeField.ThemeProperty.PropertyName;
		BackendHandlers.EntryHandler.Mapper.AppendToMapping(key, static (h, v) => ScopeField(h.PlatformView, v));
		BackendHandlers.EditorHandler.Mapper.AppendToMapping(key, static (h, v) => ScopeField(h.PlatformView, v));
		BackendHandlers.SearchBarHandler.Mapper.AppendToMapping(key, static (h, v) => ScopeField(h.PlatformView, v));
		BackendHandlers.PickerHandler.Mapper.AppendToMapping(key, static (h, v) => ScopeField(h.PlatformView, v));
		BackendHandlers.DatePickerHandler.Mapper.AppendToMapping(key, static (h, v) => ScopeField(h.PlatformView, v));
		BackendHandlers.TimePickerHandler.Mapper.AppendToMapping(key, static (h, v) => ScopeField(h.PlatformView, v));
	}

	static readonly ConditionalWeakTable<MauiTheme, BackendTheme?[]> s_fieldThemes = [];

	internal static void ScopeField(BackendView field, IView view)
		=> field.ScopedTheme = view is BindableObject bindable && ThemeField.GetTheme(bindable) is { } scoped ? FieldTheme(scoped) : null;

	// Built once per theme and variant: light, dark and their increased-contrast versions.
	internal static BackendTheme FieldTheme(ThemeFieldTheme scoped)
	{
		var highContrast = BackendAccessibilitySettings.IncreaseContrast;
		var built = s_fieldThemes.GetValue(scoped.Theme, static _ => new BackendTheme?[4]);
		var slot = (scoped.Dark ? 1 : 0) + (highContrast ? 2 : 0);
		return built[slot] ??= Build(
			scoped.Theme,
			highContrast ? scoped.Theme.HighContrastVariant(scoped.Dark) : scoped.Variant,
			scoped.Dark,
			highContrast);
	}

	/// <summary>Loads the themes' embedded fonts into the backend, under the aliases the themes use.</summary>
	static void LoadFonts()
	{
		foreach (var (file, alias) in ThemeFonts.All)
		{
			using var stream = ThemeFonts.Open(file);
			var typeface = stream is null ? null : BackendFonts.Load(stream);
			if (typeface is null)
				Console.Error.WriteLine($"[maui-themes] Font '{file}' could not be loaded.");
			else
				BackendFonts.AddFont(typeface, alias, file);
		}
	}

	// The backend picks light or dark (and increased contrast) itself from the tokens it holds, so only a change of
	// theme replaces them.
	static void Sync()
	{
		var theme = MauiThemes.Current;
		if (ReferenceEquals(theme, s_synced))
			return;
		s_synced = theme;
		s_builtIn ??= (BackendTheme.Light, BackendTheme.Dark, BackendTheme.HighContrastLight, BackendTheme.HighContrastDark);
		if (theme is null)
		{
			var builtIn = s_builtIn.Value;
			BackendTheme.Use(builtIn.Light, builtIn.Dark, builtIn.HighContrastLight, builtIn.HighContrastDark);
			return;
		}
		BackendTheme.Use(
			Build(theme, theme.Light, dark: false, highContrast: false),
			Build(theme, theme.Dark, dark: true, highContrast: false),
			Build(theme, theme.HighContrastVariant(false), dark: false, highContrast: true),
			Build(theme, theme.HighContrastVariant(true), dark: true, highContrast: true));
	}

	/// <summary>The backend's tokens for one variant of a theme.</summary>
	public static BackendTheme Build(MauiTheme theme, ThemeVariant variant, bool dark, bool highContrast)
	{
		var p = variant.Palette;
		var shape = theme.Shape;
		return new BackendTheme
		{
			Background = ToBackend(p.Background),
			Surface = ToBackend(p.Surface),
			SurfaceVariant = ToBackend(p.SurfaceVariant),
			OnSurface = ToBackend(p.OnSurface),
			OnSurfaceMuted = ToBackend(p.OnSurfaceVariant),
			Outline = ToBackend(p.Outline),
			Primary = ToBackend(p.Primary),
			OnPrimary = ToBackend(p.OnPrimary),
			PrimaryContainer = ToBackend(p.PrimaryContainer),
			Error = ToBackend(p.Error),
			Scrim = ToBackend(p.Scrim),
			CornerRadius = shape.ControlRadius,
			ControlHeight = shape.ControlHeight,
			FocusRingWidth = shape.FocusRingWidth,
			FontFamily = theme.Typography.FontFamily,
			FontSize = (float)theme.Typography.Body.Size,
			FlyoutItem = BackendFlyoutItemStyle.For(FlyoutLook(variant.Controls.BaseLook), dark, highContrast),
			Controls = Controls(variant.Controls, dark, highContrast),
		};
	}

	static BackendControlStyle Controls(ThemeControls c, bool dark, bool highContrast)
	{
		var look = BackendControlStyle.For(Look(c.BaseLook), dark, highContrast);
		return look with
		{
			CheckBoxShape = c.CheckBoxShape is { } checkBoxShape
				? checkBoxShape == ThemeCheckBoxShape.Circle ? BackendCheckBoxShape.Circle : BackendCheckBoxShape.Square
				: look.CheckBoxShape,
			CheckBoxViewSize = c.CheckBoxViewSize ?? look.CheckBoxViewSize,
			CheckBoxSize = c.CheckBoxSize ?? look.CheckBoxSize,
			CheckBoxColor = Optional(c.CheckBoxColor) ?? look.CheckBoxColor,
			CheckBoxUncheckedColor = Optional(c.CheckBoxUncheckedColor) ?? look.CheckBoxUncheckedColor,
			CheckBoxOutlineFollowsColor = c.CheckBoxOutlineFollowsColor ?? look.CheckBoxOutlineFollowsColor,
			CheckMarkColor = Optional(c.CheckMarkColor) ?? look.CheckMarkColor,
			CheckBoxHalo = c.CheckBoxHalo ?? look.CheckBoxHalo,
			SwitchShape = c.SwitchShape is { } switchShape
				? switchShape == ThemeSwitchShape.Cupertino ? BackendSwitchShape.Cupertino : BackendSwitchShape.Material
				: look.SwitchShape,
			SwitchWidth = c.SwitchWidth ?? look.SwitchWidth,
			SwitchHeight = c.SwitchHeight ?? look.SwitchHeight,
			SwitchThumbWidth = c.SwitchThumbWidth ?? look.SwitchThumbWidth,
			SwitchThumbShadow = c.SwitchThumbShadow ?? look.SwitchThumbShadow,
			SwitchOnColor = Optional(c.SwitchOnColor) ?? look.SwitchOnColor,
			SwitchOffColor = Optional(c.SwitchOffColor) ?? look.SwitchOffColor,
			SwitchThumbColor = Optional(c.SwitchThumbColor) ?? look.SwitchThumbColor,
			SwitchFillAlignment = c.SwitchFillAlignment ?? look.SwitchFillAlignment,
			NavigationBarSeparator = c.NavigationBarSeparator ?? look.NavigationBarSeparator,
			NavigationBarTitleInsetWithButton = c.NavigationBarTitleInsetWithButton ?? look.NavigationBarTitleInsetWithButton,
			EntryFrame = Frame(c.EntryFrame) ?? look.EntryFrame,
			EditorFrame = Frame(c.EditorFrame) ?? look.EditorFrame,
			SearchBarFrame = Frame(c.SearchBarFrame) ?? look.SearchBarFrame,
			PickerFrame = Frame(c.PickerFrame) ?? look.PickerFrame,
			HoverHighlight = c.HoverHighlight ?? look.HoverHighlight,
			HoverOpacity = c.HoverOpacity ?? look.HoverOpacity,
			PressedOpacity = c.PressedOpacity ?? look.PressedOpacity,
		};
	}

	static BackendFieldFrameStyle? Frame(ThemeFieldFrame? frame) => frame is null ? null : new BackendFieldFrameStyle
	{
		Kind = frame.Kind switch
		{
			ThemeFieldFrameKind.None => BackendFieldFrame.None,
			ThemeFieldFrameKind.RoundedRect => BackendFieldFrame.RoundedRect,
			ThemeFieldFrameKind.Underline => BackendFieldFrame.Underline,
			ThemeFieldFrameKind.Filled => BackendFieldFrame.Filled,
			ThemeFieldFrameKind.FilledUnderline => BackendFieldFrame.FilledUnderline,
			_ => BackendFieldFrame.Outline,
		},
		Color = Optional(frame.Color),
		Width = frame.Width,
		CornerRadius = frame.CornerRadius,
		Fill = Optional(frame.Fill),
		Inset = frame.Inset,
		Padding = frame.Padding,
		MinHeight = frame.MinHeight,
		IconCenter = frame.IconCenter,
		IconColor = Optional(frame.IconColor),
	};

	static BackendControlLook Look(ThemeLook look) => look switch
	{
		ThemeLook.Material => BackendControlLook.Android,
		ThemeLook.Cupertino => BackendControlLook.iOS,
		_ => BackendControlLook.Drawn,
	};

	static BackendFlyoutItemLook FlyoutLook(ThemeLook look) => look switch
	{
		ThemeLook.Material => BackendFlyoutItemLook.Android,
		ThemeLook.Cupertino => BackendFlyoutItemLook.iOS,
		_ => BackendFlyoutItemLook.Drawn,
	};

	static BackendColor ToBackend(Color color)
	{
		color.ToRgba(out var r, out var g, out var b, out var a);
		return new BackendColor(r, g, b, a);
	}

	static BackendColor? Optional(Color? color) => color is null ? null : ToBackend(color);

	/// <summary>Starts the bridge while the app is built.</summary>
	public sealed class Initializer : IMauiInitializeService
	{
		public void Initialize(IServiceProvider services) => Start();
	}
}
