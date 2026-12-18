using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes;

/// <summary>Which of a theme's field frames a view takes (<see cref="ThemeControls"/>' EntryFrame, EditorFrame, ...).</summary>
public enum ThemeFieldKind
{
	Entry,
	Editor,
	SearchBar,
	/// <summary>A Picker, DatePicker or TimePicker.</summary>
	Picker,
}

/// <summary>The theme, and its light or dark variant, that styles one field.</summary>
public sealed record ThemeFieldTheme(MauiTheme Theme, bool Dark)
{
	public ThemeVariant Variant => Theme.Variant(Dark);
}

/// <summary>
/// The theme a text or picker field is styled with, as an attached property the theme's implicit styles set on every
/// Entry, Editor, SearchBar, Picker, DatePicker and TimePicker. A backend bridge (Platform.Maui.Themes.Skia, .Impeller,
/// .Graphics, .Web) draws the field in that theme's frame: outlined, underlined, filled or a rounded rect. Because it
/// comes from the styles, it follows the theme wherever its styles apply: the whole app (<see cref="MauiThemes.Apply"/>)
/// or one part of it (<see cref="ThemeStyles.Create"/> merged into a view's resources).
/// </summary>
public static class ThemeField
{
	public static readonly BindableProperty ThemeProperty =
		BindableProperty.CreateAttached("MauiThemesField", typeof(ThemeFieldTheme), typeof(ThemeField), null);

	public static ThemeFieldTheme? GetTheme(BindableObject view) => (ThemeFieldTheme?)view.GetValue(ThemeProperty);

	public static void SetTheme(BindableObject view, ThemeFieldTheme? value) => view.SetValue(ThemeProperty, value);

	/// <summary>The kind of field <paramref name="view"/> is.</summary>
	public static ThemeFieldKind KindOf(object view) => view switch
	{
		Editor => ThemeFieldKind.Editor,
		SearchBar => ThemeFieldKind.SearchBar,
		Picker or DatePicker or TimePicker => ThemeFieldKind.Picker,
		_ => ThemeFieldKind.Entry,
	};

	/// <summary>The frame <paramref name="theme"/> defines for <paramref name="kind"/>; null leaves it to its base look.</summary>
	public static ThemeFieldFrame? FrameOf(ThemeFieldTheme theme, ThemeFieldKind kind)
	{
		var controls = theme.Variant.Controls;
		return kind switch
		{
			ThemeFieldKind.Editor => controls.EditorFrame,
			ThemeFieldKind.SearchBar => controls.SearchBarFrame,
			ThemeFieldKind.Picker => controls.PickerFrame,
			_ => controls.EntryFrame,
		};
	}
}

/// <summary>
/// A field's frame with every value settled, for a backend that styles fields itself rather than drawing them
/// (Platform.Maui.Themes.Web): the theme's own frame, else its base look's (the iOS rounded rect, the Android
/// underline, the drawn outline), with the colors and radius it leaves out taken from the theme.
/// </summary>
public sealed record ThemeFieldStyle
{
	public required ThemeFieldFrameKind Kind { get; init; }
	/// <summary>The edge or underline at rest (none for a Filled frame <see cref="Width"/> 0).</summary>
	public required Color Edge { get; init; }
	/// <summary>The edge under the pointer (an Outline frame).</summary>
	public required Color HoverEdge { get; init; }
	/// <summary>The edge or underline while focused or open (an Outline or Underline frame).</summary>
	public required Color ActiveEdge { get; init; }
	public required float Width { get; init; }
	public required float CornerRadius { get; init; }
	/// <summary>The fill; null leaves the field clear (an underline or no frame).</summary>
	public Color? Fill { get; init; }
	public Thickness? Padding { get; init; }
	public double MinHeight { get; init; }
	public double IconCenter { get; init; }
	public required Color IconColor { get; init; }
	/// <summary>The accent of the field's own pop-ups (a browser's calendar, clock, check marks).</summary>
	public required Color Accent { get; init; }
	public required bool Dark { get; init; }
}

public static class ThemeFieldStyles
{
	/// <summary>The settled frame <paramref name="theme"/> gives a field of <paramref name="kind"/>.</summary>
	public static ThemeFieldStyle Resolve(ThemeFieldTheme theme, ThemeFieldKind kind)
	{
		var variant = theme.Variant;
		var palette = variant.Palette;
		var frame = ThemeField.FrameOf(theme, kind) ?? LookFrame(variant.Controls.BaseLook, kind, theme.Dark);
		var filled = frame.Kind is ThemeFieldFrameKind.Filled or ThemeFieldFrameKind.RoundedRect or ThemeFieldFrameKind.Outline
			or ThemeFieldFrameKind.FilledUnderline;
		return new ThemeFieldStyle
		{
			Kind = frame.Kind,
			Edge = frame.Color ?? palette.Outline,
			HoverEdge = frame.Kind switch
			{
				ThemeFieldFrameKind.Outline => palette.OnSurfaceVariant,
				ThemeFieldFrameKind.FilledUnderline => palette.OnSurface,
				_ => frame.Color ?? palette.Outline,
			},
			ActiveEdge = frame.Kind is ThemeFieldFrameKind.Outline or ThemeFieldFrameKind.Underline or ThemeFieldFrameKind.FilledUnderline
				? palette.Primary
				: frame.Color ?? palette.Outline,
			Width = frame.Width,
			CornerRadius = frame.Kind == ThemeFieldFrameKind.Underline ? 0 : frame.CornerRadius ?? theme.Theme.Shape.ControlRadius,
			Fill = filled ? frame.Fill ?? palette.Surface : null,
			Padding = frame.Padding,
			MinHeight = frame.MinHeight,
			IconCenter = kind == ThemeFieldKind.SearchBar ? frame.IconCenter : 0,
			IconColor = frame.IconColor ?? palette.OnSurfaceVariant,
			Accent = palette.Primary,
			Dark = theme.Dark,
		};
	}

	// The frames of the backends' built-in looks (SkiaControlStyle and its siblings), for a theme that keeps them.
	static ThemeFieldFrame LookFrame(ThemeLook look, ThemeFieldKind kind, bool dark) => look switch
	{
		ThemeLook.Material => kind == ThemeFieldKind.SearchBar
			? AndroidEditText(dark) with { Padding = new Thickness(40, 10, 8, 13), IconCenter = 20 }
			: AndroidEditText(dark),
		ThemeLook.Cupertino => kind switch
		{
			// A UITextView has no border.
			ThemeFieldKind.Editor => new ThemeFieldFrame { Kind = ThemeFieldFrameKind.None },
			// UISearchBar's search field: a gray capsule with the magnifying glass.
			ThemeFieldKind.SearchBar => new ThemeFieldFrame
			{
				Kind = ThemeFieldFrameKind.Filled,
				Width = 0,
				CornerRadius = 10,
				Fill = dark ? Color.FromRgba(0x76, 0x76, 0x80, 0x3D) : Color.FromRgba(0x76, 0x76, 0x80, 0x1F),
				Padding = new Thickness(30, 8, 10, 8),
				MinHeight = 36,
				IconCenter = 16,
				IconColor = dark ? Color.FromRgba(0xEB, 0xEB, 0xF5, 0x99) : Color.FromRgba(0x3C, 0x3C, 0x43, 0x99),
			},
			// UITextField's RoundedRect border.
			_ => new ThemeFieldFrame
			{
				Kind = ThemeFieldFrameKind.RoundedRect,
				Color = dark ? Color.FromRgb(0x33, 0x33, 0x33) : Color.FromRgb(0xCC, 0xCC, 0xCC),
				Width = 0.5f,
				CornerRadius = 5,
				Fill = dark ? Colors.Black : Colors.White,
			},
		},
		_ => kind == ThemeFieldKind.SearchBar
			? new ThemeFieldFrame { Padding = new Thickness(32, 8, 12, 8), IconCenter = 16 }
			: new ThemeFieldFrame(),
	};

	// The AppCompat EditText underline, tinted colorControlNormal.
	static ThemeFieldFrame AndroidEditText(bool dark) => new()
	{
		Kind = ThemeFieldFrameKind.Underline,
		Color = dark ? Color.FromRgba(0xFF, 0xFF, 0xFF, 0xB3) : Color.FromRgba(0, 0, 0, 0x8A),
		Padding = new Thickness(4, 10, 4, 10),
	};
}
