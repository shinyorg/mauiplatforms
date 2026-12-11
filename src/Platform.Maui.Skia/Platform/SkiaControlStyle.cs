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
	/// <summary>A UISwitch: a filled pill without an outline and a white thumb (<see cref="SkiaControlStyle.SwitchThumbWidth"/>, <see cref="SkiaControlStyle.SwitchThumbShadow"/>).</summary>
	Cupertino,
}

/// <summary>How a picker field (Picker, DatePicker, TimePicker) draws its frame.</summary>
public enum SkiaPickerFrame
{
	/// <summary>A box filled with the surface and outlined, the outline in the primary color while open or focused (the drawn look; WinUI's ComboBox).</summary>
	Outline,
	/// <summary>
	/// UITextField's RoundedRect border, which MAUI's iOS MauiPicker, MauiDatePicker and MauiTimePicker use: an opaque
	/// box with a hairline edge that doesn't change while the picker is open.
	/// </summary>
	RoundedRect,
	/// <summary>
	/// The Material EditText underline (abc_edit_text_material) under MAUI's Android pickers: no box, a line under the
	/// text, thicker and in the primary color while open or focused. An app's Background fills the view under the line.
	/// </summary>
	Underline,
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

	/// <summary>
	/// Width of a <see cref="SkiaSwitchShape.Cupertino"/> thumb; 0 draws a circle (the thumb's height). The iOS 26 UISwitch
	/// has a capsule thumb wider than it is tall.
	/// </summary>
	public float SwitchThumbWidth { get; init; }

	/// <summary>Draws a soft shadow under a <see cref="SkiaSwitchShape.Cupertino"/> thumb (the UISwitch before iOS 26).</summary>
	public bool SwitchThumbShadow { get; init; } = true;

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

	// ── Picker field ────────────────────────────────────────────────────────

	/// <summary>
	/// The frame of a Picker, DatePicker or TimePicker field. An app removes it from one field with
	/// <see cref="SkiaViewProperties.ShowFrameProperty"/> (false).
	/// </summary>
	public SkiaPickerFrame PickerFrame { get; init; } = SkiaPickerFrame.Outline;

	/// <summary>The frame's edge or underline at rest; null uses <see cref="SkiaTheme.Outline"/>.</summary>
	public SKColor? PickerFrameColor { get; init; }

	/// <summary>Width of the frame's edge or underline at rest.</summary>
	public float PickerFrameWidth { get; init; } = 1;

	/// <summary>Corner radius of an <see cref="SkiaPickerFrame.Outline"/> or <see cref="SkiaPickerFrame.RoundedRect"/> frame; null uses <see cref="SkiaTheme.CornerRadius"/>.</summary>
	public float? PickerCornerRadius { get; init; }

	/// <summary>Fill of an <see cref="SkiaPickerFrame.Outline"/> or <see cref="SkiaPickerFrame.RoundedRect"/> frame; null uses <see cref="SkiaTheme.Surface"/>. The picker's own Background wins.</summary>
	public SKColor? PickerFill { get; init; }

	// ── Scrolling ───────────────────────────────────────────────────────────

	/// <summary>
	/// How scroll views behave past their edges (rubber band, bounce); null uses the platform's
	/// (<see cref="SkiaOverscrollStyle.ForPlatform"/>: Apple's rubber band on iOS, Mac Catalyst, macOS and Safari, a light
	/// one on Android, a slight bounce elsewhere). <see cref="SkiaOverscrollStyle.None"/> turns it off everywhere.
	/// </summary>
	public SkiaOverscrollStyle? Overscroll { get; init; }

	/// <summary>The overscroll in effect: <see cref="Overscroll"/>, else the platform's.</summary>
	public SkiaOverscrollStyle EffectiveOverscroll => Overscroll ?? SkiaOverscrollStyle.ForPlatform();

	// ── Hover and press ─────────────────────────────────────────────────────

	/// <summary>
	/// Draws a highlight on interactive controls while the pointer (a mouse, a trackpad, an iPad pointer) is over them:
	/// buttons, check boxes, switches, radio buttons, steppers, the slider thumb, tabs, toolbar buttons, menu bar titles
	/// and selectable list items. False turns the hover highlights off (press feedback stays); MAUI's PointerOver visual
	/// state and PointerGestureRecognizer still follow the pointer.
	/// </summary>
	public bool HoverHighlight { get; init; } = true;

	/// <summary>
	/// Opacity of the hover state layer: the control's content color washed over it (Material's 8% hover state layer; a
	/// subtler wash on iOS and macOS, whose controls barely change under the pointer).
	/// </summary>
	public double HoverOpacity { get; init; } = 0.08;

	/// <summary>Opacity of the pressed state layer.</summary>
	public double PressedOpacity { get; init; } = 0.16;

	/// <summary>The state layer's opacity for a control in these states: pressed, else hovered (when <see cref="HoverHighlight"/>), else 0.</summary>
	public double StateLayerOpacity(bool enabled, bool pressed, bool hovered)
		=> !enabled ? 0 : pressed ? PressedOpacity : hovered && HoverHighlight ? HoverOpacity : 0;

	/// <summary>The hover state layer's opacity (0 when <see cref="HoverHighlight"/> is off).</summary>
	public double HoverLayerOpacity => HoverHighlight ? HoverOpacity : 0;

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
			// The EditText underline of MAUI's Android pickers, tinted colorControlNormal (textColorSecondary:
			// black at 54% light, white at 70% dark) and colorControlActivated while open.
			PickerFrame = SkiaPickerFrame.Underline,
			PickerFrameColor = highContrast
				? dark ? SKColors.White : new SKColor(0, 0, 0, 0xFF)
				: dark ? new SKColor(0xFF, 0xFF, 0xFF, 0xB3) : new SKColor(0, 0, 0, 0x8A),
		},
		SkiaControlLook.iOS => UIKit(dark, highContrast),
		// macOS: AppKit controls barely react to the pointer; a faint wash says what a click would hit.
		_ when OperatingSystem.IsMacOS() => new SkiaControlStyle { HoverOpacity = 0.05 },
		_ => new SkiaControlStyle(),
	};

	/// <summary>
	/// True for the UISwitch of iOS / Mac Catalyst 26 and later, and for the iOS look drawn on any other platform.
	/// </summary>
	static bool IsModernUIKit
		=> !OperatingSystem.IsIOS() || OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26);

	// MAUI's MauiCheckBox (an 18 circle with a 2 stroke in the tint color, filled with a white check when checked, in a
	// 44 touch target) and UISwitch, green when on (systemGreen). The tint is the system blue. The UISwitch of iOS 26 and
	// later (measured on the iOS 27 simulator) is a 63 x 28 pill whose off track is UIColor.tertiaryLabel (#3C3C43 at 30%
	// light, #EBEBF5 at 30% dark; 70% / 55% under increased contrast), with a 37 x 24 white capsule thumb inset 2 and no
	// shadow. Before iOS 26 it is 51 x 31, its off track SecondarySystemFill (#787880 at 16% / 32%), with a white 27
	// circle thumb with a shadow. MAUI's iOS pickers are UITextFields with the RoundedRect border (measured on the iOS 27
	// simulator): a 5 radius box filled with the system background (white / black, even with a clear BackgroundColor)
	// and a one-pixel edge, #CCCCCC light and #333333 dark.
	static SkiaControlStyle UIKit(bool dark, bool highContrast)
	{
		var modern = IsModernUIKit;
		var offColor = modern
			? dark
				? new SKColor(0xEB, 0xEB, 0xF5, (byte)(highContrast ? 0x8C : 0x4C))
				: new SKColor(0x3C, 0x3C, 0x43, (byte)(highContrast ? 0xB2 : 0x4C))
			: new SKColor(0x78, 0x78, 0x80, (byte)(dark ? 0x52 : highContrast ? 0x3D : 0x29));
		return new SkiaControlStyle
		{
			Look = SkiaControlLook.iOS,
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
			SwitchWidth = modern ? 63 : 51,
			SwitchHeight = modern ? 28 : 31,
			SwitchThumbWidth = modern ? 37 : 0,
			SwitchThumbShadow = !modern,
			// systemGreen; its increased-contrast variants changed in iOS 26.
			SwitchOnColor = highContrast
				? modern
					? dark ? SKColor.Parse("#4AD968") : SKColor.Parse("#008932")
					: dark ? SKColor.Parse("#30DB5B") : SKColor.Parse("#248A3D")
				: dark ? SKColor.Parse("#30D158") : SKColor.Parse("#34C759"),
			SwitchOffColor = offColor,
			SwitchThumbColor = SKColors.White,
			SwitchFillAlignment = LayoutAlignment.Start,
			PickerFrame = SkiaPickerFrame.RoundedRect,
			PickerFrameColor = highContrast
				// Increased contrast: a systemGray edge (a stronger edge than the measured one; not measured).
				? new SKColor(0x8E, 0x8E, 0x93)
				: dark ? new SKColor(0x33, 0x33, 0x33) : new SKColor(0xCC, 0xCC, 0xCC),
			PickerFrameWidth = 0.5f,
			PickerCornerRadius = 5,
			PickerFill = dark ? new SKColor(0, 0, 0) : SKColors.White,
			// The iPad pointer's highlight: a faint platter under what the pointer is over.
			HoverOpacity = 0.06,
		};
	}
}
