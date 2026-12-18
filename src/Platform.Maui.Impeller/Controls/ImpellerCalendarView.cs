using System.Globalization;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>
/// A month calendar shown inline: the backend's own calendar control, for handlers of calendar views (the counterpart of
/// UICalendarView, CalendarView or GtkCalendar). Navigate months with the chevrons or PageUp/PageDown, move the focused
/// day with the arrows, pick with a click, Enter or Space. The DatePicker's popup draws the same month grid.
/// </summary>
public class ImpellerCalendarView : ImpellerView
{
	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	readonly ImpellerMonthGrid _grid = new();

	public ImpellerCalendarView()
	{
		IsFocusable = true;
		HandlesInput = true;
		Cursor = ImpellerCursor.Hand;
		// A grid of day cells (virtual parts) with the month as its name, as native calendars read.
		Semantics.Role = ImpellerSemanticRole.Grid;
	}

	protected internal override ImpellerSemanticCollection? SemanticCollection => _grid.Collection;

	protected internal override void AddVirtualSemantics(List<ImpellerVirtualSemantic> items)
		=> _grid.AddSemantics(items, Area, IsRightToLeft, ToRoot(Point.Zero));

	/// <summary>Raised when the user picks a day (not when <see cref="SelectedDate"/> is set in code).</summary>
	public event EventHandler<DateTime>? DateSelected;

	public DateTime SelectedDate
	{
		get => _grid.Selected;
		set
		{
			var date = value.Date;
			if (date == _grid.Selected)
				return;
			_grid.Selected = date;
			_grid.Focus = date;
			_grid.ShowMonth(date);
			Invalidate();
		}
	}

	public DateTime? MinimumDate
	{
		get => _grid.Minimum;
		set { _grid.Minimum = value?.Date; Invalidate(); }
	}

	public DateTime? MaximumDate
	{
		get => _grid.Maximum;
		set { _grid.Maximum = value?.Date; Invalidate(); }
	}

	/// <summary>The first day of the month on screen.</summary>
	public DateTime DisplayedMonth => _grid.Month;

	/// <summary>Shows the month that contains <paramref name="date"/>.</summary>
	public void ShowMonth(DateTime date)
	{
		_grid.ShowMonth(date);
		Invalidate();
	}

	public override Size Measure(double widthConstraint, double heightConstraint) => ImpellerMonthGrid.Size;

	Rect Area => new((Width - ImpellerMonthGrid.Size.Width) / 2, 0, ImpellerMonthGrid.Size.Width, ImpellerMonthGrid.Size.Height);

	protected internal override string? SemanticText => _grid.Month.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

	protected internal override string? SemanticValue => _grid.Selected.ToString("D", CultureInfo.CurrentCulture);

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		if (!IsEffectivelyEnabled)
			return;
		var picked = _grid.Tap(Area, e.Position, IsRightToLeft);
		Invalidate();
		if (picked is { } day)
			Pick(day);
	}

	protected override void OnKeyDown(ImpellerKeyEventArgs e)
	{
		if (!IsEffectivelyEnabled)
			return;
		var (handled, picked) = _grid.Key(e.Key, IsRightToLeft);
		if (!handled)
			return;
		e.Handled = true;
		Invalidate();
		if (picked is { } day)
			Pick(day);
	}

	void Pick(DateTime day)
	{
		_grid.Selected = day;
		_grid.Focus = day;
		Invalidate();
		DateSelected?.Invoke(this, day);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		if (IsEffectivelyEnabled)
		{
			_grid.Draw(canvas, Area, IsRightToLeft, IsFocused, CurrentTheme);
			return;
		}
		// Disabled: the whole calendar faded.
		var layer = new RenderPaint { Color = RenderColors.White.WithAlpha(110) };
		canvas.SaveLayer(layer);
		_grid.Draw(canvas, Area, IsRightToLeft, false, CurrentTheme);
		canvas.Restore();
	}
}

/// <summary>The month grid that <see cref="ImpellerCalendarView"/> and the DatePicker's popup draw: header, weekdays, 6 weeks.</summary>
internal sealed class ImpellerMonthGrid
{
	public const double Cell = 36;
	const double HeaderHeight = 44;
	const double WeekdayHeight = 24;

	/// <summary>The grid's size, padding included.</summary>
	public static Size Size => new(Cell * 7 + 24, HeaderHeight + WeekdayHeight + Cell * 6 + 16);

	public DateTime Selected { get; set; } = DateTime.Today;

	public DateTime Focus { get; set; } = DateTime.Today;

	public DateTime? Minimum { get; set; }

	public DateTime? Maximum { get; set; }

	public DateTime Month { get; private set; } = new(DateTime.Today.Year, DateTime.Today.Month, 1);

	static DayOfWeek FirstDay => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

	public bool InRange(DateTime day) => (Minimum is null || day >= Minimum) && (Maximum is null || day <= Maximum);

	public void ShowMonth(DateTime month) => Month = new DateTime(month.Year, month.Month, 1);

	DateTime GridStart
	{
		get
		{
			var offset = ((int)Month.DayOfWeek - (int)FirstDay + 7) % 7;
			return Month.AddDays(-offset);
		}
	}

	static Rect DayRect(Rect area, int index, bool rtl)
	{
		var column = rtl ? 6 - index % 7 : index % 7;
		var row = index / 7;
		return new Rect(area.X + 12 + column * Cell, area.Y + HeaderHeight + WeekdayHeight + row * Cell, Cell, Cell);
	}

	/// <summary>Six weeks of seven days (the grid's rows and columns); the items are the month's days.</summary>
	public ImpellerSemanticCollection Collection => new(DateTime.DaysInMonth(Month.Year, Month.Month), 6, 7, ImpellerSemanticSelectionMode.Single);

	/// <summary>
	/// The chevrons as buttons and the month's days as grid cells (full date as the name, selected, disabled outside the
	/// range, row and column), in window coordinates. Activating a part taps it.
	/// </summary>
	public void AddSemantics(List<ImpellerVirtualSemantic> items, Rect area, bool rtl, Point origin)
	{
		Rect ToWindow(Rect r) => new(r.X + origin.X, r.Y + origin.Y, r.Width, r.Height);
		var culture = CultureInfo.CurrentCulture;
		items.Add(new ImpellerVirtualSemantic(ImpellerSemanticRole.Button, "Previous month", ToWindow(rtl ? EndChevron(area) : StartChevron(area)), null));
		items.Add(new ImpellerVirtualSemantic(ImpellerSemanticRole.Button, "Next month", ToWindow(rtl ? StartChevron(area) : EndChevron(area)), null));
		var start = GridStart;
		var days = DateTime.DaysInMonth(Month.Year, Month.Month);
		items.AddRange(Enumerable.Range(0, 42)
			.Select(i => (Index: i, Day: start.AddDays(i)))
			.Where(x => x.Day.Month == Month.Month)
			.Select(x => new ImpellerVirtualSemantic(ImpellerSemanticRole.Cell, x.Day.ToString("D", culture), ToWindow(DayRect(area, x.Index, rtl)), x.Day == Selected)
			{
				Enabled = InRange(x.Day),
				CollectionItem = new ImpellerSemanticCollectionItem(x.Day.Day - 1, days, x.Index / 7, x.Index % 7),
				Hint = x.Day == DateTime.Today ? "Today" : null,
			}));
	}

	static Rect StartChevron(Rect area) => new(area.X + 8, area.Y + 6, 32, 32);

	static Rect EndChevron(Rect area) => new(area.Right - 40, area.Y + 6, 32, 32);

	/// <summary>A click in <paramref name="area"/>: pages months on the chevrons; returns the day it picks, if any.</summary>
	public DateTime? Tap(Rect area, Point position, bool rtl)
	{
		if (StartChevron(area).Contains(position))
		{
			ShowMonth(Month.AddMonths(rtl ? 1 : -1));
			return null;
		}
		if (EndChevron(area).Contains(position))
		{
			ShowMonth(Month.AddMonths(rtl ? -1 : 1));
			return null;
		}
		var start = GridStart;
		var index = Enumerable.Range(0, 42).FirstOrDefault(i => DayRect(area, i, rtl).Contains(position), -1);
		if (index < 0)
			return null;
		var day = start.AddDays(index);
		return InRange(day) ? day : null;
	}

	/// <summary>A key: arrows move the focused day, PageUp/PageDown the month, Enter/Space pick the focused day.</summary>
	public (bool Handled, DateTime? Picked) Key(string key, bool rtl)
	{
		if (key is "Enter" or " ")
			return (true, InRange(Focus) ? Focus : null);
		var next = key switch
		{
			"ArrowLeft" => Focus.AddDays(rtl ? 1 : -1),
			"ArrowRight" => Focus.AddDays(rtl ? -1 : 1),
			"ArrowUp" => Focus.AddDays(-7),
			"ArrowDown" => Focus.AddDays(7),
			"PageUp" => Focus.AddMonths(-1),
			"PageDown" => Focus.AddMonths(1),
			_ => Focus,
		};
		if (next == Focus)
			return (false, null);
		Focus = next;
		if (Focus.Month != Month.Month || Focus.Year != Month.Year)
			ShowMonth(Focus);
		return (true, null);
	}

	public void Draw(ImpellerCanvas canvas, Rect area, bool rtl, bool showFocus, ImpellerTheme? theme = null)
	{
		theme ??= ImpellerTheme.Current;
		var culture = CultureInfo.CurrentCulture;
		var title = new TextLayout(Month.ToString("MMMM yyyy", culture), new TextStyle { FontSize = 15, FontWeight = 600, Color = theme.OnSurface }, new TextLayoutOptions());
		title.Draw(canvas, (float)(area.X + (area.Width - title.Size.Width) / 2), (float)(area.Y + (HeaderHeight - title.Size.Height) / 2), (float)title.Size.Width);

		var paint = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Stroke, StrokeWidth = 1.8f, StrokeCap = RenderStrokeCap.Round, Color = theme.OnSurface };
		// The left chevron always points left and the right one right; in a right-to-left layout the left one goes forward.
		DrawChevron(canvas, StartChevron(area), -1, paint);
		DrawChevron(canvas, EndChevron(area), 1, paint);

		var weekdayStyle = new TextStyle { FontSize = 11, FontWeight = 600, Color = theme.OnSurfaceMuted };
		for (var i = 0; i < 7; i++)
		{
			var name = culture.DateTimeFormat.GetShortestDayName((DayOfWeek)(((int)FirstDay + i) % 7));
			var layout = new TextLayout(name, weekdayStyle, new TextLayoutOptions());
			var rect = DayRect(area, i, rtl);
			layout.Draw(canvas, (float)(rect.X + (Cell - layout.Size.Width) / 2), (float)(area.Y + HeaderHeight + (WeekdayHeight - layout.Size.Height) / 2), (float)layout.Size.Width);
		}

		var start = GridStart;
		paint.Style = RenderPaintStyle.Fill;
		for (var i = 0; i < 42; i++)
		{
			var day = start.AddDays(i);
			var rect = DayRect(area, i, rtl);
			var inMonth = day.Month == Month.Month;
			var enabled = InRange(day);
			var selected = day == Selected;
			var circle = new RenderPoint((float)(rect.X + Cell / 2), (float)(rect.Y + Cell / 2));
			if (selected)
			{
				paint.Color = theme.Primary;
				canvas.DrawCircle(circle, 16, paint);
			}
			else if (showFocus && day == Focus)
			{
				paint.Color = theme.PrimaryContainer;
				canvas.DrawCircle(circle, 16, paint);
			}
			if (day == DateTime.Today && !selected)
			{
				var ring = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Stroke, StrokeWidth = 1, Color = theme.Primary };
				canvas.DrawCircle(circle, 15.5f, ring);
			}
			var color = selected ? theme.OnPrimary : !enabled ? theme.OnSurfaceMuted.WithOpacity(0.4) : inMonth ? theme.OnSurface : theme.OnSurfaceMuted;
			var text = new TextLayout(day.Day.ToString(culture), new TextStyle { FontSize = 13, Color = color, FontWeight = selected ? 600 : 400 }, new TextLayoutOptions());
			text.Draw(canvas, (float)(circle.X - text.Size.Width / 2), (float)(circle.Y - text.Size.Height / 2), (float)text.Size.Width);
		}
	}

	static void DrawChevron(ImpellerCanvas canvas, Rect rect, int direction, RenderPaint paint)
	{
		var c = new RenderPoint((float)(rect.X + rect.Width / 2), (float)(rect.Y + rect.Height / 2));
		var path = new RenderPath();
		path.MoveTo(c.X - 3 * direction, c.Y - 6);
		path.LineTo(c.X + 3 * direction, c.Y);
		path.LineTo(c.X - 3 * direction, c.Y + 6);
		canvas.DrawPath(path, paint);
	}
}
