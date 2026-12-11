using System.Globalization;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>
/// The closed state of a picker (Picker, DatePicker, TimePicker): a field showing the value (or a placeholder) and a
/// chevron. Clicking it, Enter, Space or Alt+↓ asks the handler to open the popup.
/// </summary>
public class ImpellerPickerFieldView : ImpellerView
{
	// Its look follows the pointer (a hover state layer, a darker outline) and the press.
	protected internal override bool DrawsPointerState => true;

	string _text = "";
	string _placeholder = "";
	Color? _textColor;
	Color? _placeholderColor;
	Font _font = Font.Default;
	double _characterSpacing;
	TextAlignment _alignment = TextAlignment.Start;
	TextLayout? _layout;

	public ImpellerPickerFieldView()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = ImpellerCursor.Hand;
		Semantics.Role = ImpellerSemanticRole.ComboBox;
	}

	public event EventHandler? OpenRequested;

	/// <summary>A popup belonging to this field is open (draws the field as focused).</summary>
	public bool IsOpen { get; set; }

	protected internal override bool? SemanticExpanded => IsOpen;

	protected internal override string? SemanticValue => _text.Length == 0 ? null : _text;

	protected internal override string? SemanticPlaceholder => Title.Length == 0 ? null : Title;

	protected internal override bool DrawsDefaultFocusRing => false;

	public string Text { get => _text; set { _text = value ?? ""; Changed(); } }
	public string Placeholder { get => _placeholder; set { _placeholder = value ?? ""; Changed(); } }

	/// <summary>The placeholder is the field's title (Picker.Title), not just a sample value (a date picker's today).</summary>
	public bool PlaceholderIsTitle { get; set; } = true;

	string Title => PlaceholderIsTitle ? _placeholder : "";

	// The title names the combo box ("Plan"), the choice is its value ("Pro"); without a title the choice names it.
	protected internal override string? SemanticText => Title.Length == 0 ? _text : Title;
	public Color? TextColor { get => _textColor; set { _textColor = value; Changed(); } }
	public Color? PlaceholderColor { get => _placeholderColor; set { _placeholderColor = value; Changed(); } }
	public Font Font { get => _font; set { _font = value; Changed(); InvalidateLayout(); } }
	public double CharacterSpacing { get => _characterSpacing; set { _characterSpacing = value; Changed(); } }
	public TextAlignment HorizontalTextAlignment { get => _alignment; set { _alignment = value; Changed(); } }

	bool _showFrame = true;

	/// <summary>
	/// Draws the field's own background and outline (and its focus ring). Off for a field inside a control that draws
	/// its own frame (an outlined input layout); apps set it with <see cref="ImpellerViewProperties.ShowFrameProperty"/>.
	/// </summary>
	public bool ShowFrame { get => _showFrame; set => Set(ref _showFrame, value); }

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
			var color = showPlaceholder ? _placeholderColor?.ToRender() ?? ImpellerTheme.Current.OnSurfaceMuted : _textColor?.ToRender() ?? ImpellerTheme.Current.OnSurface;
			return _layout = new TextLayout(showPlaceholder ? _placeholder : _text, TextStyle.From(_font, color, _characterSpacing),
				new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation, Alignment = _alignment });
		}
	}

	const double Padding = 12;
	const double Chevron = 24;

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var text = Layout.Size;
		return new Size(Math.Max(text.Width, 80) + Padding * 2 + Chevron, Math.Max(text.Height + 16, ImpellerTheme.Current.ControlHeight));
	}

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		if (!_showFrame)
		{
			base.DrawBackground(canvas);
			return;
		}

		var theme = ImpellerTheme.Current;
		var style = theme.Controls;
		switch (style.PickerFrame)
		{
			case ImpellerPickerFrame.Underline:
				DrawUnderline(canvas, theme, style);
				break;
			case ImpellerPickerFrame.RoundedRect:
				DrawBox(canvas, theme, style, active: false);
				break;
			default:
				DrawBox(canvas, theme, style, active: IsOpen || IsFocused);
				break;
		}
	}

	// A filled, outlined box; an active one (Outline only) gets a 2 wide primary outline.
	void DrawBox(ImpellerCanvas canvas, ImpellerTheme theme, ImpellerControlStyle style, bool active)
	{
		var radius = style.PickerCornerRadius ?? theme.CornerRadius;
		var width = active ? 2 : style.PickerFrameWidth;
		var shape = ImpellerPaints.RoundRect(Bounds.Inflate(-width / 2, -width / 2), radius);
		var fill = new RenderPaint { IsAntialias = true, Color = style.PickerFill ?? theme.Surface };
		if (Background is not null && !Background.IsNullOrEmpty())
			ImpellerPaints.Apply(fill, Background, Bounds);
		canvas.DrawRoundRect(shape, fill);
		var outline = new RenderPaint
		{
			IsAntialias = true,
			Style = RenderPaintStyle.Stroke,
			StrokeWidth = width,
			Color = active ? theme.Primary : IsPointerOver && style.PickerFrame == ImpellerPickerFrame.Outline ? theme.OnSurfaceMuted : style.PickerFrameColor ?? theme.Outline,
		};
		canvas.DrawRoundRect(shape, outline);
	}

	// The Material EditText underline: inset 4 from the sides, 8 above the bottom; the app's Background fills the view under it.
	void DrawUnderline(ImpellerCanvas canvas, ImpellerTheme theme, ImpellerControlStyle style)
	{
		base.DrawBackground(canvas);
		var active = IsOpen || IsFocused;
		var height = active ? 2 : style.PickerFrameWidth;
		var line = new RenderPaint { IsAntialias = true, Color = active ? theme.Primary : style.PickerFrameColor ?? theme.Outline };
		canvas.DrawRect(4, (float)Height - 8 - height, (float)Math.Max(0, Width - 8), height, line);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var opacity = IsEffectivelyEnabled ? 1 : theme.DisabledOpacity;
		var rtl = IsRightToLeft;
		var textWidth = Math.Max(0, Width - Padding * 2 - Chevron);
		var layout = Layout;
		var save = canvas.Save();
		canvas.ClipRect(new RenderRect((float)Padding, 0, (float)(Width - Padding), (float)Height));
		layout.Draw(canvas, (float)(rtl ? Padding + Chevron : Padding), (float)(Height - layout.Size.Height) / 2, (float)textWidth, opacity);
		canvas.RestoreToCount(save);

		var paint = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Stroke, StrokeWidth = 1.6f, StrokeCap = RenderStrokeCap.Round, StrokeJoin = RenderStrokeJoin.Round, Color = theme.OnSurfaceMuted.WithOpacity(opacity) };
		var cx = (float)(rtl ? Padding + 8 : Width - Padding - 8);
		var cy = (float)Height / 2;
		var chevron = new RenderPath();
		var flip = IsOpen ? -1 : 1;
		chevron.MoveTo(cx - 5, cy - 2.5f * flip);
		chevron.LineTo(cx, cy + 2.5f * flip);
		chevron.LineTo(cx + 5, cy - 2.5f * flip);
		canvas.DrawPath(chevron, paint);
	}

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		if (e.Buttons != ImpellerPointerButtons.Secondary)
			e.Handled = true;
	}

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		if (e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height && IsEffectivelyEnabled)
			OpenRequested?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnKeyDown(ImpellerKeyEventArgs e)
	{
		if (e.Key is "Enter" or " " || (e.Key == "ArrowDown" && e.Modifiers.HasFlag(ImpellerKeyModifiers.Alt)))
		{
			e.Handled = true;
			OpenRequested?.Invoke(this, EventArgs.Empty);
		}
	}
}

/// <summary>A popup card anchored to a field (below it, or above when there's no room), dismissed by a click outside or Escape.</summary>
public abstract class ImpellerAnchoredPopup : ImpellerOverlay
{
	readonly Rect _anchor;
	Rect _card;

	protected ImpellerAnchoredPopup(Rect anchor)
	{
		_anchor = anchor;
		IsFocusable = true;
		HandlesInput = true;
	}

	protected internal override bool DrawsDefaultFocusRing => false;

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
		// The card stays clear of the status bar, home indicator and side rails.
		var safe = SafeBounds(windowSize);
		var size = ContentSize(safe.Size);
		var width = Math.Min(MatchAnchorWidth ? Math.Max(size.Width, _anchor.Width) : size.Width, safe.Width - 16);
		var height = Math.Min(size.Height, safe.Height - 16);
		var below = _anchor.Bottom + 4;
		var top = below + height <= safe.Bottom - 8 ? below : Math.Max(safe.Top + 8, _anchor.Top - 4 - height);
		var left = Math.Clamp(_anchor.Left, safe.Left + 8, Math.Max(safe.Left + 8, safe.Right - width - 8));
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

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		e.Handled = true;
		if (!_card.Contains(e.Position))
			Close();
	}

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var shadow = new RenderPaint { IsAntialias = true, ImageFilter = RenderImageFilter.CreateDropShadowOnly(0, 4, 10, 10, new RenderColor(0, 0, 0, 0x40)) };
		var card = ImpellerPaints.RoundRect(_card, 10);
		canvas.DrawRoundRect(card, shadow);
		var fill = new RenderPaint { IsAntialias = true, Color = theme.Surface };
		canvas.DrawRoundRect(card, fill);
		var outline = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Stroke, StrokeWidth = 1, Color = theme.Outline.WithOpacity(0.7) };
		canvas.DrawRoundRect(card, outline);
	}
}

/// <summary>A scrollable list of choices (Picker), with the selected one marked; arrows, Home/End, Enter and type-ahead.</summary>
public sealed class ImpellerListPopup : ImpellerAnchoredPopup
{
	const double RowHeight = 34;
	readonly IReadOnlyList<string> _items;
	readonly Action<int> _picked;
	readonly ImpellerListPopupRows _rows;
	string _typed = "";
	DateTime _typedAt;

	public ImpellerListPopup(Rect anchor, IReadOnlyList<string> items, int selected, Action<int> picked) : base(anchor)
	{
		_items = items;
		_picked = picked;
		_rows = new ImpellerListPopupRows(items, selected, RowHeight);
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

	protected override void OnKeyDown(ImpellerKeyEventArgs e)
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

/// <summary>The scrolling rows of a <see cref="ImpellerListPopup"/>.</summary>
public sealed class ImpellerListPopupRows : ImpellerScrollView
{
	readonly IReadOnlyList<string> _items;
	int _selected;
	readonly double _rowHeight;
	readonly List<TextLayout> _layouts;
	int _highlight;

	public ImpellerListPopupRows(IReadOnlyList<string> items, int selected, double rowHeight)
	{
		_items = items;
		_selected = selected;
		_rowHeight = rowHeight;
		_highlight = selected;
		var style = new TextStyle { FontSize = 14, Color = ImpellerTheme.Current.OnSurface };
		_layouts = items.Select(i => new TextLayout(i, style, new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation })).ToList();
		HandlesInput = true;
		Semantics.Role = ImpellerSemanticRole.List;
	}

	protected internal override ImpellerSemanticCollection? SemanticCollection => new(_items.Count, _items.Count, 1, ImpellerSemanticSelectionMode.Single);

	/// <summary>The rows in view as list items (selected: the checked one); activating one taps it, which picks it.</summary>
	protected internal override void AddVirtualSemantics(List<ImpellerVirtualSemantic> items)
	{
		var viewport = BoundsInRoot();
		var origin = ToRoot(Point.Zero);
		var first = Math.Max(0, (int)(ScrollOffset.Y / _rowHeight));
		var last = Math.Min(_items.Count - 1, (int)((ScrollOffset.Y + Height) / _rowHeight));
		items.AddRange(Enumerable.Range(first, Math.Max(0, last - first + 1))
			.Select(i => (Index: i, Rect: new Rect(origin.X, origin.Y + i * _rowHeight - ScrollOffset.Y, Width, _rowHeight).Intersect(viewport)))
			.Where(x => x.Rect.Height > 1)
			.Select(x => new ImpellerVirtualSemantic(ImpellerSemanticRole.ListItem, _items[x.Index], x.Rect, x.Index == _selected)
			{
				CollectionItem = new ImpellerSemanticCollectionItem(x.Index, _items.Count),
			}));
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

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		base.OnPointerMoved(e);
		var row = RowAt(e.Position);
		if (row >= 0 && row < _items.Count && row != _highlight && e.Buttons == ImpellerPointerButtons.None)
			Highlight = row;
	}

	Point _pressedAt;

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		base.OnPointerPressed(e);
		_pressedAt = e.WindowPosition;
		e.Handled = true;
	}

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		base.OnPointerReleased(e);
		// A touch that moved scrolled the list: it doesn't pick the row it ends on. (A mouse press-drag-release still
		// picks, as in a desktop menu.)
		var dx = e.WindowPosition.X - _pressedAt.X;
		var dy = e.WindowPosition.Y - _pressedAt.Y;
		if (e.Device != ImpellerPointerDevice.Mouse && dx * dx + dy * dy > 64)
			return;
		var row = RowAt(e.Position);
		if (row >= 0 && row < _items.Count && e.Position.X >= 0 && e.Position.X <= Width)
			Picked?.Invoke(this, row);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var first = Math.Max(0, (int)(ScrollOffset.Y / _rowHeight));
		var last = Math.Min(_items.Count - 1, (int)((ScrollOffset.Y + Height) / _rowHeight));
		var paint = new RenderPaint { IsAntialias = true };
		var save = canvas.Save();
		canvas.ClipRect(Bounds.ToRenderRect());
		canvas.Translate(0, (float)-ScrollOffset.Y);
		for (var i = first; i <= last; i++)
		{
			var y = i * _rowHeight;
			if (i == _highlight)
			{
				paint.Color = theme.PrimaryContainer.WithOpacity(i == _selected ? 1 : 0.6);
				var highlight = ImpellerPaints.RoundRect(new Rect(4, y + 1, Width - 8, _rowHeight - 2), 6);
				canvas.DrawRoundRect(highlight, paint);
			}
			if (i == _selected)
			{
				paint.Color = theme.Primary;
				paint.Style = RenderPaintStyle.Stroke;
				paint.StrokeWidth = 1.8f;
				var check = new RenderPath();
				var cy = (float)(y + _rowHeight / 2);
				check.MoveTo(14, cy);
				check.LineTo(18, cy + 4);
				check.LineTo(25, cy - 4);
				canvas.DrawPath(check, paint);
				paint.Style = RenderPaintStyle.Fill;
			}
			var layout = _layouts[i];
			layout.Draw(canvas, 36, (float)(y + (_rowHeight - layout.Size.Height) / 2), (float)(Width - 44));
		}
		canvas.RestoreToCount(save);
	}
}

/// <summary>A month calendar (DatePicker): navigate months, pick a day; arrows move by day/week, PageUp/Down by month.</summary>
public sealed class ImpellerCalendarPopup : ImpellerAnchoredPopup
{
	readonly ImpellerMonthGrid _grid = new();
	readonly Action<DateTime> _picked;

	public ImpellerCalendarPopup(Rect anchor, DateTime? selected, DateTime? minimum, DateTime? maximum, Action<DateTime> picked) : base(anchor)
	{
		var day = (selected ?? DateTime.Today).Date;
		_grid.Selected = day;
		_grid.Focus = day;
		_grid.Minimum = minimum?.Date;
		_grid.Maximum = maximum?.Date;
		_grid.ShowMonth(day);
		_picked = picked;
		Semantics.Role = ImpellerSemanticRole.Grid;
	}

	protected internal override string? SemanticText => _grid.Month.ToString("MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture);

	protected internal override ImpellerSemanticCollection? SemanticCollection => _grid.Collection;

	protected internal override void AddVirtualSemantics(List<ImpellerVirtualSemantic> items)
		=> _grid.AddSemantics(items, Card, IsRightToLeft, ToRoot(Point.Zero));

	protected override bool MatchAnchorWidth => false;

	protected override Size ContentSize(Size windowSize) => ImpellerMonthGrid.Size;

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		var picked = _grid.Tap(Card, e.Position, IsRightToLeft);
		Invalidate();
		if (picked is { } day)
			Pick(day);
	}

	void Pick(DateTime day)
	{
		Close();
		_picked(day);
	}

	protected override void OnKeyDown(ImpellerKeyEventArgs e)
	{
		var (handled, picked) = _grid.Key(e.Key, IsRightToLeft);
		if (!handled)
			return;
		e.Handled = true;
		Invalidate();
		if (picked is { } day)
			Pick(day);
	}

	protected override void OnDraw(ImpellerCanvas canvas) => _grid.Draw(canvas, Card, IsRightToLeft, true);
}

/// <summary>Hour and minute columns (TimePicker), with AM/PM when the format uses a 12-hour clock.</summary>
public sealed class ImpellerTimePopup : ImpellerAnchoredPopup
{
	const double RowHeight = 32;
	readonly bool _twelveHour;
	readonly Action<TimeSpan> _picked;
	readonly ImpellerListPopupRows _hours;
	readonly ImpellerListPopupRows _minutes;
	readonly ImpellerListPopupRows? _period;
	readonly ImpellerButtonView _done;
	int _hour;
	int _minute;
	bool _pm;

	public ImpellerTimePopup(Rect anchor, TimeSpan? time, bool twelveHour, Action<TimeSpan> picked) : base(anchor)
	{
		_twelveHour = twelveHour;
		_picked = picked;
		var value = time ?? DateTime.Now.TimeOfDay;
		_hour = value.Hours;
		_minute = value.Minutes;
		_pm = _hour >= 12;

		var hours = twelveHour ? Enumerable.Range(1, 12).Select(h => h.ToString(CultureInfo.CurrentCulture)).ToList() : Enumerable.Range(0, 24).Select(h => h.ToString("00", CultureInfo.CurrentCulture)).ToList();
		var hourIndex = twelveHour ? (_hour % 12 == 0 ? 11 : _hour % 12 - 1) : _hour;
		_hours = new ImpellerListPopupRows(hours, hourIndex, RowHeight);
		_minutes = new ImpellerListPopupRows(Enumerable.Range(0, 60).Select(m => m.ToString("00", CultureInfo.CurrentCulture)).ToList(), _minute, RowHeight);
		_hours.Picked += (_, i) => { _hour = twelveHour ? (i + 1) % 12 + (_pm ? 12 : 0) : i; _hours.Selected = i; };
		_minutes.Picked += (_, i) => { _minute = i; _minutes.Selected = i; };
		Add(_hours);
		Add(_minutes);
		if (twelveHour)
		{
			var culture = CultureInfo.CurrentCulture.DateTimeFormat;
			_period = new ImpellerListPopupRows([culture.AMDesignator.Length > 0 ? culture.AMDesignator : "AM", culture.PMDesignator.Length > 0 ? culture.PMDesignator : "PM"], _pm ? 1 : 0, RowHeight);
			_period.Picked += (_, i) => { _pm = i == 1; _hour = _hour % 12 + (_pm ? 12 : 0); _period.Selected = i; };
			Add(_period);
		}
		_done = new ImpellerButtonView { Text = "Done" };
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

	protected override void OnKeyDown(ImpellerKeyEventArgs e)
	{
		if (e.Key == "Enter")
		{
			e.Handled = true;
			Commit();
		}
	}
}
