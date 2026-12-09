using LayoutAlignment = Microsoft.Maui.Primitives.LayoutAlignment;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>Which platform's look <see cref="SkiaControlStyle.For"/> builds for the drawn controls.</summary>
public enum SkiaControlLook
{
	/// <summary>The backend's own Material-like look (desktop and web hosts).</summary>
	Drawn,
	/// <summary>The Material look, placed as the native Android controls place it.</summary>
	Android,
	/// <summary>The UIKit look of the native iOS and Mac Catalyst controls.</summary>
	iOS,
}

/// <summary>The shape of a CheckBox's box.</summary>
public enum SkiaCheckBoxShape
{
	/// <summary>A square with rounded corners (Material).</summary>
	Square,
	/// <summary>A circle (MAUI's iOS check box).</summary>
	Circle,
}

/// <summary>How a Switch draws.</summary>
public enum SkiaSwitchShape
{
	/// <summary>A Material 3 switch: an outlined track while off, a thumb that grows when on.</summary>
	Material,
	/// <summary>A UISwitch: a filled pill without an outline and a white thumb with a shadow.</summary>
	Cupertino,
}

/// <summary>
/// The look of the drawn CheckBox, Switch and navigation bar per platform: on iOS they follow the native UIKit controls
/// (a round check box, a UISwitch), on Android and the other hosts the backend's Material look. A color left null falls
/// back to the theme's tokens; a control's own MAUI colors (CheckBox.Color, Switch.OnColor / ThumbColor) win over both.
/// </summary>
public sealed record SkiaControlStyle
{
	/// <summary>The look these tokens were built for.</summary>
	public SkiaControlLook Look { get; init; } = SkiaControlLook.Drawn;

	// ── CheckBox ────────────────────────────────────────────────────────────

	public SkiaCheckBoxShape CheckBoxShape { get; init; } = SkiaCheckBoxShape.Square;

	/// <summary>The size a CheckBox asks for (its touch target).</summary>
	public double CheckBoxViewSize { get; init; } = 32;

	/// <summary>Side (or diameter) of the drawn box.</summary>
	public float CheckBoxSize { get; init; } = 18;

	/// <summary>Fill of a checked box; null uses <see cref="SkiaTheme.Primary"/>.</summary>
	public SKColor? CheckBoxColor { get; init; }

	/// <summary>Outline of an unchecked box; null uses <see cref="SkiaTheme.OnSurfaceMuted"/>.</summary>
	public SKColor? CheckBoxUncheckedColor { get; init; }

	/// <summary>The unchecked outline takes the check box's color (CheckBox.Color or <see cref="CheckBoxColor"/>), as UIKit tints it.</summary>
	public bool CheckBoxOutlineFollowsColor { get; init; }

	/// <summary>The check mark; null uses <see cref="SkiaTheme.OnPrimary"/>.</summary>
	public SKColor? CheckMarkColor { get; init; }

	/// <summary>Draws the Material hover / press halo around the box.</summary>
	public bool CheckBoxHalo { get; init; } = true;

	// ── Switch ──────────────────────────────────────────────────────────────

	public SkiaSwitchShape SwitchShape { get; init; } = SkiaSwitchShape.Material;

	/// <summary>Size of the track (the size the switch asks for).</summary>
	public float SwitchWidth { get; init; } = 52;
	public float SwitchHeight { get; init; } = 32;

	/// <summary>Track of a switch that is on; null uses <see cref="SkiaTheme.Primary"/>.</summary>
	public SKColor? SwitchOnColor { get; init; }

	/// <summary>Track of a switch that is off; null uses <see cref="SkiaTheme.SurfaceVariant"/>.</summary>
	public SKColor? SwitchOffColor { get; init; }

	/// <summary>Thumb; null uses the Material thumb colors (<see cref="SkiaTheme.OnSurfaceMuted"/> off, <see cref="SkiaTheme.OnPrimary"/> on).</summary>
	public SKColor? SwitchThumbColor { get; init; }

	/// <summary>Where a switch sits in a slot wider than itself (HorizontalOptions Fill): Start (UIKit, WinUI) or End (Android's SwitchCompat).</summary>
	public LayoutAlignment SwitchFillAlignment { get; init; } = LayoutAlignment.Start;

	// ── Navigation bar ──────────────────────────────────────────────────────

	/// <summary>Draws a hairline under a page's navigation bar.</summary>
	public bool NavigationBarSeparator { get; init; } = true;

	/// <summary>
	/// Where the title starts when the bar has a back or menu button (Material's contentInsetStartWithNavigation, 72);
	/// 0 puts it right after the button.
	/// </summary>
	public double NavigationBarTitleInsetWithButton { get; init; }

	/// <summary>The look of the platform this process runs on: Android, iOS / Mac Catalyst, else the drawn look.</summary>
	public static SkiaControlLook CurrentLook
		=> OperatingSystem.IsBrowser() ? SkiaControlLook.Drawn
			: OperatingSystem.IsAndroid() ? SkiaControlLook.Android
			: OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ? SkiaControlLook.iOS
			: SkiaControlLook.Drawn;

	/// <summary>The default tokens for a look, light or dark.</summary>
	public static SkiaControlStyle For(SkiaControlLook look, bool dark, bool highContrast = false) => look switch
	{
		// Android: the Material controls, placed as SwitchCompat places its track (at the end of a wide view), and the
		// Material Toolbar's title (72 from the start after the navigation button, no line under the bar).
		SkiaControlLook.Android => new SkiaControlStyle
		{
			Look = look,
			SwitchFillAlignment = LayoutAlignment.End,
			NavigationBarSeparator = false,
			NavigationBarTitleInsetWithButton = 72,
		},
		// iOS: MAUI's MauiCheckBox (an 18 circle with a 2 stroke in the tint color, filled with a white check when
		// checked, in a 44 touch target) and UISwitch (51 x 31, a green track, SecondarySystemFill off, a white 27
		// thumb with a shadow). The tint is the system blue.
		SkiaControlLook.iOS => new SkiaControlStyle
		{
			Look = look,
			CheckBoxShape = SkiaCheckBoxShape.Circle,
			CheckBoxViewSize = 44,
			CheckBoxSize = 18,
			CheckBoxColor = highContrast
				? dark ? SKColor.Parse("#409CFF") : SKColor.Parse("#0040DD")
				: dark ? SKColor.Parse("#0A84FF") : SKColor.Parse("#007AFF"),
			CheckBoxOutlineFollowsColor = true,
			CheckMarkColor = SKColors.White,
			CheckBoxHalo = false,
			SwitchShape = SkiaSwitchShape.Cupertino,
			SwitchWidth = 51,
			SwitchHeight = 31,
			SwitchOnColor = highContrast
				? dark ? SKColor.Parse("#30DB5B") : SKColor.Parse("#248A3D")
				: dark ? SKColor.Parse("#30D158") : SKColor.Parse("#34C759"),
			// UIColor.SecondarySystemFill: #787880 at 16% (light) or 32% (dark).
			SwitchOffColor = new SKColor(0x78, 0x78, 0x80, (byte)(dark ? 0x52 : highContrast ? 0x3D : 0x29)),
			SwitchThumbColor = SKColors.White,
			SwitchFillAlignment = LayoutAlignment.Start,
		},
		_ => new SkiaControlStyle(),
	};
}
