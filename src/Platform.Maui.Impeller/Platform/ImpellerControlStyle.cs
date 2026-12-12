using LayoutAlignment = Microsoft.Maui.Primitives.LayoutAlignment;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>Which platform's look <see cref="ImpellerControlStyle.For"/> builds for the drawn controls.</summary>
public enum ImpellerControlLook
{
	/// <summary>The backend's own Material-like look (desktop and web hosts).</summary>
	Drawn,
	/// <summary>The Material look, placed as the native Android controls place it.</summary>
	Android,
	/// <summary>The UIKit look of the native iOS and Mac Catalyst controls.</summary>
	iOS,
}

/// <summary>The shape of a CheckBox's box.</summary>
public enum ImpellerCheckBoxShape
{
	/// <summary>A square with rounded corners (Material).</summary>
	Square,
	/// <summary>A circle (MAUI's iOS check box).</summary>
	Circle,
}

/// <summary>How a Switch draws.</summary>
public enum ImpellerSwitchShape
{
	/// <summary>A Material 3 switch: an outlined track while off, a thumb that grows when on.</summary>
	Material,
	/// <summary>A UISwitch: a filled pill without an outline and a white thumb (<see cref="ImpellerControlStyle.SwitchThumbWidth"/>, <see cref="ImpellerControlStyle.SwitchThumbShadow"/>).</summary>
	Cupertino,
}

/// <summary>
/// The look of the drawn CheckBox, Switch and navigation bar per platform: on iOS they follow the native UIKit controls
/// (a round check box, a UISwitch), on Android and the other hosts the backend's Material look. A color left null falls
/// back to the theme's tokens; a control's own MAUI colors (CheckBox.Color, Switch.OnColor / ThumbColor) win over both.
/// </summary>
public sealed record ImpellerControlStyle
{
	/// <summary>The look these tokens were built for.</summary>
	public ImpellerControlLook Look { get; init; } = ImpellerControlLook.Drawn;

	// ── CheckBox ────────────────────────────────────────────────────────────

	public ImpellerCheckBoxShape CheckBoxShape { get; init; } = ImpellerCheckBoxShape.Square;

	/// <summary>The size a CheckBox asks for (its touch target).</summary>
	public double CheckBoxViewSize { get; init; } = 32;

	/// <summary>Side (or diameter) of the drawn box.</summary>
	public float CheckBoxSize { get; init; } = 18;

	/// <summary>Fill of a checked box; null uses <see cref="ImpellerTheme.Primary"/>.</summary>
	public RenderColor? CheckBoxColor { get; init; }

	/// <summary>Outline of an unchecked box; null uses <see cref="ImpellerTheme.OnSurfaceMuted"/>.</summary>
	public RenderColor? CheckBoxUncheckedColor { get; init; }

	/// <summary>The unchecked outline takes the check box's color (CheckBox.Color or <see cref="CheckBoxColor"/>), as UIKit tints it.</summary>
	public bool CheckBoxOutlineFollowsColor { get; init; }

	/// <summary>The check mark; null uses <see cref="ImpellerTheme.OnPrimary"/>.</summary>
	public RenderColor? CheckMarkColor { get; init; }

	/// <summary>Draws the Material hover / press halo around the box.</summary>
	public bool CheckBoxHalo { get; init; } = true;

	// ── Switch ──────────────────────────────────────────────────────────────

	public ImpellerSwitchShape SwitchShape { get; init; } = ImpellerSwitchShape.Material;

	/// <summary>Size of the track (the size the switch asks for).</summary>
	public float SwitchWidth { get; init; } = 52;
	public float SwitchHeight { get; init; } = 32;

	/// <summary>Track of a switch that is on; null uses <see cref="ImpellerTheme.Primary"/>.</summary>
	public RenderColor? SwitchOnColor { get; init; }

	/// <summary>Track of a switch that is off; null uses <see cref="ImpellerTheme.SurfaceVariant"/>.</summary>
	public RenderColor? SwitchOffColor { get; init; }

	/// <summary>
	/// Width of a <see cref="ImpellerSwitchShape.Cupertino"/> thumb; 0 draws a circle (the thumb's height). The iOS 26 UISwitch
	/// has a capsule thumb wider than it is tall.
	/// </summary>
	public float SwitchThumbWidth { get; init; }

	/// <summary>Draws a soft shadow under a <see cref="ImpellerSwitchShape.Cupertino"/> thumb (the UISwitch before iOS 26).</summary>
	public bool SwitchThumbShadow { get; init; } = true;

	/// <summary>Thumb; null uses the Material thumb colors (<see cref="ImpellerTheme.OnSurfaceMuted"/> off, <see cref="ImpellerTheme.OnPrimary"/> on).</summary>
	public RenderColor? SwitchThumbColor { get; init; }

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

	// ── Text and picker fields ──────────────────────────────────────────────

	/// <summary>
	/// The frame of an Entry (and the prompt dialog's field): the drawn outlined box, UITextField's RoundedRect border on
	/// iOS (MauiTextField), the EditText underline on Android. An app removes it from one field with
	/// <see cref="ImpellerViewProperties.ShowFrameProperty"/> (false), from every field with <see cref="WithoutFieldFrames"/>.
	/// </summary>
	public ImpellerFieldFrameStyle EntryFrame { get; init; } = new();

	/// <summary>The frame of an Editor: the outlined box, none on iOS (a UITextView has no border), the EditText underline on Android.</summary>
	public ImpellerFieldFrameStyle EditorFrame { get; init; } = new();

	/// <summary>
	/// The frame of a SearchBar: the outlined box, UISearchBar's capsule search field with a magnifying glass on iOS, the
	/// SearchView's magnifying glass and underline on Android.
	/// </summary>
	public ImpellerFieldFrameStyle SearchBarFrame { get; init; } = new() { Padding = new Thickness(16, 8) };

	/// <summary>
	/// The frame of a Picker, DatePicker or TimePicker field: the outlined box, UITextField's RoundedRect border on iOS
	/// (MAUI's MauiPicker), the EditText underline on Android.
	/// </summary>
	public ImpellerFieldFrameStyle PickerFrame { get; init; } = new();

	/// <summary>
	/// These tokens with no frame on any Entry, Editor, SearchBar or picker field (each keeps its text padding and the
	/// SearchBar its magnifying glass): set as a theme's <see cref="ImpellerTheme.Controls"/> to theme the frames away.
	/// </summary>
	public ImpellerControlStyle WithoutFieldFrames() => this with
	{
		EntryFrame = EntryFrame.WithoutFrame(),
		EditorFrame = EditorFrame.WithoutFrame(),
		SearchBarFrame = SearchBarFrame.WithoutFrame(),
		PickerFrame = PickerFrame.WithoutFrame(),
	};

	// ── Scrolling ───────────────────────────────────────────────────────────

	/// <summary>
	/// How scroll views behave past their edges (rubber band, bounce); null uses the platform's
	/// (<see cref="ImpellerOverscrollStyle.ForPlatform"/>: Apple's rubber band on iOS, Mac Catalyst, macOS and Safari, a light
	/// one on Android, a slight bounce elsewhere). <see cref="ImpellerOverscrollStyle.None"/> turns it off everywhere.
	/// </summary>
	public ImpellerOverscrollStyle? Overscroll { get; init; }

	/// <summary>The overscroll in effect: <see cref="Overscroll"/>, else the platform's.</summary>
	public ImpellerOverscrollStyle EffectiveOverscroll => Overscroll ?? ImpellerOverscrollStyle.ForPlatform();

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
	public static ImpellerControlLook CurrentLook
		=> OperatingSystem.IsBrowser() ? ImpellerControlLook.Drawn
			: OperatingSystem.IsAndroid() ? ImpellerControlLook.Android
			: OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ? ImpellerControlLook.iOS
			: ImpellerControlLook.Drawn;

	/// <summary>The default tokens for a look, light or dark.</summary>
	public static ImpellerControlStyle For(ImpellerControlLook look, bool dark, bool highContrast = false) => look switch
	{
		// Android: the Material controls, placed as SwitchCompat places its track (at the end of a wide view), and the
		// Material Toolbar's title (72 from the start after the navigation button, no line under the bar).
		ImpellerControlLook.Android => Material(dark, highContrast),
		ImpellerControlLook.iOS => UIKit(dark, highContrast),
		// macOS: AppKit controls barely react to the pointer; a faint wash says what a click would hit.
		_ when OperatingSystem.IsMacOS() => new ImpellerControlStyle { HoverOpacity = 0.05 },
		_ => new ImpellerControlStyle(),
	};

	// Android: the Material controls, placed as SwitchCompat places its track (at the end of a wide view), and the
	// Material Toolbar's title (72 from the start after the navigation button, no line under the bar). MAUI's Entry,
	// Editor and pickers are AppCompat EditTexts and its SearchBar a SearchView (iconifiedByDefault false): the
	// abc_edit_text_material / abc_textfield_search_material underline, inset 4 from the sides and 8 above the bottom,
	// tinted colorControlNormal (textColorSecondary: black at 54% light, white at 70% dark) and colorControlActivated
	// while focused; the SearchView puts its magnifying glass (search_mag_icon, a 32 wide slot) before the underline.
	static ImpellerControlStyle Material(bool dark, bool highContrast)
	{
		var line = highContrast
			? dark ? RenderColors.White : new RenderColor(0, 0, 0, 0xFF)
			: dark ? new RenderColor(0xFF, 0xFF, 0xFF, 0xB3) : new RenderColor(0, 0, 0, 0x8A);
		var editText = new ImpellerFieldFrameStyle
		{
			Kind = ImpellerFieldFrame.Underline,
			Color = line,
			// The EditText's text: 4 in from the underline's ends, clear of the line under it.
			Padding = new Thickness(8, 10, 8, 13),
		};
		return new ImpellerControlStyle
		{
			Look = ImpellerControlLook.Android,
			SwitchFillAlignment = LayoutAlignment.End,
			NavigationBarSeparator = false,
			NavigationBarTitleInsetWithButton = 72,
			EntryFrame = editText,
			EditorFrame = editText,
			SearchBarFrame = editText with
			{
				Inset = new Thickness(36, 0, 0, 0),
				Padding = new Thickness(44, 10, 8, 13),
				IconCenter = 24,
				IconColor = line,
			},
			PickerFrame = new ImpellerFieldFrameStyle { Kind = ImpellerFieldFrame.Underline, Color = line },
		};
	}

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
	// and a one-pixel edge, #CCCCCC light and #333333 dark; MAUI's Entry (MauiTextField, BorderStyle RoundedRect) is the
	// same box with its text 7 in. Its Editor is a UITextView: no border, the text 5 in (lineFragmentPadding) and 8 down
	// (textContainerInset). Its SearchBar is a UISearchBar; on iOS 26 and later (measured on the iOS 27 simulator) a 70
	// tall bar holding a capsule field inset 9, filled #FAFAFA light / #202020 dark with a hairline rim (#E5E5E5 /
	// #5A5A5A), a label-colored magnifying glass centered 26.5 from the start and the text 44 in. Before iOS 26 (UIKit's
	// documented look, not measured) a 56 tall bar with a 36 tall field inset 8 x 10, radius 10, filled tertiarySystemFill
	// with no edge, and a secondaryLabel glass.
	static ImpellerControlStyle UIKit(bool dark, bool highContrast)
	{
		var modern = IsModernUIKit;
		var roundedRect = new ImpellerFieldFrameStyle
		{
			Kind = ImpellerFieldFrame.RoundedRect,
			Color = highContrast
				// Increased contrast: a systemGray edge (a stronger edge than the measured one; not measured).
				? new RenderColor(0x8E, 0x8E, 0x93)
				: dark ? new RenderColor(0x33, 0x33, 0x33) : new RenderColor(0xCC, 0xCC, 0xCC),
			Width = 0.5f,
			CornerRadius = 5,
			Fill = dark ? new RenderColor(0, 0, 0) : RenderColors.White,
		};
		var searchField = modern
			? new ImpellerFieldFrameStyle
			{
				Kind = ImpellerFieldFrame.Filled,
				Fill = dark ? new RenderColor(0x20, 0x20, 0x20) : new RenderColor(0xFA, 0xFA, 0xFA),
				Color = highContrast
					? new RenderColor(0x8E, 0x8E, 0x93)
					: dark ? new RenderColor(0x5A, 0x5A, 0x5A) : new RenderColor(0xE5, 0xE5, 0xE5),
				Width = 0.5f,
				CornerRadius = 1000,
				Inset = new Thickness(9),
				Padding = new Thickness(44, 9, 25, 9),
				MinHeight = 70,
				IconCenter = 26.5,
				IconColor = dark ? RenderColors.White : RenderColors.Black,
			}
			: new ImpellerFieldFrameStyle
			{
				Kind = ImpellerFieldFrame.Filled,
				Fill = dark ? new RenderColor(0x76, 0x76, 0x80, 0x3D) : new RenderColor(0x76, 0x76, 0x80, 0x1F),
				Width = 0,
				CornerRadius = 10,
				Inset = new Thickness(8, 10),
				Padding = new Thickness(36, 10, 16, 10),
				MinHeight = 56,
				IconCenter = 22,
				IconColor = dark ? new RenderColor(0xEB, 0xEB, 0xF5, 0x99) : new RenderColor(0x3C, 0x3C, 0x43, 0x99),
			};
		var offColor = modern
			? dark
				? new RenderColor(0xEB, 0xEB, 0xF5, (byte)(highContrast ? 0x8C : 0x4C))
				: new RenderColor(0x3C, 0x3C, 0x43, (byte)(highContrast ? 0xB2 : 0x4C))
			: new RenderColor(0x78, 0x78, 0x80, (byte)(dark ? 0x52 : highContrast ? 0x3D : 0x29));
		return new ImpellerControlStyle
		{
			Look = ImpellerControlLook.iOS,
			CheckBoxShape = ImpellerCheckBoxShape.Circle,
			CheckBoxViewSize = 44,
			CheckBoxSize = 18,
			CheckBoxColor = highContrast
				? dark ? RenderColor.Parse("#409CFF") : RenderColor.Parse("#0040DD")
				: dark ? RenderColor.Parse("#0A84FF") : RenderColor.Parse("#007AFF"),
			CheckBoxOutlineFollowsColor = true,
			CheckMarkColor = RenderColors.White,
			CheckBoxHalo = false,
			SwitchShape = ImpellerSwitchShape.Cupertino,
			SwitchWidth = modern ? 63 : 51,
			SwitchHeight = modern ? 28 : 31,
			SwitchThumbWidth = modern ? 37 : 0,
			SwitchThumbShadow = !modern,
			// systemGreen; its increased-contrast variants changed in iOS 26.
			SwitchOnColor = highContrast
				? modern
					? dark ? RenderColor.Parse("#4AD968") : RenderColor.Parse("#008932")
					: dark ? RenderColor.Parse("#30DB5B") : RenderColor.Parse("#248A3D")
				: dark ? RenderColor.Parse("#30D158") : RenderColor.Parse("#34C759"),
			SwitchOffColor = offColor,
			SwitchThumbColor = RenderColors.White,
			SwitchFillAlignment = LayoutAlignment.Start,
			EntryFrame = roundedRect with { Padding = new Thickness(7, 6) },
			EditorFrame = ImpellerFieldFrameStyle.None with { Padding = new Thickness(5, 8) },
			SearchBarFrame = searchField,
			PickerFrame = roundedRect,
			// The iPad pointer's highlight: a faint platter under what the pointer is over.
			HoverOpacity = 0.06,
		};
	}
}
