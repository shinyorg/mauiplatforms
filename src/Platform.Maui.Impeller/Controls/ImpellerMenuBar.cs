using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>Turns MAUI menus (MenuBarItem, MenuFlyout, MenuFlyoutSubItem, separators) into drawn menu entries, and finds keyboard accelerators.</summary>
public static class ImpellerMenus
{
	static bool Apple => OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || ImpellerPlatform.IsApple;

	public static IReadOnlyList<ImpellerMenuEntry> Entries(IEnumerable<IMenuElement> items)
		=> items.Select(Entry).ToList();

	static ImpellerMenuEntry Entry(IMenuElement item) => item switch
	{
		IMenuFlyoutSeparator => ImpellerMenuEntry.Separator,
		IMenuFlyoutSubItem sub => new ImpellerMenuEntry
		{
			Text = sub.Text ?? "",
			IsEnabled = sub.IsEnabled,
			Children = Entries(sub.OfType<IMenuElement>()),
		},
		IMenuFlyoutItem flyoutItem => new ImpellerMenuEntry
		{
			Text = flyoutItem.Text ?? "",
			IsEnabled = flyoutItem.IsEnabled,
			Shortcut = flyoutItem.KeyboardAccelerators?.FirstOrDefault() is { } accelerator ? Describe(accelerator) : null,
			Invoked = () => flyoutItem.Clicked(),
		},
		_ => new ImpellerMenuEntry { Text = (item as IText)?.Text ?? "", IsEnabled = item.IsEnabled, Invoked = () => item.Clicked() },
	};

	/// <summary>"⌘⇧B" on Apple platforms, "Ctrl+Shift+B" elsewhere.</summary>
	public static string Describe(IKeyboardAccelerator accelerator)
	{
		var key = (accelerator.Key ?? "").ToUpperInvariant();
		var m = accelerator.Modifiers;
		if (Apple)
		{
			var prefix = (m.HasFlag(KeyboardAcceleratorModifiers.Ctrl) || m.HasFlag(KeyboardAcceleratorModifiers.Cmd) ? "⌘" : "")
				+ (m.HasFlag(KeyboardAcceleratorModifiers.Alt) ? "⌥" : "")
				+ (m.HasFlag(KeyboardAcceleratorModifiers.Shift) ? "⇧" : "");
			return prefix + key;
		}
		var parts = new List<string>();
		if (m.HasFlag(KeyboardAcceleratorModifiers.Ctrl) || m.HasFlag(KeyboardAcceleratorModifiers.Cmd))
			parts.Add("Ctrl");
		if (m.HasFlag(KeyboardAcceleratorModifiers.Alt))
			parts.Add("Alt");
		if (m.HasFlag(KeyboardAcceleratorModifiers.Shift))
			parts.Add("Shift");
		parts.Add(key);
		return string.Join('+', parts);
	}

	/// <summary>True when the key event is <paramref name="accelerator"/> (Ctrl and ⌘ are one on Apple platforms).</summary>
	public static bool Matches(IKeyboardAccelerator accelerator, ImpellerKeyEventArgs e)
	{
		if (!string.Equals(accelerator.Key, e.Key, StringComparison.OrdinalIgnoreCase))
			return false;
		var m = accelerator.Modifiers;
		var wantsCommand = m.HasFlag(KeyboardAcceleratorModifiers.Ctrl) || m.HasFlag(KeyboardAcceleratorModifiers.Cmd);
		var command = Apple ? e.Modifiers.HasFlag(ImpellerKeyModifiers.Meta) : e.Modifiers.HasFlag(ImpellerKeyModifiers.Control);
		return wantsCommand == command
			&& m.HasFlag(KeyboardAcceleratorModifiers.Shift) == e.Modifiers.HasFlag(ImpellerKeyModifiers.Shift)
			&& m.HasFlag(KeyboardAcceleratorModifiers.Alt) == e.Modifiers.HasFlag(ImpellerKeyModifiers.Alt);
	}

	/// <summary>The first enabled menu item in <paramref name="items"/> (searching submenus) with an accelerator matching the key.</summary>
	public static IMenuFlyoutItem? FindAccelerator(IEnumerable<IMenuElement> items, ImpellerKeyEventArgs e)
	{
		foreach (var item in items.Where(i => i.IsEnabled))
		{
			var found = item switch
			{
				IMenuFlyoutSubItem sub => FindAccelerator(sub.OfType<IMenuElement>(), e),
				IMenuFlyoutItem flyoutItem when flyoutItem.KeyboardAccelerators?.Any(a => Matches(a, e)) == true => flyoutItem,
				_ => null,
			};
			if (found is not null)
				return found;
		}
		return null;
	}
}

/// <summary>The window's menu bar (Page.MenuBarItems): titles along the top; click one (or hover while one is open) for its menu.</summary>
public class ImpellerMenuBarView : ImpellerView
{
	public const double BarHeight = 32;
	IReadOnlyList<IMenuBarItem> _items = [];
	readonly List<TextLayout> _titles = new();
	int _open = -1;
	ImpellerMenu? _menu;

	public ImpellerMenuBarView()
	{
		HandlesInput = true;
		Semantics.Role = ImpellerSemanticRole.MenuBar;
	}

	protected internal override string? SemanticText => "Menu bar";

	// Each title reads as a menu item of the bar (selected while its menu is open); activating one opens its menu.
	protected internal override void AddVirtualSemantics(List<ImpellerVirtualSemantic> items)
	{
		var origin = ToRoot(Point.Zero);
		items.AddRange(_items.Select((item, i) =>
		{
			var rect = TitleRect(i);
			return new ImpellerVirtualSemantic(ImpellerSemanticRole.MenuItem, item.Text ?? "", new Rect(origin.X + rect.X, origin.Y + rect.Y, rect.Width, rect.Height), i == _open)
			{
				Enabled = item.IsEnabled,
				Expanded = i == _open,
			};
		}));
	}

	public IReadOnlyList<IMenuBarItem> Items
	{
		get => _items;
		set
		{
			_items = value;
			RebuildTitles();
			IsVisible = value.Count > 0;
			InvalidateLayout();
		}
	}

	void RebuildTitles()
	{
		_titles.Clear();
		var style = new TextStyle { FontSize = 13, Color = ImpellerTheme.Current.OnSurface };
		_titles.AddRange(_items.Select(i => new TextLayout(i.Text ?? "", i.IsEnabled ? style : style with { Color = ImpellerTheme.Current.OnSurfaceMuted }, new TextLayoutOptions())));
		Invalidate();
	}

	protected override void OnThemeChanged()
	{
		RebuildTitles();
		base.OnThemeChanged();
	}

	Rect TitleRect(int index)
	{
		var x = 6.0;
		for (var i = 0; i < index; i++)
			x += _titles[i].Size.Width + 20;
		return new Rect(x, 3, _titles[index].Size.Width + 20, BarHeight - 6);
	}

	int TitleAt(Point p) => Enumerable.Range(0, _titles.Count).FirstOrDefault(i => TitleRect(i).Contains(p), -1);

	void Open(int index)
	{
		_menu?.Close();
		_menu = null;
		_open = index;
		Invalidate();
		if (index < 0 || Root is not { } root || !_items[index].IsEnabled)
			return;
		var anchor = TitleRect(index);
		var origin = ToRoot(anchor.Location);
		var menu = ImpellerMenu.ShowBelow(root, ImpellerMenus.Entries(_items[index].OfType<IMenuElement>()), new Rect(origin, anchor.Size));
		menu.Closed += (_, _) =>
		{
			if (_menu == menu)
			{
				_menu = null;
				_open = -1;
				Invalidate();
			}
		};
		_menu = menu;
	}

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		e.Handled = true;
		var index = TitleAt(e.Position);
		Open(index == _open ? -1 : index);
	}

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		var index = TitleAt(e.Position);
		if (_open >= 0 && index >= 0 && index != _open)
			Open(index);
		SetHover(index);
	}

	protected override void OnPointerExited(ImpellerPointerEventArgs e) => SetHover(-1);

	int _hover = -1;

	// Repaints only when the title under the pointer changes.
	void SetHover(int index)
	{
		if (index == _hover)
			return;
		_hover = index;
		Invalidate();
	}

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var paint = new RenderPaint { Color = theme.Surface };
		canvas.DrawRect(Bounds.ToRenderRect(), paint);
		paint.Color = theme.Outline.WithOpacity(0.6);
		canvas.DrawRect(0, (float)Height - 1, (float)Width, 1, paint);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var paint = new RenderPaint { IsAntialias = true };
		for (var i = 0; i < _titles.Count; i++)
		{
			var rect = TitleRect(i);
			if (i == _open)
			{
				paint.Color = theme.PrimaryContainer;
				var shape = ImpellerPaints.RoundRect(rect, 4);
				canvas.DrawRoundRect(shape, paint);
			}
			else if (i == _hover && _items[i].IsEnabled && theme.Controls.HoverLayerOpacity > 0)
			{
				paint.Color = theme.OnSurface.WithOpacity(theme.Controls.HoverLayerOpacity);
				var shape = ImpellerPaints.RoundRect(rect, 4);
				canvas.DrawRoundRect(shape, paint);
			}
			var title = _titles[i];
			title.Draw(canvas, (float)(rect.X + 10), (float)(rect.Center.Y - title.Size.Height / 2), (float)title.Size.Width);
		}
	}
}

/// <summary>A tooltip bubble in the overlay layer, near the pointer.</summary>
public sealed class ImpellerToolTip : ImpellerOverlay
{
	readonly TextLayout _text;
	readonly Point _at;
	Rect _bubble;

	public ImpellerToolTip(string text, Point at, ImpellerView? owner = null)
	{
		Owner = owner;
		var theme = ImpellerTheme.Current;
		_text = new TextLayout(text, new TextStyle { FontSize = 12, Color = theme.Background }, new TextLayoutOptions { MaxWidth = 300 });
		_at = at;
		InputTransparent = true;
	}

	/// <summary>The view the tip is about: it goes when that view leaves the window.</summary>
	public ImpellerView? Owner { get; }

	public override bool IsModal => false;

	public override ImpellerView? HitTest(Point point) => null;

	public override bool Covers(Rect area) => _bubble.IntersectsWith(area);

	public override void Layout(Size windowSize)
	{
		Frame = new Rect(0, 0, windowSize.Width, windowSize.Height);
		var width = _text.Size.Width + 16;
		var height = _text.Size.Height + 10;
		var x = Math.Clamp(_at.X, 4, Math.Max(4, windowSize.Width - width - 4));
		var y = _at.Y + 20 + height > windowSize.Height ? _at.Y - height - 8 : _at.Y + 20;
		_bubble = new Rect(x, y, width, height);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var paint = new RenderPaint { IsAntialias = true, Color = theme.OnSurface.WithOpacity(0.92) };
		var shape = ImpellerPaints.RoundRect(_bubble, 6);
		canvas.DrawRoundRect(shape, paint);
		_text.Draw(canvas, (float)_bubble.X + 8, (float)_bubble.Y + 5, (float)_bubble.Width - 16);
	}
}
