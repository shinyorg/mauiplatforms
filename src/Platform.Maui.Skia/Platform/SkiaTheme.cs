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
	};

	/// <summary>The theme the system asks for (reported by the host).</summary>
	public static AppTheme SystemTheme { get; internal set; } = AppTheme.Light;

	/// <summary>Application.UserAppTheme, when the app forces one.</summary>
	public static AppTheme UserTheme { get; internal set; } = AppTheme.Unspecified;

	public static AppTheme EffectiveTheme => UserTheme == AppTheme.Unspecified ? SystemTheme : UserTheme;

	public static SkiaTheme Current => EffectiveTheme == AppTheme.Dark ? Dark : Light;

	/// <summary>Raised when the effective theme changes; every window redraws.</summary>
	public static event EventHandler? Changed;

	internal static void RaiseChanged() => Changed?.Invoke(null, EventArgs.Empty);
}
