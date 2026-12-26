using Microsoft.Maui.ApplicationModel;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// The design tokens every drawn control reads: one look on every platform. A control's own MAUI properties
/// (TextColor, BackgroundColor, ...) win over the tokens; the tokens fill in what the app leaves unset.
/// Replace <see cref="Light"/> and <see cref="Dark"/> (or set <see cref="Current"/>) to restyle the backend.
/// </summary>
public sealed record SkiaTheme
{
	/// <summary>Window and page background.</summary>
	public SKColor Background { get; init; }
	/// <summary>Raised surfaces: text fields, cards, dialogs, menus.</summary>
	public SKColor Surface { get; init; }
	/// <summary>A tonal surface for tracks and secondary fills.</summary>
	public SKColor SurfaceVariant { get; init; }
	public SKColor OnSurface { get; init; }
	/// <summary>Placeholder, captions and disabled text.</summary>
	public SKColor OnSurfaceMuted { get; init; }
	public SKColor Outline { get; init; }
	public SKColor Primary { get; init; }
	public SKColor OnPrimary { get; init; }
	/// <summary>Background of a selection, and the hover tint of plain items.</summary>
	public SKColor PrimaryContainer { get; init; }
	public SKColor Error { get; init; }
	/// <summary>Scrim behind modal dialogs.</summary>
	public SKColor Scrim { get; init; }

	public float CornerRadius { get; init; } = 8;
	public float ControlHeight { get; init; } = 36;
	public float FocusRingWidth { get; init; } = 2;
	public string FontFamily { get; init; } = "";
	public float FontSize { get; init; } = 14;

	/// <summary>Opacity of a disabled control.</summary>
	public float DisabledOpacity { get; init; } = 0.38f;

	/// <summary>
	/// Shell flyout item rows and the pane's default width. The built-in themes use the platform's native MAUI defaults
	/// on Android and iOS (<see cref="SkiaFlyoutItemStyle.For"/>) and the drawn look elsewhere.
	/// </summary>
	public SkiaFlyoutItemStyle FlyoutItem { get; init; } = new();

	/// <summary>
	/// The look of the CheckBox, Switch and navigation bar. The built-in themes use the native controls' look on iOS
	/// (a round check box, a UISwitch) and the Material look, placed as on Android, elsewhere (<see cref="SkiaControlStyle.For"/>).
	/// </summary>
	public SkiaControlStyle Controls { get; init; } = new();

	public static SkiaTheme Light { get; set; } = new()
	{
		Background = SKColor.Parse("#FEFBFF"),
		Surface = SKColor.Parse("#FFFFFF"),
		SurfaceVariant = SKColor.Parse("#E7E0EC"),
		OnSurface = SKColor.Parse("#1C1B1F"),
		OnSurfaceMuted = SKColor.Parse("#625B71"),
		Outline = SKColor.Parse("#C9C4D0"),
		Primary = SKColor.Parse("#6750A4"),
		OnPrimary = SKColor.Parse("#FFFFFF"),
		PrimaryContainer = SKColor.Parse("#EADDFF"),
		Error = SKColor.Parse("#B3261E"),
		Scrim = new SKColor(0, 0, 0, 0x66),
		FlyoutItem = SkiaFlyoutItemStyle.For(SkiaFlyoutItemStyle.CurrentLook, dark: false),
		Controls = SkiaControlStyle.For(SkiaControlStyle.CurrentLook, dark: false),
	};

	public static SkiaTheme Dark { get; set; } = new()
	{
		Background = SKColor.Parse("#141218"),
		Surface = SKColor.Parse("#211F26"),
		SurfaceVariant = SKColor.Parse("#49454F"),
		OnSurface = SKColor.Parse("#E6E0E9"),
		OnSurfaceMuted = SKColor.Parse("#CAC4D0"),
		Outline = SKColor.Parse("#49454F"),
		Primary = SKColor.Parse("#D0BCFF"),
		OnPrimary = SKColor.Parse("#381E72"),
		PrimaryContainer = SKColor.Parse("#4F378B"),
		Error = SKColor.Parse("#F2B8B5"),
		Scrim = new SKColor(0, 0, 0, 0x99),
		FlyoutItem = SkiaFlyoutItemStyle.For(SkiaFlyoutItemStyle.CurrentLook, dark: true),
		Controls = SkiaControlStyle.For(SkiaControlStyle.CurrentLook, dark: true),
	};

	/// <summary>The theme the system asks for (reported by the host).</summary>
	public static AppTheme SystemTheme { get; internal set; } = AppTheme.Light;

	/// <summary>Application.UserAppTheme, when the app forces one.</summary>
	public static AppTheme UserTheme { get; internal set; } = AppTheme.Unspecified;

	public static AppTheme EffectiveTheme => UserTheme == AppTheme.Unspecified ? SystemTheme : UserTheme;

	/// <summary>
	/// Light tokens under the system's increased contrast setting: text and outlines near black, a darker accent, a
	/// wider focus ring (<see cref="SkiaAccessibilitySettings.IncreaseContrast"/>).
	/// </summary>
	public static SkiaTheme HighContrastLight { get; set; } = new()
	{
		Background = SKColor.Parse("#FFFFFF"),
		Surface = SKColor.Parse("#FFFFFF"),
		SurfaceVariant = SKColor.Parse("#D0CAD6"),
		OnSurface = SKColor.Parse("#000000"),
		OnSurfaceMuted = SKColor.Parse("#2B2930"),
		Outline = SKColor.Parse("#1C1B1F"),
		Primary = SKColor.Parse("#3B1F8C"),
		OnPrimary = SKColor.Parse("#FFFFFF"),
		PrimaryContainer = SKColor.Parse("#D6C7FF"),
		Error = SKColor.Parse("#8C0009"),
		Scrim = new SKColor(0, 0, 0, 0xB3),
		FlyoutItem = SkiaFlyoutItemStyle.For(SkiaFlyoutItemStyle.CurrentLook, dark: false, highContrast: true),
		Controls = SkiaControlStyle.For(SkiaControlStyle.CurrentLook, dark: false, highContrast: true),
		FocusRingWidth = 3,
	};

	/// <summary>Dark tokens under the system's increased contrast setting.</summary>
	public static SkiaTheme HighContrastDark { get; set; } = new()
	{
		Background = SKColor.Parse("#000000"),
		Surface = SKColor.Parse("#0E0D11"),
		SurfaceVariant = SKColor.Parse("#5A5560"),
		OnSurface = SKColor.Parse("#FFFFFF"),
		OnSurfaceMuted = SKColor.Parse("#E6E0E9"),
		Outline = SKColor.Parse("#E6E0E9"),
		Primary = SKColor.Parse("#E8DDFF"),
		OnPrimary = SKColor.Parse("#1D0A4A"),
		PrimaryContainer = SKColor.Parse("#6A4FB3"),
		Error = SKColor.Parse("#FFD2CC"),
		Scrim = new SKColor(0, 0, 0, 0xCC),
		FlyoutItem = SkiaFlyoutItemStyle.For(SkiaFlyoutItemStyle.CurrentLook, dark: true, highContrast: true),
		Controls = SkiaControlStyle.For(SkiaControlStyle.CurrentLook, dark: true, highContrast: true),
		FocusRingWidth = 3,
	};

	/// <summary>
	/// The tokens drawing uses now: light or dark, their high-contrast variants under the system's increased contrast,
	/// and an opaque scrim under reduced transparency.
	/// </summary>
	public static SkiaTheme Current
	{
		get
		{
			var dark = EffectiveTheme == AppTheme.Dark;
			var theme = SkiaAccessibilitySettings.IncreaseContrast ? (dark ? HighContrastDark : HighContrastLight) : (dark ? Dark : Light);
			return SkiaAccessibilitySettings.ReduceTransparency ? theme.Opaque() : theme;
		}
	}

	static (SkiaTheme Source, SkiaTheme Opaque)? s_opaque;

	SkiaTheme Opaque()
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
	public static void Use(SkiaTheme light, SkiaTheme dark, SkiaTheme? highContrastLight = null, SkiaTheme? highContrastDark = null)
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
