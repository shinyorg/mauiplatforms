using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes;

/// <summary>
/// The color roles of one variant (light or dark) of a theme. The names follow Material 3's roles, which every design
/// system here maps onto: a page sits on <see cref="Background"/>, raised content on <see cref="Surface"/> and
/// <see cref="SurfaceContainer"/>, accents use <see cref="Primary"/>, and each fill has the text color that reads on it
/// (the On… roles). The implicit styles (<see cref="ThemeStyles"/>) and the drawn backends' bridges read these.
/// </summary>
public sealed record ThemePalette
{
	/// <summary>Window and page background.</summary>
	public required Color Background { get; init; }
	/// <summary>Raised content: text fields, sheets, menus, dialogs.</summary>
	public required Color Surface { get; init; }
	/// <summary>Cards and grouped sections (Border StyleClass="Card").</summary>
	public required Color SurfaceContainer { get; init; }
	/// <summary>Tonal fills: switch and progress tracks, tonal buttons, search fields.</summary>
	public required Color SurfaceVariant { get; init; }
	/// <summary>Text and icons on the backgrounds and surfaces.</summary>
	public required Color OnSurface { get; init; }
	/// <summary>Secondary text: captions, placeholders, unselected tabs.</summary>
	public required Color OnSurfaceVariant { get; init; }
	/// <summary>Edges that must be seen: outlined buttons, field frames, unchecked boxes.</summary>
	public required Color Outline { get; init; }
	/// <summary>Decorative edges: dividers and card strokes.</summary>
	public required Color OutlineVariant { get; init; }

	public required Color Primary { get; init; }
	public required Color OnPrimary { get; init; }
	/// <summary>A quieter accent fill: tonal buttons, selections.</summary>
	public required Color PrimaryContainer { get; init; }
	public required Color OnPrimaryContainer { get; init; }

	public required Color Secondary { get; init; }
	public required Color OnSecondary { get; init; }

	public required Color Error { get; init; }
	public required Color OnError { get; init; }
	public required Color Success { get; init; }
	public required Color Warning { get; init; }

	/// <summary>The veil behind modal dialogs and flyouts.</summary>
	public required Color Scrim { get; init; }

	/// <summary>Navigation bars (Shell, NavigationPage); null uses <see cref="Background"/>.</summary>
	public Color? NavigationBar { get; init; }
	/// <summary>Titles and buttons on the navigation bar; null uses <see cref="OnSurface"/>.</summary>
	public Color? OnNavigationBar { get; init; }
	/// <summary>Tab bars; null uses <see cref="NavigationBar"/>.</summary>
	public Color? TabBar { get; init; }
	/// <summary>The selected tab; null uses <see cref="Primary"/>.</summary>
	public Color? TabBarSelected { get; init; }
	/// <summary>Unselected tabs; null uses <see cref="OnSurfaceVariant"/>.</summary>
	public Color? TabBarUnselected { get; init; }

	/// <summary>The track of a Switch that is on; null uses <see cref="Primary"/> (Cupertino's is green).</summary>
	public Color? SwitchOn { get; init; }
	/// <summary>The thumb of a Switch; null leaves the platform's (Material's thumb changes color as it moves).</summary>
	public Color? SwitchThumb { get; init; }
	/// <summary>
	/// The thumb of a Slider; null uses <see cref="Primary"/>. Apple's and GNOME's are white with a shadow, which a MAUI
	/// Slider can't draw, so the built-in themes keep the accent: a white thumb would vanish on a light page.
	/// </summary>
	public Color? SliderThumb { get; init; }
	/// <summary>ActivityIndicator; null uses <see cref="Primary"/> (Apple's spinner is grey).</summary>
	public Color? ActivityIndicator { get; init; }

	internal Color EffectiveNavigationBar => NavigationBar ?? Background;
	internal Color EffectiveOnNavigationBar => OnNavigationBar ?? OnSurface;
	internal Color EffectiveTabBar => TabBar ?? EffectiveNavigationBar;
	internal Color EffectiveTabBarSelected => TabBarSelected ?? Primary;
	internal Color EffectiveTabBarUnselected => TabBarUnselected ?? OnSurfaceVariant;
	internal Color EffectiveSwitchOn => SwitchOn ?? Primary;
	internal Color EffectiveSliderThumb => SliderThumb ?? Primary;
	internal Color EffectiveActivityIndicator => ActivityIndicator ?? Primary;

	/// <summary>The fill of a disabled button: <see cref="OnSurface"/> at 12%, as Material dims it.</summary>
	public Color Disabled => OnSurface.WithAlpha(0.12f);
	/// <summary>Text on a disabled control: <see cref="OnSurface"/> at 38%.</summary>
	public Color OnDisabled => OnSurface.WithAlpha(0.38f);

	/// <summary>
	/// These colors under the system's increased-contrast setting: secondary text and every edge in the text color. A
	/// theme without its own high-contrast variants gets these on the drawn backends.
	/// </summary>
	public ThemePalette WithIncreasedContrast() => this with
	{
		OnSurfaceVariant = OnSurface,
		Outline = OnSurface,
		OutlineVariant = OnSurface.WithAlpha(0.6f),
	};
}
