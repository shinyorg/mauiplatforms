using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>One tab of a <see cref="ImpellerTabBar"/>.</summary>
public sealed class ImpellerTab
{
	public string Title { get; set; } = "";
	public RenderImage? Icon { get; set; }
	public string? AutomationId { get; set; }
	public bool IsEnabled { get; set; } = true;
	/// <summary>A badge on the tab: null hides it, an empty string shows a dot, anything else is the text.</summary>
	public string? Badge { get; set; }
	public Color? BadgeColor { get; set; }
	public Color? BadgeTextColor { get; set; }
}

public enum ImpellerTabBarPlacement
{
	/// <summary>Text tabs along the top, with an underline under the selected one (desktop, top tabs).</summary>
	Top,
	/// <summary>Icon-and-label tabs along the bottom, the selected one in a pill (phones, Shell's TabBar).</summary>
	Bottom,
}

/// <summary>A row of tabs: TabbedPage's and Shell's tab bars. Click, or ←/→ with the bar focused, to select.</summary>
public class ImpellerTabBar : ImpellerView
{
	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	readonly List<(ImpellerTab Tab, TextLayout Title)> _tabs = new();
	int _selected;
	int _hover = -1;

	public ImpellerTabBar()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = ImpellerCursor.Hand;
		// A tab list (and a navigation landmark) holding the tabs.
		Semantics.Role = ImpellerSemanticRole.TabList;
		Semantics.Landmark = ImpellerLandmark.Navigation;
	}

	// The bar is a tab list; each tab is an item of it.
	protected internal override void AddVirtualSemantics(List<ImpellerVirtualSemantic> items)
	{
		var origin = ToRoot(Point.Zero);
		items.AddRange(_tabs.Select((t, i) =>
		{
			var rect = TabRect(i);
			var label = string.IsNullOrEmpty(t.Tab.Badge) ? t.Tab.Title : $"{t.Tab.Title}, {t.Tab.Badge}";
			return new ImpellerVirtualSemantic(ImpellerSemanticRole.Tab, label, new Rect(origin.X + rect.X, origin.Y + rect.Y, rect.Width, rect.Height), i == _selected);
		}));
	}

	public event EventHandler<int>? TabSelected;

	public ImpellerTabBarPlacement Placement { get; set; }

	public Color? BarBackgroundColor { get; set; }
	public Paint? BarBackground { get; set; }
	public Color? SelectedColor { get; set; }
	public Color? UnselectedColor { get; set; }

	/// <summary>Tabs share the width equally (bottom bars) rather than sizing to their titles (scrolling top tabs).</summary>
	public bool FillWidth { get; set; } = true;

	public double PreferredHeight => Placement == ImpellerTabBarPlacement.Bottom ? 64 : 48;

	public int SelectedIndex
	{
		get => _selected;
		set
		{
			_selected = value;
			Invalidate();
		}
	}

	public int Count => _tabs.Count;

	public void SetTabs(IEnumerable<ImpellerTab> tabs)
	{
		_tabs.Clear();
		foreach (var tab in tabs)
			_tabs.Add((tab, Layout(tab)));
		Invalidate();
		InvalidateLayout();
	}

	public void SetBadge(int index, string? badge, Color? color = null, Color? textColor = null)
	{
		if (index >= 0 && index < _tabs.Count)
		{
			_tabs[index].Tab.Badge = badge;
			_tabs[index].Tab.BadgeColor = color;
			_tabs[index].Tab.BadgeTextColor = textColor;
			Invalidate();
		}
	}

	public void SetIcon(int index, RenderImage? icon)
	{
		if (index >= 0 && index < _tabs.Count)
		{
			_tabs[index].Tab.Icon = icon;
			Invalidate();
		}
	}

	TextLayout Layout(ImpellerTab tab)
		=> new(tab.Title, new TextStyle { FontSize = Placement == ImpellerTabBarPlacement.Bottom ? 12 : 14, FontWeight = 600, Color = RenderColors.Black },
			new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 });

	protected override void OnThemeChanged()
	{
		for (var i = 0; i < _tabs.Count; i++)
			_tabs[i] = (_tabs[i].Tab, Layout(_tabs[i].Tab));
		base.OnThemeChanged();
	}

	public override Size Measure(double widthConstraint, double heightConstraint) => new(double.IsFinite(widthConstraint) ? widthConstraint : 400, PreferredHeight);

	/// <summary>
	/// The part of the bar under the system's UI (the home indicator or navigation bar below a bottom bar, the status
	/// bar above a top one, landscape side rails): the background covers it, the tabs stay out of it. The bar's frame
	/// includes it.
	/// </summary>
	public Thickness SafeInsets { get; set; }

	Rect TabRect(int index)
	{
		if (_tabs.Count == 0)
			return Rect.Zero;
		var safe = SafeInsets;
		var area = new Rect(safe.Left, safe.Top, Math.Max(0, Width - safe.HorizontalThickness), Math.Max(0, Height - safe.VerticalThickness));
		if (FillWidth || Placement == ImpellerTabBarPlacement.Bottom)
		{
			var width = area.Width / _tabs.Count;
			var x = IsRightToLeft ? area.Width - (index + 1) * width : index * width;
			return new Rect(area.X + x, area.Y, width, area.Height);
		}
		var left = 8.0;
		for (var i = 0; i < index; i++)
			left += _tabs[i].Title.Size.Width + 32;
		var w = _tabs[index].Title.Size.Width + 32;
		return new Rect(area.X + (IsRightToLeft ? area.Width - left - w : left), area.Y, w, area.Height);
	}

	int TabAt(Point p) => Enumerable.Range(0, _tabs.Count).FirstOrDefault(i => TabRect(i).Contains(p), -1);

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var paint = ImpellerPaints.Fill(BarBackground, Bounds) ?? new RenderPaint { Color = BarBackgroundColor?.ToRender() ?? (Placement == ImpellerTabBarPlacement.Bottom ? theme.Surface : theme.Background) };
		if (BarBackground is null && BarBackgroundColor is not null)
			paint.Color = BarBackgroundColor.ToRender();
		canvas.DrawRect(Bounds.ToRenderRect(), paint);
		var line = new RenderPaint { Color = theme.Outline.WithOpacity(0.6) };
		canvas.DrawRect(0, Placement == ImpellerTabBarPlacement.Bottom ? 0 : (float)Height - 1, (float)Width, 1, line);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var selectedColor = SelectedColor?.ToRender() ?? theme.Primary;
		var unselectedColor = UnselectedColor?.ToRender() ?? theme.OnSurfaceMuted;
		var paint = new RenderPaint { IsAntialias = true };
		for (var i = 0; i < _tabs.Count; i++)
		{
			var (tab, title) = _tabs[i];
			var rect = TabRect(i);
			var selected = i == _selected;
			var color = (selected ? selectedColor : unselectedColor).WithOpacity(tab.IsEnabled ? 1 : 0.4);

			// The hover state layer over the tab under the pointer.
			if (i == _hover && tab.IsEnabled && theme.Controls.HoverLayerOpacity > 0)
			{
				paint.Color = theme.OnSurface.WithOpacity(theme.Controls.HoverLayerOpacity);
				canvas.DrawRect(rect.ToRenderRect(), paint);
			}

			if (Placement == ImpellerTabBarPlacement.Bottom && tab.Icon is null)
			{
				// No icon: the label sits centred, inside the pill when selected.
				var labelWidth = Math.Min(title.Size.Width, rect.Width - 24);
				if (selected)
				{
					paint.Color = theme.PrimaryContainer;
					var shape = ImpellerPaints.RoundRect(new Rect(rect.Center.X - labelWidth / 2 - 14, rect.Center.Y - 16, labelWidth + 28, 32), 16);
					canvas.DrawRoundRect(shape, paint);
				}
				DrawTitle(canvas, title, rect.Center.X - labelWidth / 2, rect.Center.Y - title.Size.Height / 2, labelWidth, color);
				DrawBadge(canvas, tab, new Point(rect.Center.X + labelWidth / 2 + 6, rect.Center.Y - 12));
			}
			else if (Placement == ImpellerTabBarPlacement.Bottom)
			{

				var iconY = rect.Y + 10;
				var pill = new Rect(rect.Center.X - 28, iconY - 2, 56, 30);
				if (selected)
				{
					paint.Color = theme.PrimaryContainer;
					var shape = ImpellerPaints.RoundRect(pill, 15);
					canvas.DrawRoundRect(shape, paint);
				}
				DrawIcon(canvas, tab, new Rect(rect.Center.X - 12, iconY + 1, 24, 24), color);
				var tx = rect.X + (rect.Width - Math.Min(title.Size.Width, rect.Width - 8)) / 2;
				DrawTitle(canvas, title, tx, rect.Bottom - 8 - title.Size.Height, rect.Width - 8, color);
				DrawBadge(canvas, tab, new Point(rect.Center.X + 14, iconY + 2));
			}
			else
			{
				var hasIcon = tab.Icon is not null;
				var contentWidth = title.Size.Width + (hasIcon ? 26 : 0);
				var x = rect.X + (rect.Width - Math.Min(contentWidth, rect.Width - 16)) / 2;
				if (hasIcon)
				{
					DrawIcon(canvas, tab, new Rect(x, rect.Center.Y - 10, 20, 20), color);
					x += 26;
				}
				DrawTitle(canvas, title, x, rect.Center.Y - title.Size.Height / 2, rect.Width - 16 - (hasIcon ? 26 : 0), color);
				DrawBadge(canvas, tab, new Point(x + title.Size.Width + 4, rect.Center.Y - 10));
				if (selected)
				{
					paint.Color = selectedColor;
					var underline = ImpellerPaints.RoundRect(new Rect(rect.X + 12, rect.Bottom - 3, rect.Width - 24, 3), 1.5);
					canvas.DrawRoundRect(underline, paint);
				}
			}
		}
		if (IsFocused && Root?.ShowFocusRings == true && _selected >= 0 && _selected < _tabs.Count)
			ImpellerControlChrome.DrawFocusRing(canvas, TabRect(_selected).Inflate(-4, -4), 6);
	}

	static void DrawTitle(ImpellerCanvas canvas, TextLayout title, double x, double y, double maxWidth, RenderColor color)
	{
		var bounds = new RenderRect((float)x - 2, (float)y - 2, (float)(x + Math.Min(title.Size.Width, maxWidth) + 2), (float)(y + title.Size.Height + 2));
		var save = canvas.Save();
		canvas.ClipRect(bounds);
		// In the state color; emoji in a title keep their colors.
		title.Draw(canvas, (float)x, (float)y, (float)Math.Min(title.Size.Width, maxWidth), color);
		canvas.RestoreToCount(save);
	}

	static void DrawIcon(ImpellerCanvas canvas, ImpellerTab tab, Rect rect, RenderColor color)
	{
		if (tab.Icon is not { } icon)
			return;
		var paint = new RenderPaint { IsAntialias = true, ColorFilter = RenderColorFilter.CreateBlendMode(color, RenderBlendMode.SrcIn) };
		var dest = Controls.ImpellerImages.AspectRect(Aspect.AspectFit, new Size(icon.Width, icon.Height), rect);
		canvas.DrawImage(icon, dest.ToRenderRect(), new RenderSamplingOptions(RenderFilterMode.Linear, RenderMipmapMode.Linear), paint);
	}

	static void DrawBadge(ImpellerCanvas canvas, ImpellerTab tab, Point at)
	{
		if (tab.Badge is null)
			return;
		var theme = ImpellerTheme.Current;
		var paint = new RenderPaint { IsAntialias = true, Color = tab.BadgeColor?.ToRender() ?? theme.Error };
		if (tab.Badge.Length == 0)
		{
			canvas.DrawCircle((float)at.X + 4, (float)at.Y - 2, 4, paint);
			return;
		}
		var text = new TextLayout(tab.Badge, new TextStyle { FontSize = 10, FontWeight = 700, Color = tab.BadgeTextColor?.ToRender() ?? RenderColors.White }, new TextLayoutOptions());
		var width = Math.Max(16, text.Size.Width + 8);
		var rect = new Rect(at.X, at.Y - 8, width, 16);
		var shape = ImpellerPaints.RoundRect(rect, 8);
		canvas.DrawRoundRect(shape, paint);
		text.Draw(canvas, (float)(rect.X + (width - text.Size.Width) / 2), (float)(rect.Y + (16 - text.Size.Height) / 2), (float)text.Size.Width);
	}

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		var hover = TabAt(e.Position);
		if (hover != _hover)
		{
			_hover = hover;
			Invalidate();
		}
	}

	protected override void OnPointerExited(ImpellerPointerEventArgs e)
	{
		_hover = -1;
		Invalidate();
	}

	protected override void OnPointerPressed(ImpellerPointerEventArgs e) => e.Handled = true;

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		var index = TabAt(e.Position);
		if (index >= 0 && _tabs[index].Tab.IsEnabled)
			TabSelected?.Invoke(this, index);
	}

	protected override void OnKeyDown(ImpellerKeyEventArgs e)
	{
		var direction = e.Key switch { "ArrowRight" => 1, "ArrowLeft" => -1, _ => 0 } * (IsRightToLeft ? -1 : 1);
		if (direction == 0 || _tabs.Count == 0)
			return;
		e.Handled = true;
		var next = (_selected + direction + _tabs.Count) % _tabs.Count;
		TabSelected?.Invoke(this, next);
	}
}
