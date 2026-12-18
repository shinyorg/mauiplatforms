using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Controls;

/// <summary>One entry of a drawn menu.</summary>
public sealed class SkiaMenuEntry
{
	public string Text { get; init; } = "";
	public bool IsEnabled { get; init; } = true;
	public bool IsSeparator { get; init; }
	/// <summary>A check mark in front of the text (a toggled menu item).</summary>
	public bool IsChecked { get; init; }
	/// <summary>The keyboard shortcut shown at the right ("⌘S", "Ctrl+S").</summary>
	public string? Shortcut { get; init; }
	public SKImage? Icon { get; init; }
	public Action? Invoked { get; init; }
	public IReadOnlyList<SkiaMenuEntry>? Children { get; init; }

	public static SkiaMenuEntry Separator { get; } = new() { IsSeparator = true };
}

/// <summary>
/// A drawn popup menu in the overlay layer: context menus, the navigation bar's overflow menu, menu bar menus and
/// submenus. Clicking outside dismisses it; arrow keys, Enter and Escape drive it from the keyboard.
/// </summary>
public sealed class SkiaMenu : SkiaOverlay
{
	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	const double ItemHeight = 32;
	const double SeparatorHeight = 9;
	const double MinWidth = 160;
	const double HorizontalPadding = 12;
	readonly IReadOnlyList<SkiaMenuEntry> _entries;
	readonly Point _anchor;
	readonly Rect? _anchorRect;
	readonly SkiaMenu? _parentMenu;
	readonly List<(SkiaMenuEntry Entry, Rect Bounds, TextLayout? Text, TextLayout? Shortcut)> _rows = new();
	Rect _card;
	int _highlight = -1;
	SkiaMenu? _submenu;

	SkiaMenu(IReadOnlyList<SkiaMenuEntry> entries, Point anchor, Rect? anchorRect, SkiaMenu? parent)
	{
		_entries = entries;
		_anchor = anchor;
		_anchorRect = anchorRect;
		_parentMenu = parent;
		IsFocusable = true;
		HandlesInput = true;
		Semantics.Role = SkiaSemanticRole.Menu;
	}

	/// <summary>Raised when the menu closes (picked, dismissed or replaced).</summary>
	public event EventHandler? Closed;

	public override bool IsModal => false;

	/// <summary>The menu's items.</summary>
	public IReadOnlyList<SkiaMenuEntry> Entries => _entries;

	/// <summary>Whether this is a submenu, opened from an item of another menu.</summary>
	public bool IsSubmenu => _parentMenu is not null;

	/// <summary>
	/// Picks <paramref name="entry"/> (an item of this menu or of a submenu under it) as a click does: the menus close,
	/// then it runs. False when it's disabled, a separator or a submenu.
	/// </summary>
	public bool Pick(SkiaMenuEntry entry)
	{
		if (!entry.IsEnabled || entry.IsSeparator || entry.Children is { Count: > 0 })
			return false;
		CloseAll();
		entry.Invoked?.Invoke();
		return true;
	}

	/// <summary>Shows a menu with its top-left at <paramref name="position"/> (window coordinates), kept inside the window.</summary>
	public static SkiaMenu Show(SkiaRoot root, IReadOnlyList<SkiaMenuEntry> entries, Point position)
	{
		var menu = new SkiaMenu(entries, position, null, null);
		root.ShowOverlay(menu);
		root.Focus(menu);
		return menu;
	}

	/// <summary>Shows a menu below <paramref name="anchor"/> (window coordinates), or above it when there's no room.</summary>
	public static SkiaMenu ShowBelow(SkiaRoot root, IReadOnlyList<SkiaMenuEntry> entries, Rect anchor, bool alignEnd = false)
	{
		var menu = new SkiaMenu(entries, new Point(alignEnd ? anchor.Right : anchor.Left, anchor.Bottom), anchor, null) { AlignEnd = alignEnd };
		root.ShowOverlay(menu);
		root.Focus(menu);
		return menu;
	}

	bool AlignEnd { get; init; }

	public void Close()
	{
		_submenu?.Close();
		if (Root is { } root)
			root.HideOverlay(this);
		Closed?.Invoke(this, EventArgs.Empty);
	}

	void CloseAll()
	{
		var top = this;
		while (top._parentMenu is not null)
			top = top._parentMenu;
		top.Close();
	}

	public override bool DismissOnEscape()
	{
		Close();
		if (_parentMenu is not null && _parentMenu.Root is { } root)
			root.Focus(_parentMenu);
		return true;
	}

	public override void Layout(Size windowSize)
	{
		Frame = new Rect(0, 0, windowSize.Width, windowSize.Height);
		var theme = SkiaTheme.Current;
		var style = new TextStyle { FontSize = 14, Color = theme.OnSurface };
		var muted = style with { Color = theme.OnSurfaceMuted };
		_rows.Clear();

		var hasIcons = _entries.Any(e => e.Icon is not null || e.IsChecked);
		var textLeft = HorizontalPadding + (hasIcons ? 24 : 0);
		var width = MinWidth;
		var layouts = _entries.Select(e => e.IsSeparator
			? (null, null)
			: (new TextLayout(e.Text, e.IsEnabled ? style : muted, new TextLayoutOptions { LineBreakMode = LineBreakMode.NoWrap }),
				e.Shortcut is null ? null : new TextLayout(e.Shortcut, muted, new TextLayoutOptions { LineBreakMode = LineBreakMode.NoWrap })))
			.ToList();
		foreach (var (text, shortcut) in layouts.Where(l => l.Item1 is not null))
		{
			var rowWidth = textLeft + text!.Size.Width + (shortcut is null ? 0 : 32 + shortcut.Size.Width) + HorizontalPadding + 16;
			width = Math.Max(width, rowWidth);
		}
		// The card stays clear of the status bar, home indicator and side rails.
		var safe = SafeBounds(windowSize);
		width = Math.Min(width, safe.Width - 16);

		var y = 6.0;
		for (var i = 0; i < _entries.Count; i++)
		{
			var entry = _entries[i];
			var height = entry.IsSeparator ? SeparatorHeight : ItemHeight;
			_rows.Add((entry, new Rect(0, y, width, height), layouts[i].Item1, layouts[i].Item2));
			y += height;
		}
		var cardHeight = Math.Min(y + 6, safe.Height - 16);

		var x = AlignEnd ? _anchor.X - width : _anchor.X;
		var top = _anchor.Y;
		if (top + cardHeight > safe.Bottom - 8)
			top = _anchorRect is { } r ? r.Top - cardHeight : safe.Bottom - 8 - cardHeight;
		x = Math.Clamp(x, safe.Left + 8, Math.Max(safe.Left + 8, safe.Right - width - 8));
		top = Math.Clamp(top, safe.Top + 8, Math.Max(safe.Top + 8, safe.Bottom - cardHeight - 8));
		_card = new Rect(x, top, width, cardHeight);
	}

	protected override bool HitTestSelf(Point point) => true;

	// The entries read as menu items (separators are skipped); activating one taps it.
	protected internal override void AddVirtualSemantics(List<SkiaVirtualSemantic> items)
	{
		items.AddRange(_rows.Select(r => new SkiaVirtualSemantic(
			SkiaSemanticRole.MenuItem,
			r.Entry.IsSeparator ? "" : r.Entry.Children is { Count: > 0 } ? $"{r.Entry.Text}, submenu" : r.Entry.Shortcut is { } shortcut ? $"{r.Entry.Text}, {shortcut}" : r.Entry.Text,
			new Rect(_card.X + r.Bounds.X, _card.Y + r.Bounds.Y, r.Bounds.Width, r.Bounds.Height),
			r.Entry.IsChecked ? true : null)
		{
			Enabled = r.Entry.IsEnabled,
		}));
	}

	int RowAt(Point p)
	{
		var local = new Point(p.X - _card.X, p.Y - _card.Y);
		return _rows.FindIndex(r => !r.Entry.IsSeparator && r.Bounds.Contains(local));
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		e.Handled = true;
		// A press outside the card dismisses the menu (and doesn't reach what's below).
		if (!_card.Contains(e.Position))
			CloseAll();
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		var row = RowAt(e.Position);
		if (row >= 0)
			Activate(row);
	}

	protected override void OnPointerMoved(SkiaPointerEventArgs e)
	{
		var row = _card.Contains(e.Position) ? RowAt(e.Position) : -1;
		if (row != _highlight && row >= 0)
		{
			_highlight = row;
			OpenSubmenuIfAny(row);
			Invalidate();
		}
	}

	void OpenSubmenuIfAny(int row)
	{
		var entry = _rows[row].Entry;
		if (_submenu is not null && (_highlight != row || entry.Children is null))
		{
			_submenu.Close();
			_submenu = null;
		}
		if (entry.Children is { Count: > 0 } children && _submenu is null && Root is { } root && entry.IsEnabled)
		{
			var bounds = _rows[row].Bounds;
			_submenu = new SkiaMenu(children, new Point(_card.Right - 4, _card.Y + bounds.Y - 6), null, this);
			root.ShowOverlay(_submenu);
		}
	}

	void Activate(int row)
	{
		var entry = _rows[row].Entry;
		if (!entry.IsEnabled || entry.IsSeparator)
			return;
		if (entry.Children is { Count: > 0 })
		{
			_highlight = row;
			OpenSubmenuIfAny(row);
			if (_submenu is not null && Root is { } root)
				root.Focus(_submenu);
			return;
		}
		CloseAll();
		entry.Invoked?.Invoke();
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		var selectable = Enumerable.Range(0, _rows.Count).Where(i => !_rows[i].Entry.IsSeparator && _rows[i].Entry.IsEnabled).ToList();
		if (selectable.Count == 0)
			return;
		var position = selectable.IndexOf(_highlight);
		switch (e.Key)
		{
			case "ArrowDown":
				_highlight = selectable[(position + 1) % selectable.Count];
				break;
			case "ArrowUp":
				_highlight = selectable[position <= 0 ? selectable.Count - 1 : position - 1];
				break;
			case "ArrowRight":
				if (_highlight >= 0)
					Activate(_highlight);
				break;
			case "ArrowLeft":
				if (_parentMenu is not null)
					DismissOnEscape();
				break;
			case "Enter" or " ":
				if (_highlight >= 0)
					Activate(_highlight);
				break;
			default:
				return;
		}
		e.Handled = true;
		Invalidate();
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		using var shadow = new SKPaint { IsAntialias = true, ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 4, 8, 8, new SKColor(0, 0, 0, 0x40)) };
		using var card = SkiaPaints.RoundRect(_card, 8);
		canvas.DrawRoundRect(card, shadow);
		using var fill = new SKPaint { IsAntialias = true, Color = theme.Surface };
		canvas.DrawRoundRect(card, fill);
		using var outline = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = theme.Outline.WithOpacity(0.7), StrokeWidth = 1 };
		canvas.DrawRoundRect(card, outline);

		var save = canvas.Save();
		canvas.ClipRoundRect(card, antialias: true);
		canvas.Translate((float)_card.X, (float)_card.Y);
		var hasIcons = _entries.Any(e => e.Icon is not null || e.IsChecked);
		var textLeft = HorizontalPadding + (hasIcons ? 24 : 0);
		using var paint = new SKPaint { IsAntialias = true };
		for (var i = 0; i < _rows.Count; i++)
		{
			var (entry, bounds, text, shortcut) = _rows[i];
			if (entry.IsSeparator)
			{
				paint.Color = theme.Outline;
				canvas.DrawRect((float)bounds.X + 8, (float)(bounds.Y + bounds.Height / 2), (float)bounds.Width - 16, 1, paint);
			}
			else
			{
				if (i == _highlight && entry.IsEnabled)
				{
					paint.Color = theme.PrimaryContainer;
					using var highlight = SkiaPaints.RoundRect(new Rect(bounds.X + 4, bounds.Y, bounds.Width - 8, bounds.Height), 4);
					canvas.DrawRoundRect(highlight, paint);
				}
				var cy = bounds.Y + bounds.Height / 2;
				if (entry.Icon is { } icon)
				{
					var size = 16.0;
					canvas.DrawImage(icon, new SKRect((float)HorizontalPadding, (float)(cy - size / 2), (float)(HorizontalPadding + size), (float)(cy + size / 2)), new SKSamplingOptions(SKFilterMode.Linear), null);
				}
				else if (entry.IsChecked)
				{
					paint.Color = theme.OnSurface;
					paint.Style = SKPaintStyle.Stroke;
					paint.StrokeWidth = 1.8f;
					using var checkBuilder = new SKPathBuilder();
					checkBuilder.MoveTo((float)HorizontalPadding + 2, (float)cy);
					checkBuilder.LineTo((float)HorizontalPadding + 6, (float)cy + 4);
					checkBuilder.LineTo((float)HorizontalPadding + 13, (float)cy - 4);
					using var check = checkBuilder.Detach();
					canvas.DrawPath(check, paint);
					paint.Style = SKPaintStyle.Fill;
				}
				text?.Draw(canvas, (float)textLeft, (float)(cy - text.Size.Height / 2), (float)text.Size.Width);
				if (shortcut is not null)
					shortcut.Draw(canvas, (float)(bounds.Right - HorizontalPadding - shortcut.Size.Width), (float)(cy - shortcut.Size.Height / 2), (float)shortcut.Size.Width);
				if (entry.Children is { Count: > 0 })
				{
					paint.Color = theme.OnSurfaceMuted;
					paint.Style = SKPaintStyle.Stroke;
					paint.StrokeWidth = 1.5f;
					using var chevronBuilder = new SKPathBuilder();
					var cx = (float)(bounds.Right - HorizontalPadding);
					chevronBuilder.MoveTo(cx - 4, (float)cy - 4);
					chevronBuilder.LineTo(cx, (float)cy);
					chevronBuilder.LineTo(cx - 4, (float)cy + 4);
					using var chevron = chevronBuilder.Detach();
					canvas.DrawPath(chevron, paint);
					paint.Style = SKPaintStyle.Fill;
				}
			}
		}
		canvas.RestoreToCount(save);
	}
}
