using Microsoft.Maui;

namespace Platform.Maui.Themes;

/// <summary>A theme's geometry: corner radii, control sizes, padding and edge widths.</summary>
public sealed record ThemeShape
{
	/// <summary>Button corner radius; half the button's height or more makes a pill.</summary>
	public int ButtonRadius { get; init; } = 8;
	public Thickness ButtonPadding { get; init; } = new(16, 8);
	public double ButtonMinHeight { get; init; } = 36;
	/// <summary>The edge of an outlined button (and every edge of the High Contrast theme).</summary>
	public double BorderWidth { get; init; } = 1;

	/// <summary>Cards (Border StyleClass="Card").</summary>
	public double CardRadius { get; init; } = 12;
	public Thickness CardPadding { get; init; } = new(16);
	/// <summary>Cards draw an edge in OutlineVariant (Fluent, Adwaita); otherwise only their fill shows.</summary>
	public bool CardStroke { get; init; }

	/// <summary>The radius the drawn backends give controls without a frame of their own (menus, dialogs, chips).</summary>
	public float ControlRadius { get; init; } = 8;
	/// <summary>The height the drawn backends give a control that asks for none.</summary>
	public float ControlHeight { get; init; } = 36;
	public float FocusRingWidth { get; init; } = 2;

	/// <summary>Dividers (BoxView StyleClass="Divider").</summary>
	public double DividerThickness { get; init; } = 1;
}
