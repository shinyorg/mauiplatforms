using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// The design tokens every drawn control reads: one look on every platform. A control's own MAUI properties
/// (TextColor, BackgroundColor, ...) win over the tokens; the tokens fill in what the app leaves unset.
/// Replace <see cref="Light"/> and <see cref="Dark"/> (or set <see cref="Current"/>) to restyle the backend.
/// </summary>
public sealed record ImpellerTheme
{
	/// <summary>Window and page background.</summary>
	public RenderColor Background { get; init; }
	/// <summary>Raised surfaces: text fields, cards, dialogs, menus.</summary>
	public RenderColor Surface { get; init; }
	/// <summary>A tonal surface for tracks and secondary fills.</summary>
	public RenderColor SurfaceVariant { get; init; }
	public RenderColor OnSurface { get; init; }
	/// <summary>Placeholder, captions and disabled text.</summary>
	public RenderColor OnSurfaceMuted { get; init; }
	public RenderColor Outline { get; init; }
	public RenderColor Primary { get; init; }
	public RenderColor OnPrimary { get; init; }
	/// <summary>Background of a selection, and the hover tint of plain items.</summary>
	public RenderColor PrimaryContainer { get; init; }
	public RenderColor Error { get; init; }
	/// <summary>Scrim behind modal dialogs.</summary>
	public RenderColor Scrim { get; init; }

	public float CornerRadius { get; init; } = 8;
	public float ControlHeight { get; init; } = 36;
	public float FocusRingWidth { get; init; } = 2;
	public string FontFamily { get; init; } = "";
	public float FontSize { get; init; } = 14;

	/// <summary>Opacity of a disabled control.</summary>
	public float DisabledOpacity { get; init; } = 0.38f;

	/// <summary>
	/// Shell flyout item rows and the pane's default width. The built-in themes use the platform's native MAUI defaults
	/// on Android and iOS (<see cref="ImpellerFlyoutItemStyle.For"/>) and the drawn look elsewhere.
	/// </summary>
	public ImpellerFlyoutItemStyle FlyoutItem { get; init; } = new();

	/// <summary>
	/// The look of the CheckBox, Switch and navigation bar. The built-in themes use the native controls' look on iOS
	/// (a round check box, a UISwitch) and the Material look, placed as on Android, elsewhere (<see cref="ImpellerControlStyle.For"/>).
	/// </summary>
	public ImpellerControlStyle Controls { get; init; } = new();

	public static ImpellerTheme Light { get; set; } = new()
	{
		Background = RenderColor.Parse("#FEFBFF"),
		Surface = RenderColor.Parse("#FFFFFF"),
		SurfaceVariant = RenderColor.Parse("#E7E0EC"),
		OnSurface = RenderColor.Parse("#1C1B1F"),
		OnSurfaceMuted = RenderColor.Parse("#625B71"),
		Outline = RenderColor.Parse("#C9C4D0"),
		Primary = RenderColor.Parse("#6750A4"),
		OnPrimary = RenderColor.Parse("#FFFFFF"),
		PrimaryContainer = RenderColor.Parse("#EADDFF"),
		Error = RenderColor.Parse("#B3261E"),
		Scrim = new RenderColor(0, 0, 0, 0x66),
		FlyoutItem = ImpellerFlyoutItemStyle.For(ImpellerFlyoutItemStyle.CurrentLook, dark: false),
		Controls = ImpellerControlStyle.For(ImpellerControlStyle.CurrentLook, dark: false),
	};

	public static ImpellerTheme Dark { get; set; } = new()
	{
		Background = RenderColor.Parse("#141218"),
		Surface = RenderColor.Parse("#211F26"),
		SurfaceVariant = RenderColor.Parse("#49454F"),
		OnSurface = RenderColor.Parse("#E6E0E9"),
		OnSurfaceMuted = RenderColor.Parse("#CAC4D0"),
		Outline = RenderColor.Parse("#49454F"),
		Primary = RenderColor.Parse("#D0BCFF"),
		OnPrimary = RenderColor.Parse("#381E72"),
		PrimaryContainer = RenderColor.Parse("#4F378B"),
		Error = RenderColor.Parse("#F2B8B5"),
		Scrim = new RenderColor(0, 0, 0, 0x99),
		FlyoutItem = ImpellerFlyoutItemStyle.For(ImpellerFlyoutItemStyle.CurrentLook, dark: true),
		Controls = ImpellerControlStyle.For(ImpellerControlStyle.CurrentLook, dark: true),
	};

	/// <summary>The theme the system asks for (reported by the host).</summary>
	public static AppTheme SystemTheme { get; internal set; } = AppTheme.Light;

	/// <summary>Application.UserAppTheme, when the app forces one.</summary>
	public static AppTheme UserTheme { get; internal set; } = AppTheme.Unspecified;

	public static AppTheme EffectiveTheme => UserTheme == AppTheme.Unspecified ? SystemTheme : UserTheme;

	/// <summary>
	/// Light tokens under the system's increased contrast setting: text and outlines near black, a darker accent, a
	/// wider focus ring (<see cref="ImpellerAccessibilitySettings.IncreaseContrast"/>).
	/// </summary>
	public static ImpellerTheme HighContrastLight { get; set; } = new()
	{
		Background = RenderColor.Parse("#FFFFFF"),
		Surface = RenderColor.Parse("#FFFFFF"),
		SurfaceVariant = RenderColor.Parse("#D0CAD6"),
		OnSurface = RenderColor.Parse("#000000"),
		OnSurfaceMuted = RenderColor.Parse("#2B2930"),
		Outline = RenderColor.Parse("#1C1B1F"),
		Primary = RenderColor.Parse("#3B1F8C"),
		OnPrimary = RenderColor.Parse("#FFFFFF"),
		PrimaryContainer = RenderColor.Parse("#D6C7FF"),
		Error = RenderColor.Parse("#8C0009"),
		Scrim = new RenderColor(0, 0, 0, 0xB3),
		FlyoutItem = ImpellerFlyoutItemStyle.For(ImpellerFlyoutItemStyle.CurrentLook, dark: false, highContrast: true),
		Controls = ImpellerControlStyle.For(ImpellerControlStyle.CurrentLook, dark: false, highContrast: true),
		FocusRingWidth = 3,
	};

	/// <summary>Dark tokens under the system's increased contrast setting.</summary>
	public static ImpellerTheme HighContrastDark { get; set; } = new()
	{
		Background = RenderColor.Parse("#000000"),
		Surface = RenderColor.Parse("#0E0D11"),
		SurfaceVariant = RenderColor.Parse("#5A5560"),
		OnSurface = RenderColor.Parse("#FFFFFF"),
		OnSurfaceMuted = RenderColor.Parse("#E6E0E9"),
		Outline = RenderColor.Parse("#E6E0E9"),
		Primary = RenderColor.Parse("#E8DDFF"),
		OnPrimary = RenderColor.Parse("#1D0A4A"),
		PrimaryContainer = RenderColor.Parse("#6A4FB3"),
		Error = RenderColor.Parse("#FFD2CC"),
		Scrim = new RenderColor(0, 0, 0, 0xCC),
		FlyoutItem = ImpellerFlyoutItemStyle.For(ImpellerFlyoutItemStyle.CurrentLook, dark: true, highContrast: true),
		Controls = ImpellerControlStyle.For(ImpellerControlStyle.CurrentLook, dark: true, highContrast: true),
		FocusRingWidth = 3,
	};

	/// <summary>
	/// The tokens drawing uses now: light or dark, their high-contrast variants under the system's increased contrast,
	/// and an opaque scrim under reduced transparency.
	/// </summary>
	public static ImpellerTheme Current
	{
		get
		{
			var dark = EffectiveTheme == AppTheme.Dark;
			var theme = ImpellerAccessibilitySettings.IncreaseContrast ? (dark ? HighContrastDark : HighContrastLight) : (dark ? Dark : Light);
			return ImpellerAccessibilitySettings.ReduceTransparency ? theme.Opaque() : theme;
		}
	}

	static (ImpellerTheme Source, ImpellerTheme Opaque)? s_opaque;

	ImpellerTheme Opaque()
	{
		if (s_opaque is { } cached && ReferenceEquals(cached.Source, this))
			return cached.Opaque;
		var opaque = this with { Scrim = Scrim.WithAlpha(0xE6) };
		s_opaque = (this, opaque);
		return opaque;
	}

	/// <summary>
	/// Replaces the tokens (<see cref="Light"/>, <see cref="Dark"/> and their high-contrast variants) and redraws every
	/// window, for a theme switched while the app runs (Platform.Maui.Themes). A null high-contrast variant keeps the
	/// current one.
	/// </summary>
	public static void Use(ImpellerTheme light, ImpellerTheme dark, ImpellerTheme? highContrastLight = null, ImpellerTheme? highContrastDark = null)
	{
		Light = light;
		Dark = dark;
		if (highContrastLight is not null)
			HighContrastLight = highContrastLight;
		if (highContrastDark is not null)
			HighContrastDark = highContrastDark;
		RaiseChanged();
	}

	/// <summary>Raised when the effective theme changes; every window redraws.</summary>
	public static event EventHandler? Changed;

	/// <summary>Counts the changes, so a view that wasn't on screen for one can tell when it is attached again.</summary>
	internal static int Generation { get; private set; }

	internal static void RaiseChanged()
	{
		Generation++;
		Changed?.Invoke(null, EventArgs.Empty);
	}
}
