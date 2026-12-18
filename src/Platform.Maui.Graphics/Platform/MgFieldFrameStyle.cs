using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>How a text or picker field (Entry, Editor, SearchBar, Picker, DatePicker, TimePicker) draws its frame.</summary>
public enum MgFieldFrame
{
	/// <summary>No frame: the field draws only the app's Background (a UITextView, a field themed away).</summary>
	None,
	/// <summary>A box filled with the surface and outlined, the outline in the primary color while open or focused (the drawn look; WinUI's TextBox and ComboBox).</summary>
	Outline,
	/// <summary>
	/// UITextField's RoundedRect border, which MAUI's iOS Entry (MauiTextField) and pickers use: an opaque box with a
	/// hairline edge that doesn't change while the field is focused or open.
	/// </summary>
	RoundedRect,
	/// <summary>
	/// The Material EditText underline (abc_edit_text_material) under MAUI's Android Entry, Editor and pickers: no box, a
	/// line under the text, thicker and in the primary color while focused or open. An app's Background fills the view
	/// under the line.
	/// </summary>
	Underline,
	/// <summary>
	/// A filled shape with an optional hairline edge that doesn't change on focus: the iOS search field (UISearchBar's
	/// capsule on iOS 26 and later, a rounded grey field before). A <see cref="MgFieldFrameStyle.CornerRadius"/> of half the
	/// height or more draws a capsule.
	/// </summary>
	Filled,
	/// <summary>
	/// Material 3's filled text field: a tinted container with rounded top corners and a square bottom, and a line along
	/// its bottom edge, 2 wide and in the primary color while focused or open, in the text color under the pointer.
	/// </summary>
	FilledUnderline,
}

/// <summary>
/// The frame of one kind of field (<see cref="MgControlStyle.EntryFrame"/>, <see cref="MgControlStyle.EditorFrame"/>,
/// <see cref="MgControlStyle.SearchBarFrame"/>, <see cref="MgControlStyle.PickerFrame"/>) and where the field's
/// text sits in it. A color left null falls back to the theme's tokens; the field's own Background wins over the fill.
/// </summary>
public sealed record MgFieldFrameStyle
{
	/// <summary>No frame (and no inset); the field keeps its text padding and search icon.</summary>
	public static MgFieldFrameStyle None { get; } = new() { Kind = MgFieldFrame.None };

	public MgFieldFrame Kind { get; init; } = MgFieldFrame.Outline;

	/// <summary>The frame's edge or underline at rest; null uses <see cref="MgTheme.Outline"/>.</summary>
	public RenderColor? Color { get; init; }

	/// <summary>Width of the frame's edge or underline at rest; 0 draws no edge around a filled frame.</summary>
	public float Width { get; init; } = 1;

	/// <summary>
	/// Corner radius of an <see cref="MgFieldFrame.Outline"/>, <see cref="MgFieldFrame.RoundedRect"/> or
	/// <see cref="MgFieldFrame.Filled"/> frame, at most half its height; null uses <see cref="MgTheme.CornerRadius"/>.
	/// </summary>
	public float? CornerRadius { get; init; }

	/// <summary>Fill of a boxed or filled frame; null uses <see cref="MgTheme.Surface"/>. The field's own Background wins.</summary>
	public RenderColor? Fill { get; init; }

	/// <summary>Where the frame sits inside the field's bounds (the bar around UISearchBar's field).</summary>
	public Thickness Inset { get; init; }

	/// <summary>
	/// Where a text field's text sits inside its bounds; null keeps the field's own padding. Pickers keep theirs.
	/// Applied while the field shows its frame (<see cref="MgViewProperties.ShowFrameProperty"/>).
	/// </summary>
	public Thickness? Padding { get; init; }

	/// <summary>The least height a text field asks for; 0 uses <see cref="MgTheme.ControlHeight"/>.</summary>
	public double MinHeight { get; init; }

	/// <summary>
	/// A SearchBar's magnifying glass: the distance from the field's start edge to the glass's center; 0 draws none.
	/// Drawn while the field shows its frame.
	/// </summary>
	public double IconCenter { get; init; }

	/// <summary>The magnifying glass; null uses <see cref="MgTheme.OnSurfaceMuted"/>.</summary>
	public RenderColor? IconColor { get; init; }

	/// <summary>This frame with no frame drawn, keeping the text padding, height and icon.</summary>
	public MgFieldFrameStyle WithoutFrame() => this with { Kind = MgFieldFrame.None, Inset = default };

	/// <summary>
	/// True when the frame fills the field (a box): the field's own Background is drawn as the frame's fill. Otherwise the
	/// field draws its Background as any view does and the frame (an underline) over it.
	/// </summary>
	internal bool FillsField => Kind is MgFieldFrame.Outline or MgFieldFrame.RoundedRect or MgFieldFrame.Filled or MgFieldFrame.FilledUnderline;

	/// <summary>
	/// Draws the frame of a field of <paramref name="size"/>: <paramref name="active"/> while it is focused or open,
	/// <paramref name="hovered"/> under the pointer; <paramref name="background"/> is the field's own Background. The
	/// <see cref="Inset"/> is mirrored right to left.
	/// </summary>
	internal void Draw(MgCanvas canvas, Size size, Paint? background, bool active, bool hovered, bool rightToLeft, MgTheme? theme = null)
	{
		theme ??= MgTheme.Current;
		var left = rightToLeft ? Inset.Right : Inset.Left;
		var bounds = new Rect(left, Inset.Top, Math.Max(0, size.Width - Inset.HorizontalThickness), Math.Max(0, size.Height - Inset.VerticalThickness));
		switch (Kind)
		{
			case MgFieldFrame.None:
				break;
			case MgFieldFrame.Underline:
				DrawUnderline(canvas, theme, bounds, active);
				break;
			case MgFieldFrame.Outline:
				DrawBox(canvas, theme, bounds, background, active, hovered);
				break;
			case MgFieldFrame.FilledUnderline:
				DrawFilledUnderline(canvas, theme, bounds, background, active, hovered);
				break;
			default:
				DrawBox(canvas, theme, bounds, background, active: false, hovered: false);
				break;
		}
	}

	// A filled box with an edge; an active outline gets a 2 wide primary edge, a hovered one a darker edge.
	void DrawBox(MgCanvas canvas, MgTheme theme, Rect bounds, Paint? background, bool active, bool hovered)
	{
		var width = active ? 2 : Width;
		var shapeBounds = bounds.Inflate(-width / 2, -width / 2);
		var radius = Math.Min(CornerRadius ?? theme.CornerRadius, Math.Min(shapeBounds.Width, shapeBounds.Height) / 2);
		var shape = MgPaints.RoundRect(shapeBounds, Math.Max(0, radius));
		var fill = new RenderPaint { IsAntialias = true, Color = Fill ?? theme.Surface };
		if (background is not null && !background.IsNullOrEmpty())
			MgPaints.Apply(fill, background, bounds);
		canvas.DrawRoundRect(shape, fill);
		if (width <= 0)
			return;
		var outline = new RenderPaint
		{
			IsAntialias = true,
			Style = RenderPaintStyle.Stroke,
			StrokeWidth = width,
			Color = active ? theme.Primary : hovered ? theme.OnSurfaceMuted : Color ?? theme.Outline,
		};
		canvas.DrawRoundRect(shape, outline);
	}

	// Material 3's filled field: the container's bottom corners are clipped away, leaving only the top ones round.
	void DrawFilledUnderline(MgCanvas canvas, MgTheme theme, Rect bounds, Paint? background, bool active, bool hovered)
	{
		var radius = (float)Math.Max(0, Math.Min(CornerRadius ?? theme.CornerRadius, Math.Min(bounds.Width, bounds.Height) / 2));
		canvas.Save();
		canvas.ClipRect(bounds.ToRenderRect());
		var shape = MgPaints.RoundRect(new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height + radius), radius);
		var fill = new RenderPaint { IsAntialias = true, Color = Fill ?? theme.Surface };
		if (background is not null && !background.IsNullOrEmpty())
			MgPaints.Apply(fill, background, bounds);
		canvas.DrawRoundRect(shape, fill);
		canvas.Restore();
		var height = active ? 2 : Width;
		var line = new RenderPaint { IsAntialias = true, Color = active ? theme.Primary : hovered ? theme.OnSurface : Color ?? theme.Outline };
		canvas.DrawRect((float)bounds.Left, (float)(bounds.Bottom - height), (float)bounds.Width, height, line);
	}

	// The Material EditText underline: inset 4 from the sides, 8 above the bottom.
	void DrawUnderline(MgCanvas canvas, MgTheme theme, Rect bounds, bool active)
	{
		var height = active ? 2 : Width;
		var line = new RenderPaint { IsAntialias = true, Color = active ? theme.Primary : Color ?? theme.Outline };
		canvas.DrawRect((float)bounds.Left + 4, (float)(bounds.Bottom - 8 - height), (float)Math.Max(0, bounds.Width - 8), height, line);
	}

	/// <summary>Draws the magnifying glass centered <see cref="IconCenter"/> from the start edge of a field <paramref name="size"/> wide.</summary>
	internal void DrawSearchIcon(MgCanvas canvas, Size size, bool rightToLeft, float opacity, MgTheme? theme = null)
	{
		if (IconCenter <= 0)
			return;
		theme ??= MgTheme.Current;
		var cx = (float)(rightToLeft ? size.Width - IconCenter : IconCenter);
		var cy = (float)(Inset.Top + (size.Height - Inset.VerticalThickness) / 2);
		var paint = new RenderPaint
		{
			IsAntialias = true,
			Style = RenderPaintStyle.Stroke,
			StrokeWidth = 1.6f,
			StrokeCap = RenderStrokeCap.Round,
			Color = (IconColor ?? theme.OnSurfaceMuted).WithOpacity(opacity),
		};
		// A 12 wide lens up and to the left of the center, its handle down to the right (mirrored right to left).
		const float radius = 5.5f;
		var lensX = cx + (rightToLeft ? 1.5f : -1.5f);
		var lensY = cy - 1.5f;
		canvas.DrawCircle(lensX, lensY, radius, paint);
		var dir = rightToLeft ? -1 : 1;
		var start = radius * 0.7071f;
		canvas.DrawLine(lensX + start * dir, lensY + start, lensX + (start + 4.5f) * dir, lensY + start + 4.5f, paint);
	}
}
