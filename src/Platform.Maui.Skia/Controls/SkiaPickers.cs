using System.Globalization;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Controls;

/// <summary>
/// The closed state of a picker (Picker, DatePicker, TimePicker): a field showing the value (or a placeholder) and a
/// chevron. Clicking it, Enter, Space or Alt+↓ asks the handler to open the popup.
/// </summary>
public class SkiaPickerFieldView : SkiaView
{
	string _text = "";
	string _placeholder = "";
	Color? _textColor;
	Color? _placeholderColor;
	Font _font = Font.Default;
	double _characterSpacing;
	TextAlignment _alignment = TextAlignment.Start;
	TextLayout? _layout;

	public SkiaPickerFieldView()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = SkiaCursor.Hand;
		Semantics.Role = SkiaSemanticRole.Button;
	}

	public event EventHandler? OpenRequested;

	/// <summary>A popup belonging to this field is open (draws the field as focused).</summary>
	public bool IsOpen { get; set; }

	public string Text { get => _text; set { _text = value ?? ""; Changed(); } }
	public string Placeholder { get => _placeholder; set { _placeholder = value ?? ""; Changed(); } }

	// "Plan: Pro", or the title alone before anything is picked.
	protected internal override string? SemanticText
		=> _text.Length == 0 ? _placeholder : _placeholder.Length == 0 ? _text : $"{_placeholder}: {_text}";
	public Color? TextColor { get => _textColor; set { _textColor = value; Changed(); } }
	public Color? PlaceholderColor { get => _placeholderColor; set { _placeholderColor = value; Changed(); } }
	public Font Font { get => _font; set { _font = value; Changed(); InvalidateLayout(); } }
	public double CharacterSpacing { get => _characterSpacing; set { _characterSpacing = value; Changed(); } }
	public TextAlignment HorizontalTextAlignment { get => _alignment; set { _alignment = value; Changed(); } }

	void Changed()
	{
		_layout = null;
		Invalidate();
	}

	protected override void OnThemeChanged()
	{
		_layout = null;
		base.OnThemeChanged();
	}

	TextLayout Layout
	{
		get
		{
			if (_layout is not null)
				return _layout;
			var showPlaceholder = _text.Length == 0;
			var color = showPlaceholder ? _placeholderColor?.ToSK() ?? SkiaTheme.Current.OnSurfaceMuted : _textColor?.ToSK() ?? SkiaTheme.Current.OnSurface;
			return _layout = new TextLayout(showPlaceholder ? _placeholder : _text, TextStyle.From(_font, color, _characterSpacing),
				new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation, Alignment = _alignment });
		}
	}

	const double Padding = 12;
	const double Chevron = 24;

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var text = Layout.Size;
		return new Size(Math.Max(text.Width, 80) + Padding * 2 + Chevron, Math.Max(text.Height + 16, SkiaTheme.Current.ControlHeight));
	}

	protected override void DrawBackground(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		using var shape = SkiaPaints.RoundRect(Bounds.Inflate(-0.5, -0.5), theme.CornerRadius);
		using var fill = new SKPaint { IsAntialias = true, Color = theme.Surface };
		if (Background is not null && !Background.IsNullOrEmpty())
			SkiaPaints.Apply(fill, Background, Bounds);
		canvas.DrawRoundRect(shape, fill);
		var active = IsOpen || IsFocused;
		using var outline = new SKPaint
		{
			IsAntialias = true,
			Style = SKPaintStyle.Stroke,
			StrokeWidth = active ? 2 : 1,
			Color = active ? theme.Primary : IsPointerOver ? theme.OnSurfaceMuted : theme.Outline,
		};
		using var ring = SkiaPaints.RoundRect(Bounds.Inflate(active ? -1 : -0.5, active ? -1 : -0.5), theme.CornerRadius);
		canvas.DrawRoundRect(ring, outline);
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var opacity = IsEffectivelyEnabled ? 1 : theme.DisabledOpacity;
		var rtl = IsRightToLeft;
		var textWidth = Math.Max(0, Width - Padding * 2 - Chevron);
		var layout = Layout;
		var save = canvas.Save();
		canvas.ClipRect(new SKRect((float)Padding, 0, (float)(Width - Padding), (float)Height));
		layout.Draw(canvas, (float)(rtl ? Padding + Chevron : Padding), (float)(Height - layout.Size.Height) / 2, (float)textWidth, opacity);
		canvas.RestoreToCount(save);

		using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = theme.OnSurfaceMuted.WithOpacity(opacity) };
		var cx = (float)(rtl ? Padding + 8 : Width - Padding - 8);
		var cy = (float)Height / 2;
		using var chevron = new SKPath();
		var flip = IsOpen ? -1 : 1;
		chevron.MoveTo(cx - 5, cy - 2.5f * flip);
		chevron.LineTo(cx, cy + 2.5f * flip);
		chevron.LineTo(cx + 5, cy - 2.5f * flip);
		canvas.DrawPath(chevron, paint);
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		if (e.Buttons != SkiaPointerButtons.Secondary)
			e.Handled = true;
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		if (e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height && IsEffectivelyEnabled)
			OpenRequested?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		if (e.Key is "Enter" or " " || (e.Key == "ArrowDown" && e.Modifiers.HasFlag(SkiaKeyModifiers.Alt)))
		{
			e.Handled = true;
			OpenRequested?.Invoke(this, EventArgs.Empty);
		}
	}
}

/// <summary>A popup card anchored to a field (below it, or above when there's no room), dismissed by a click outside or Escape.</summary>
public abstract class SkiaAnchoredPopup : SkiaOverlay
{
	readonly Rect _anchor;
	Rect _card;

	protected SkiaAnchoredPopup(Rect anchor)
	{
		_anchor = anchor;
		IsFocusable = true;
		HandlesInput = true;
	}

	public event EventHandler? Closed;

	public override bool IsModal => false;

	protected Rect Card => _card;

	/// <summary>Stretch to the field's width (a list); a calendar or clock keeps its own width.</summary>
	protected virtual bool MatchAnchorWidth => true;

	/// <summary>The popup's content size for a window this big.</summary>
	protected abstract Size ContentSize(Size windowSize);

	/// <summary>Places the popup's children inside the card.</summary>
	protected virtual void LayoutContent(Rect card)
	{
	}

	public override void Layout(Size windowSize)
	{
		Frame = new Rect(0, 0, windowSize.Width, windowSize.Height);
		var size = ContentSize(windowSize);
		var width = Math.Min(MatchAnchorWidth ? Math.Max(size.Width, _anchor.Width) : size.Width, windowSize.Width - 16);
		var height = Math.Min(size.Height, windowSize.Height - 16);
		var below = _anchor.Bottom + 4;
		var top = below + height <= windowSize.Height - 8 ? below : Math.Max(8, _anchor.Top - 4 - height);
		var left = Math.Clamp(_anchor.Left, 8, Math.Max(8, windowSize.Width - width - 8));
		_card = new Rect(left, top, width, height);
		LayoutContent(_card);
	}

	public void Close()
	{
		Root?.HideOverlay(this);
		Closed?.Invoke(this, EventArgs.Empty);
	}

	public override bool DismissOnEscape()
	{
		Close();
		return true;
	}

	protected override bool HitTestSelf(Point point) => true;

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		e.Handled = true;
		if (!_card.Contains(e.Position))
			Close();
	}

	protected override void DrawBackground(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		using var shadow = new SKPaint { IsAntialias = true, ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 4, 10, 10, new SKColor(0, 0, 0, 0x40)) };
		using var card = SkiaPaints.RoundRect(_card, 10);
		canvas.DrawRoundRect(card, shadow);
		using var fill = new SKPaint { IsAntialias = true, Color = theme.Surface };
		canvas.DrawRoundRect(card, fill);
		using var outline = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = theme.Outline.WithOpacity(0.7) };
		canvas.DrawRoundRect(card, outline);
	}
}

/// <summary>A scrollable list of choices (Picker), with the selected one marked; arrows, Home/End, Enter and type-ahead.</summary>
public sealed class SkiaListPopup : SkiaAnchoredPopup
{
	const double RowHeight = 34;
	readonly IReadOnlyList<string> _items;
	readonly Action<int> _picked;
	readonly SkiaListPopupRows _rows;
	string _typed = "";
	DateTime _typedAt;

	public SkiaListPopup(Rect anchor, IReadOnlyList<string> items, int selected, Action<int> picked) : base(anchor)
	{
		_items = items;
		_picked = picked;
		_rows = new SkiaListPopupRows(items, selected, RowHeight);
		_rows.Picked += (_, index) => Pick(index);
		Add(_rows);
	}

	void Pick(int index)
	{
		Close();
		_picked(index);
	}

	protected override Size ContentSize(Size windowSize)
	{
		var style = new TextStyle { FontSize = 14 };
		var widest = _items.Count == 0 ? 0 : _items.Max(i => new TextLayout(i, style, new TextLayoutOptions { LineBreakMode = LineBreakMode.NoWrap }).Size.Width);
		return new Size(widest + 56, Math.Min(_items.Count * RowHeight + 8, Math.Min(360, windowSize.Height * 0.6)));
	}

	protected override void LayoutContent(Rect card)
	{
		_rows.Frame = card.Inflate(0, -4);
		_rows.ScrollSelectedIntoView();
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		switch (e.Key)
		{
			case "ArrowDown":
				_rows.Highlight = Math.Min(_items.Count - 1, _rows.Highlight + 1);
				break;
			case "ArrowUp":
				_rows.Highlight = Math.Max(0, _rows.Highlight - 1);
				break;
			case "Home":
				_rows.Highlight = 0;
				break;
			case "End":
				_rows.Highlight = _items.Count - 1;
				break;
			case "PageDown":
				_rows.Highlight = Math.Min(_items.Count - 1, _rows.Highlight + 8);
				break;
			case "PageUp":
				_rows.Highlight = Math.Max(0, _rows.Highlight - 8);
				break;
			case "Enter" or " ":
				if (_rows.Highlight >= 0)
					Pick(_rows.Highlight);
				break;
			default:
				if (e.Key.Length == 1 && !e.Command)
				{
					// Type-ahead: jump to the first item starting with what was typed recently.
					_typed = (DateTime.UtcNow - _typedAt).TotalMilliseconds < 800 ? _typed + e.Key : e.Key;
					_typedAt = DateTime.UtcNow;
					var match = Enumerable.Range(0, _items.Count).FirstOrDefault(i => _items[i].StartsWith(_typed, StringComparison.CurrentCultureIgnoreCase), -1);
					if (match >= 0)
						_rows.Highlight = match;
					break;
				}
				return;
		}
		e.Handled = true;
		_rows.ScrollHighlightIntoView();
	}
}

/// <summary>The scrolling rows of a <see cref="SkiaListPopup"/>.</summary>
public sealed class SkiaListPopupRows : SkiaScrollView
{
	readonly IReadOnlyList<string> _items;
	int _selected;
	readonly double _rowHeight;
	readonly List<TextLayout> _layouts;
	int _highlight;

	public SkiaListPopupRows(IReadOnlyList<string> items, int selected, double rowHeight)
	{
		_items = items;
		_selected = selected;
		_rowHeight = rowHeight;
		_highlight = selected;
		var style = new TextStyle { FontSize = 14, Color = SkiaTheme.Current.OnSurface };
		_layouts = items.Select(i => new TextLayout(i, style, new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation })).ToList();
		HandlesInput = true;
	}

	public event EventHandler<int>? Picked;

	/// <summary>The row with the check mark.</summary>
	public int Selected
	{
		get => _selected;
		set
		{
			_selected = value;
			Invalidate();
		}
	}

	public int Highlight
	{
		get => _highlight;
		set
		{
			_highlight = value;
			Invalidate();
		}
	}

	public override Size ContentSize => new(Width, _items.Count * _rowHeight);

	public void ScrollSelectedIntoView()
	{
		if (_selected >= 0)
			ScrollTo(0, Math.Max(0, _selected * _rowHeight - (Height - _rowHeight) / 2), false);
	}

	public void ScrollHighlightIntoView()
	{
		var top = _highlight * _rowHeight;
		if (top < ScrollOffset.Y)
			ScrollTo(0, top, false);
		else if (top + _rowHeight > ScrollOffset.Y + Height)
			ScrollTo(0, top + _rowHeight - Height, false);
	}

	int RowAt(Point p) => (int)Math.Floor((p.Y + ScrollOffset.Y) / _rowHeight);

	protected override void OnPointerMoved(SkiaPointerEventArgs e)
	{
		base.OnPointerMoved(e);
		var row = RowAt(e.Position);
		if (row >= 0 && row < _items.Count && row != _highlight && e.Buttons == SkiaPointerButtons.None)
			Highlight = row;
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		base.OnPointerPressed(e);
		e.Handled = true;
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		base.OnPointerReleased(e);
		var row = RowAt(e.Position);
		if (row >= 0 && row < _items.Count && e.Position.X >= 0 && e.Position.X <= Width)
			Picked?.Invoke(this, row);
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var first = Math.Max(0, (int)(ScrollOffset.Y / _rowHeight));
		var last = Math.Min(_items.Count - 1, (int)((ScrollOffset.Y + Height) / _rowHeight));
		using var paint = new SKPaint { IsAntialias = true };
		var save = canvas.Save();
		canvas.ClipRect(Bounds.ToSKRect());
		canvas.Translate(0, (float)-ScrollOffset.Y);
		for (var i = first; i <= last; i++)
		{
			var y = i * _rowHeight;
			if (i == _highlight)
			{
				paint.Color = theme.PrimaryContainer.WithOpacity(i == _selected ? 1 : 0.6);
				using var highlight = SkiaPaints.RoundRect(new Rect(4, y + 1, Width - 8, _rowHeight - 2), 6);
				canvas.DrawRoundRect(highlight, paint);
			}
			if (i == _selected)
			{
				paint.Color = theme.Primary;
				paint.Style = SKPaintStyle.Stroke;
				paint.StrokeWidth = 1.8f;
				using var check = new SKPath();
				var cy = (float)(y + _rowHeight / 2);
				check.MoveTo(14, cy);
				check.LineTo(18, cy + 4);
				check.LineTo(25, cy - 4);
				canvas.DrawPath(check, paint);
				paint.Style = SKPaintStyle.Fill;
			}
			var layout = _layouts[i];
			layout.Draw(canvas, 36, (float)(y + (_rowHeight - layout.Size.Height) / 2), (float)(Width - 44));
		}
		canvas.RestoreToCount(save);
	}
}

/// <summary>A month calendar (DatePicker): navigate months, pick a day; arrows move by day/week, PageUp/Down by month.</summary>
public sealed class SkiaCalendarPopup : SkiaAnchoredPopup
{
	const double Cell = 36;
	const double HeaderHeight = 44;
	const double WeekdayHeight = 24;
	readonly DateTime? _minimum;
	readonly DateTime? _maximum;
	readonly Action<DateTime> _picked;
	readonly DateTime _selected;
	DateTime _month;
	DateTime _focus;

	public SkiaCalendarPopup(Rect anchor, DateTime? selected, DateTime? minimum, DateTime? maximum, Action<DateTime> picked) : base(anchor)
	{
		_selected = (selected ?? DateTime.Today).Date;
		_minimum = minimum?.Date;
		_maximum = maximum?.Date;
		_picked = picked;
		_focus = _selected;
		_month = new DateTime(_selected.Year, _selected.Month, 1);
	}

	protected override bool MatchAnchorWidth => false;

	static DayOfWeek FirstDay => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

	protected override Size ContentSize(Size windowSize) => new(Cell * 7 + 24, HeaderHeight + WeekdayHeight + Cell * 6 + 16);

	bool InRange(DateTime day) => (_minimum is null || day >= _minimum) && (_maximum is null || day <= _maximum);

	DateTime GridStart
	{
		get
		{
			var offset = ((int)_month.DayOfWeek - (int)FirstDay + 7) % 7;
			return _month.AddDays(-offset);
		}
	}

	Rect DayRect(int index)
	{
		var card = Card;
		var column = index % 7;
		var row = index / 7;
		return new Rect(card.X + 12 + column * Cell, card.Y + HeaderHeight + WeekdayHeight + row * Cell, Cell, Cell);
	}

	Rect PreviousRect => new(Card.X + 8, Card.Y + 6, 32, 32);
	Rect NextRect => new(Card.Right - 40, Card.Y + 6, 32, 32);

	void ShowMonth(DateTime month)
	{
		_month = new DateTime(month.Year, month.Month, 1);
		Invalidate();
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		if (PreviousRect.Contains(e.Position))
		{
			ShowMonth(_month.AddMonths(-1));
			return;
		}
		if (NextRect.Contains(e.Position))
		{
			ShowMonth(_month.AddMonths(1));
			return;
		}
		var start = GridStart;
		var index = Enumerable.Range(0, 42).FirstOrDefault(i => DayRect(i).Contains(e.Position), -1);
		if (index >= 0)
			Pick(start.AddDays(index));
	}

	void Pick(DateTime day)
	{
		if (!InRange(day))
			return;
		Close();
		_picked(day);
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		var next = e.Key switch
		{
			"ArrowLeft" => _focus.AddDays(IsRightToLeft ? 1 : -1),
			"ArrowRight" => _focus.AddDays(IsRightToLeft ? -1 : 1),
			"ArrowUp" => _focus.AddDays(-7),
			"ArrowDown" => _focus.AddDays(7),
			"PageUp" => _focus.AddMonths(-1),
			"PageDown" => _focus.AddMonths(1),
			_ => _focus,
		};
		if (e.Key is "Enter" or " ")
		{
			e.Handled = true;
			Pick(_focus);
			return;
		}
		if (next == _focus)
			return;
		e.Handled = true;
		_focus = next;
		if (_focus.Month != _month.Month || _focus.Year != _month.Year)
			ShowMonth(_focus);
		Invalidate();
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var card = Card;
		var culture = CultureInfo.CurrentCulture;
		var title = new TextLayout(_month.ToString("MMMM yyyy", culture), new TextStyle { FontSize = 15, FontWeight = 600, Color = theme.OnSurface }, new TextLayoutOptions());
		title.Draw(canvas, (float)(card.X + (card.Width - title.Size.Width) / 2), (float)(card.Y + (HeaderHeight - title.Size.Height) / 2), (float)title.Size.Width);

		using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.8f, StrokeCap = SKStrokeCap.Round, Color = theme.OnSurface };
		DrawChevron(canvas, PreviousRect, -1, paint);
		DrawChevron(canvas, NextRect, 1, paint);

		var weekdayStyle = new TextStyle { FontSize = 11, FontWeight = 600, Color = theme.OnSurfaceMuted };
		for (var i = 0; i < 7; i++)
		{
			var name = culture.DateTimeFormat.GetShortestDayName((DayOfWeek)(((int)FirstDay + i) % 7));
			var layout = new TextLayout(name, weekdayStyle, new TextLayoutOptions());
			var rect = DayRect(i);
			layout.Draw(canvas, (float)(rect.X + (Cell - layout.Size.Width) / 2), (float)(card.Y + HeaderHeight + (WeekdayHeight - layout.Size.Height) / 2), (float)layout.Size.Width);
		}

		var start = GridStart;
		paint.Style = SKPaintStyle.Fill;
		for (var i = 0; i < 42; i++)
		{
			var day = start.AddDays(i);
			var rect = DayRect(i);
			var inMonth = day.Month == _month.Month;
			var enabled = InRange(day);
			var selected = day == _selected;
			var circle = new SKPoint((float)(rect.X + Cell / 2), (float)(rect.Y + Cell / 2));
			if (selected)
			{
				paint.Color = theme.Primary;
				canvas.DrawCircle(circle, 16, paint);
			}
			else if (day == _focus)
			{
				paint.Color = theme.PrimaryContainer;
				canvas.DrawCircle(circle, 16, paint);
			}
			if (day == DateTime.Today && !selected)
			{
				using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = theme.Primary };
				canvas.DrawCircle(circle, 15.5f, ring);
			}
			var color = selected ? theme.OnPrimary : !enabled ? theme.OnSurfaceMuted.WithOpacity(0.4) : inMonth ? theme.OnSurface : theme.OnSurfaceMuted;
			var text = new TextLayout(day.Day.ToString(culture), new TextStyle { FontSize = 13, Color = color, FontWeight = selected ? 600 : 400 }, new TextLayoutOptions());
			text.Draw(canvas, (float)(circle.X - text.Size.Width / 2), (float)(circle.Y - text.Size.Height / 2), (float)text.Size.Width);
		}
	}

	void DrawChevron(SKCanvas canvas, Rect rect, int direction, SKPaint paint)
	{
		var flip = direction * (IsRightToLeft ? -1 : 1);
		var c = new SKPoint((float)(rect.X + rect.Width / 2), (float)(rect.Y + rect.Height / 2));
		using var path = new SKPath();
		path.MoveTo(c.X - 3 * flip, c.Y - 6);
		path.LineTo(c.X + 3 * flip, c.Y);
		path.LineTo(c.X - 3 * flip, c.Y + 6);
		canvas.DrawPath(path, paint);
	}
}

/// <summary>Hour and minute columns (TimePicker), with AM/PM when the format uses a 12-hour clock.</summary>
public sealed class SkiaTimePopup : SkiaAnchoredPopup
{
	const double RowHeight = 32;
	readonly bool _twelveHour;
	readonly Action<TimeSpan> _picked;
	readonly SkiaListPopupRows _hours;
	readonly SkiaListPopupRows _minutes;
	readonly SkiaListPopupRows? _period;
	readonly SkiaButtonView _done;
	int _hour;
	int _minute;
	bool _pm;

	public SkiaTimePopup(Rect anchor, TimeSpan? time, bool twelveHour, Action<TimeSpan> picked) : base(anchor)
	{
		_twelveHour = twelveHour;
		_picked = picked;
		var value = time ?? DateTime.Now.TimeOfDay;
		_hour = value.Hours;
		_minute = value.Minutes;
		_pm = _hour >= 12;

		var hours = twelveHour ? Enumerable.Range(1, 12).Select(h => h.ToString(CultureInfo.CurrentCulture)).ToList() : Enumerable.Range(0, 24).Select(h => h.ToString("00", CultureInfo.CurrentCulture)).ToList();
		var hourIndex = twelveHour ? (_hour % 12 == 0 ? 11 : _hour % 12 - 1) : _hour;
		_hours = new SkiaListPopupRows(hours, hourIndex, RowHeight);
		_minutes = new SkiaListPopupRows(Enumerable.Range(0, 60).Select(m => m.ToString("00", CultureInfo.CurrentCulture)).ToList(), _minute, RowHeight);
		_hours.Picked += (_, i) => { _hour = twelveHour ? (i + 1) % 12 + (_pm ? 12 : 0) : i; _hours.Selected = i; };
		_minutes.Picked += (_, i) => { _minute = i; _minutes.Selected = i; };
		Add(_hours);
		Add(_minutes);
		if (twelveHour)
		{
			var culture = CultureInfo.CurrentCulture.DateTimeFormat;
			_period = new SkiaListPopupRows([culture.AMDesignator.Length > 0 ? culture.AMDesignator : "AM", culture.PMDesignator.Length > 0 ? culture.PMDesignator : "PM"], _pm ? 1 : 0, RowHeight);
			_period.Picked += (_, i) => { _pm = i == 1; _hour = _hour % 12 + (_pm ? 12 : 0); _period.Selected = i; };
			Add(_period);
		}
		_done = new SkiaButtonView { Text = "Done" };
		_done.Clicked += (_, _) => Commit();
		Add(_done);
	}

	void Commit()
	{
		Close();
		_picked(new TimeSpan(_hour, _minute, 0));
	}

	protected override bool MatchAnchorWidth => false;

	protected override Size ContentSize(Size windowSize) => new(_twelveHour ? 220 : 160, RowHeight * 6 + 64);

	protected override void LayoutContent(Rect card)
	{
		var columns = _period is null ? 2 : 3;
		var width = (card.Width - 16) / columns;
		var listHeight = RowHeight * 6;
		_hours.Frame = new Rect(card.X + 8, card.Y + 8, width, listHeight);
		_minutes.Frame = new Rect(card.X + 8 + width, card.Y + 8, width, listHeight);
		if (_period is not null)
			_period.Frame = new Rect(card.X + 8 + width * 2, card.Y + 8, width, RowHeight * 2);
		_hours.ScrollSelectedIntoView();
		_minutes.ScrollSelectedIntoView();
		_done.Frame = new Rect(card.Right - 88, card.Bottom - 48, 80, 36);
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		if (e.Key == "Enter")
		{
			e.Handled = true;
			Commit();
		}
	}
}
