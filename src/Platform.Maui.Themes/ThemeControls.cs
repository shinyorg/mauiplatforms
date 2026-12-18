using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using LayoutAlignment = Microsoft.Maui.Primitives.LayoutAlignment;

namespace Platform.Maui.Themes;

/// <summary>The drawn backends' built-in control look a theme starts from.</summary>
public enum ThemeLook
{
	/// <summary>The drawn look: outlined fields, a Material switch, square check boxes.</summary>
	Drawn,
	/// <summary>Material, placed as Android places it.</summary>
	Material,
	/// <summary>UIKit: a round check box, a UISwitch, rounded-rect fields, a capsule search field.</summary>
	Cupertino,
}

public enum ThemeCheckBoxShape
{
	Square,
	Circle,
}

public enum ThemeSwitchShape
{
	/// <summary>An outlined track while off, a thumb that grows when on.</summary>
	Material,
	/// <summary>A filled pill and a white thumb.</summary>
	Cupertino,
}

public enum ThemeFieldFrameKind
{
	/// <summary>No frame.</summary>
	None,
	/// <summary>A box outlined at rest, in the primary color while focused.</summary>
	Outline,
	/// <summary>A box with a fixed hairline edge.</summary>
	RoundedRect,
	/// <summary>A line under the text.</summary>
	Underline,
	/// <summary>A filled shape, optionally edged.</summary>
	Filled,
	/// <summary>Material 3's filled text field: a container with rounded top corners and a line along its bottom.</summary>
	FilledUnderline,
}

/// <summary>The frame of one kind of field on the drawn backends (see the backends' FieldFrameStyle).</summary>
public sealed record ThemeFieldFrame
{
	public ThemeFieldFrameKind Kind { get; init; } = ThemeFieldFrameKind.Outline;
	/// <summary>The edge or underline at rest; null uses the palette's Outline.</summary>
	public Color? Color { get; init; }
	public float Width { get; init; } = 1;
	/// <summary>Corner radius; null uses the shape's ControlRadius.</summary>
	public float? CornerRadius { get; init; }
	/// <summary>The fill of a boxed or filled frame; null uses the palette's Surface.</summary>
	public Color? Fill { get; init; }
	public Thickness Inset { get; init; }
	/// <summary>Where the text sits; null keeps the field's own padding.</summary>
	public Thickness? Padding { get; init; }
	public double MinHeight { get; init; }
	/// <summary>A SearchBar's magnifying glass: its center's distance from the start edge; 0 draws none.</summary>
	public double IconCenter { get; init; }
	public Color? IconColor { get; init; }
}

/// <summary>
/// How the drawn backends (Skia, Impeller, Maui.Graphics) draw a theme's controls: a built-in look
/// (<see cref="BaseLook"/>) and the properties the theme changes on it. A null property keeps the look's. Native MAUI
/// and Platform.Maui.Web keep the platform's own control shapes and take only the theme's colors, fonts and sizes.
/// </summary>
public sealed record ThemeControls
{
	public ThemeLook BaseLook { get; init; } = ThemeLook.Drawn;

	public ThemeCheckBoxShape? CheckBoxShape { get; init; }
	/// <summary>The size a CheckBox asks for (its touch target).</summary>
	public double? CheckBoxViewSize { get; init; }
	/// <summary>Side (or diameter) of the drawn box.</summary>
	public float? CheckBoxSize { get; init; }
	public Color? CheckBoxColor { get; init; }
	public Color? CheckBoxUncheckedColor { get; init; }
	public bool? CheckBoxOutlineFollowsColor { get; init; }
	public Color? CheckMarkColor { get; init; }
	public bool? CheckBoxHalo { get; init; }

	public ThemeSwitchShape? SwitchShape { get; init; }
	public float? SwitchWidth { get; init; }
	public float? SwitchHeight { get; init; }
	/// <summary>Width of a Cupertino thumb; 0 is a circle.</summary>
	public float? SwitchThumbWidth { get; init; }
	public bool? SwitchThumbShadow { get; init; }
	public Color? SwitchOnColor { get; init; }
	public Color? SwitchOffColor { get; init; }
	public Color? SwitchThumbColor { get; init; }
	public LayoutAlignment? SwitchFillAlignment { get; init; }

	public bool? NavigationBarSeparator { get; init; }
	public double? NavigationBarTitleInsetWithButton { get; init; }

	public ThemeFieldFrame? EntryFrame { get; init; }
	public ThemeFieldFrame? EditorFrame { get; init; }
	public ThemeFieldFrame? SearchBarFrame { get; init; }
	public ThemeFieldFrame? PickerFrame { get; init; }

	public bool? HoverHighlight { get; init; }
	public double? HoverOpacity { get; init; }
	public double? PressedOpacity { get; init; }
}
