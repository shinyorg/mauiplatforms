using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Handlers;

/// <summary>Shell's node: the flyout pane, and the main area (navigation bar, top tabs, page, bottom tabs).</summary>
public class SkiaShellView : SkiaView
{
	public SkiaShellView()
	{
		Main.Add(PageHost);
		Main.Add(TopTabs);
		Main.Add(BottomTabs);
		Main.Add(Bar);
		Add(Main);
		Add(Scrim);
		Pane.Add(Items);
		Add(Pane);
	}

	public SkiaView Main { get; } = new() { ClipsToBounds = true };
	public SkiaPageHost PageHost { get; } = new();
	public SkiaNavigationBar Bar { get; } = new();
	public SkiaTabBar TopTabs { get; } = new() { Placement = SkiaTabBarPlacement.Top, IsVisible = false };
	public SkiaTabBar BottomTabs { get; } = new() { Placement = SkiaTabBarPlacement.Bottom, IsVisible = false };
	public SkiaFlyoutScrim Scrim { get; } = new();
	public SkiaFlyoutPane Pane { get; } = new() { ClipsToBounds = true };
	public SkiaShellFlyoutList Items { get; } = new();

	/// <summary>How far the flyout is open and how wide it is, or null when a touch swipe can't open or close it.</summary>
	public Func<(double Open, double Width)?>? SwipeState { get; set; }

	/// <summary>A swipe moved the flyout: the new open amount.</summary>
	public event EventHandler<double>? SwipeMoved;

	/// <summary>A swipe ended: its speed in open amounts per second (positive opens).</summary>
	public event EventHandler<double>? SwipeEnded;

	readonly SkiaSwipeTracker _swipe = new();

	protected internal override void OnPreviewPointerPressed(SkiaPointerEventArgs e)
		=> _swipe.Press(e, IsRightToLeft ? e.Position.X > Width - SkiaSwipeTracker.EdgeWidth : e.Position.X < SkiaSwipeTracker.EdgeWidth);

	protected internal override bool OnInterceptPointerMoved(SkiaPointerEventArgs e)
		=> _swipe.Intercept(e, IsRightToLeft, SwipeState?.Invoke());

	protected override void OnPointerMoved(SkiaPointerEventArgs e)
	{
		if (_swipe.Move(e, IsRightToLeft) is { } open)
			SwipeMoved?.Invoke(this, open);
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		if (_swipe.End(e, IsRightToLeft) is { } speed)
			SwipeEnded?.Invoke(this, speed);
	}

	protected override void OnPointerCanceled(SkiaPointerEventArgs e)
	{
		if (_swipe.End(e, IsRightToLeft) is { } speed)
			SwipeEnded?.Invoke(this, speed);
	}
}

/// <summary>
/// Shell's flyout items: a row per item or menu item, in groups divided by separators. A row is drawn (icon and title,
/// per <see cref="SkiaTheme.FlyoutItem"/>) unless it carries a view made from the app's item template, which the list
/// lays out in its place.
/// </summary>
public class SkiaShellFlyoutList : SkiaScrollView
{
	public sealed record Row(Element Element, string Title, bool IsSeparator, bool IsSelected)
	{
		public SKImage? Icon { get; set; }

		/// <summary>Counts the icon's loads, so a slower earlier load can't replace the icon of a later one.</summary>
		internal int IconLoads { get; set; }

		/// <summary>The row's view, from the app's ItemTemplate / MenuItemTemplate; null for a drawn row.</summary>
		public IView? View { get; init; }

		/// <summary>The view's node (a child of the list).</summary>
		public SkiaView? Node { get; init; }

		internal double Height { get; set; }
	}

	const double SeparatorHeight = 13;
	IReadOnlyList<Row> _rows = [];
	readonly List<TextLayout?> _layouts = new();
	SkiaFlyoutItemStyle? _layoutStyle;
	int _hover = -1;

	public event EventHandler<Element>? ItemSelected;

	public SkiaShellFlyoutList()
	{
		HandlesInput = true;
		Cursor = SkiaCursor.Hand;
		// The flyout's items: a list in a navigation landmark, each row a list item (selected: the current one).
		Semantics.Role = SkiaSemanticRole.List;
		Semantics.Landmark = SkiaLandmark.Navigation;
	}

	static SkiaFlyoutItemStyle ItemStyle => SkiaTheme.Current.FlyoutItem;

	IEnumerable<int> ItemRows => Enumerable.Range(0, _rows.Count).Where(i => !_rows[i].IsSeparator);

	protected internal override SkiaSemanticCollection? SemanticCollection
	{
		get
		{
			var count = ItemRows.Count();
			return new SkiaSemanticCollection(count, count, 1, SkiaSemanticSelectionMode.Single);
		}
	}

	double HeightOf(Row row, SkiaFlyoutItemStyle style)
		=> row.IsSeparator ? SeparatorHeight : row.View is not null ? row.Height : style.RowHeight;

	/// <summary>Each row's top, in content coordinates (before scrolling).</summary>
	List<double> RowTops(SkiaFlyoutItemStyle style)
	{
		var tops = new List<double>(_rows.Count);
		var y = style.ListPadding;
		foreach (var row in _rows)
		{
			tops.Add(y);
			y += HeightOf(row, style);
		}
		return tops;
	}

	protected internal override void AddVirtualSemantics(List<SkiaVirtualSemantic> items)
	{
		var style = ItemStyle;
		var origin = ToRoot(Point.Zero);
		var viewport = BoundsInRoot();
		var rows = ItemRows.ToList();
		var tops = RowTops(style);
		items.AddRange(rows
			.Select((i, position) => (Index: i, Position: position, Rect: new Rect(origin.X, origin.Y + tops[i] - ScrollOffset.Y, Width, HeightOf(_rows[i], style)).Intersect(viewport)))
			.Where(x => x.Rect.Height > 1)
			.Select(x => new SkiaVirtualSemantic(SkiaSemanticRole.ListItem, _rows[x.Index].Title, x.Rect, _rows[x.Index].IsSelected)
			{
				CollectionItem = new SkiaSemanticCollectionItem(x.Position, rows.Count),
			}));
	}

	/// <summary>Replaces the rows. Template views' nodes must already be children of the list (the handler adds them).</summary>
	public void SetRows(IReadOnlyList<Row> rows)
	{
		_rows = rows;
		RowsChanged();
		ArrangeTemplatedRows();
	}

	/// <summary>A row's icon arrived (the title may move): the titles are laid out again on the next draw.</summary>
	public void RowsChanged()
	{
		_layoutStyle = null;
		Invalidate();
	}

	protected override void OnSizeChanged()
	{
		base.OnSizeChanged();
		_layoutStyle = null;
	}

	void BuildLayouts(SkiaFlyoutItemStyle style)
	{
		_layoutStyle = style;
		_layouts.Clear();
		var family = string.IsNullOrEmpty(style.FontFamily) ? null : style.FontFamily;
		_layouts.AddRange(_rows.Select(r => r.IsSeparator || r.View is not null ? null : new TextLayout(r.Title, new TextStyle
		{
			FontFamily = family,
			FontSize = (float)style.FontSize,
			FontWeight = r.IsSelected ? style.SelectedFontWeight : style.FontWeight,
			Color = SKColors.Black,
		}, new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation, MaxWidth = (float)Math.Max(1, TextRight(style) - style.Columns(style.RowInset, r.Icon is not null).TextX) })));
	}

	double TextRight(SkiaFlyoutItemStyle style) => Width - style.RowInset - style.TrailingPadding;

	/// <summary>Measures the template rows at the list's width and arranges them where their rows are.</summary>
	public void ArrangeTemplatedRows()
	{
		var style = ItemStyle;
		var width = Width;
		foreach (var row in _rows.Where(r => r.View is not null))
			row.Height = width > 0 ? row.View!.Measure(width, double.PositiveInfinity).Height : 0;
		var tops = RowTops(style);
		foreach (var i in Enumerable.Range(0, _rows.Count).Where(i => _rows[i].View is not null))
			_rows[i].View!.Arrange(new Rect(0, tops[i], width, _rows[i].Height));
	}

	public override Size ContentSize
	{
		get
		{
			var style = ItemStyle;
			return new(Width, _rows.Sum(r => HeightOf(r, style)) + style.ListPadding * 2);
		}
	}

	(int Index, Rect Bounds) RowAt(Point p)
	{
		var style = ItemStyle;
		var y = style.ListPadding - ScrollOffset.Y;
		for (var i = 0; i < _rows.Count; i++)
		{
			var h = HeightOf(_rows[i], style);
			if (p.Y >= y && p.Y < y + h)
				return (i, new Rect(0, y, Width, h));
			y += h;
		}
		return (-1, Rect.Zero);
	}

	protected override void OnPointerMoved(SkiaPointerEventArgs e)
	{
		base.OnPointerMoved(e);
		var (index, _) = RowAt(e.Position);
		if (index != _hover)
		{
			_hover = index;
			Invalidate();
		}
	}

	protected override void OnPointerExited(SkiaPointerEventArgs e)
	{
		_hover = -1;
		Invalidate();
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		base.OnPointerPressed(e);
		e.Handled = true;
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		base.OnPointerReleased(e);
		var (index, _) = RowAt(e.Position);
		if (index >= 0 && !_rows[index].IsSeparator)
			ItemSelected?.Invoke(this, _rows[index].Element);
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var style = theme.FlyoutItem;
		if (!ReferenceEquals(_layoutStyle, style))
			BuildLayouts(style);
		var y = style.ListPadding - ScrollOffset.Y;
		using var paint = new SKPaint { IsAntialias = true };
		var save = canvas.Save();
		canvas.ClipRect(Bounds.ToSKRect());
		for (var i = 0; i < _rows.Count; i++)
		{
			var row = _rows[i];
			var height = HeightOf(row, style);
			if (row.IsSeparator)
			{
				paint.Color = theme.Outline;
				canvas.DrawRect(16, (float)(y + SeparatorHeight / 2), (float)Width - 32, 1, paint);
			}
			else if (row.View is null)
			{
				DrawRow(canvas, theme, style, i, new Rect(style.RowInset, y + style.HighlightInset, Width - style.RowInset * 2, height - style.HighlightInset * 2), paint);
			}
			y += height;
		}
		canvas.RestoreToCount(save);
	}

	void DrawRow(SKCanvas canvas, SkiaTheme theme, SkiaFlyoutItemStyle style, int index, Rect rect, SKPaint paint)
	{
		var row = _rows[index];
		if (row.IsSelected || index == _hover && theme.Controls.HoverHighlight)
		{
			paint.Color = row.IsSelected
				? style.SelectedBackground ?? theme.PrimaryContainer
				: style.HoverBackground ?? theme.OnSurface.WithOpacity(0.05);
			if (style.HighlightCornerRadius > 0)
			{
				using var highlight = SkiaPaints.RoundRect(rect, style.HighlightCornerRadius);
				canvas.DrawRoundRect(highlight, paint);
			}
			else
			{
				canvas.DrawRect(rect.ToSKRect(), paint);
			}
		}
		var color = row.IsSelected ? style.SelectedTextColor ?? theme.Primary : style.TextColor ?? theme.OnSurface;
		var (iconX, textX) = style.Columns(rect.X, row.Icon is not null);
		if (row.Icon is { } icon)
		{
			// Template icons are tinted in the drawn look; MAUI's native templates draw the image as it is.
			using var tint = style.TintIcons ? new SKPaint { IsAntialias = true, ColorFilter = SKColorFilter.CreateBlendMode(color, SKBlendMode.SrcIn) } : new SKPaint { IsAntialias = true };
			var size = style.IconSize;
			var iconRect = SkiaImages.AspectRect(Aspect.AspectFit, new Size(icon.Width, icon.Height), new Rect(iconX, rect.Center.Y - size / 2, size, size));
			canvas.DrawImage(icon, iconRect.ToSKRect(), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), tint);
		}
		if (_layouts[index] is { } layout)
		{
			// The run color passed in (not an SrcIn layer), so color glyphs such as emoji keep their colors.
			layout.Draw(canvas, (float)textX, (float)(rect.Center.Y - layout.Size.Height / 2), (float)Math.Max(0, TextRight(style) - textX), color);
		}
	}
}

/// <summary>
/// MAUI Shell: the flyout (header, items or FlyoutContent, footer; docked when Locked, sliding over when Flyout), the
/// navigation bar (back with BackButtonBehavior, menu, title or TitleView, toolbar items), top tabs for a section's
/// contents and bottom tabs for an item's sections (with badges), and the current page of the current section's stack.
/// Tab changes are proposed to Shell first, so Navigating can cancel or defer them.
/// </summary>
public class ShellHandler : SkiaViewHandler<Shell, SkiaShellView>
{

	public static IPropertyMapper<Shell, ShellHandler> Mapper =
		new PropertyMapper<Shell, ShellHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(Shell.CurrentItem)] = (h, _) => h.Refresh(),
			[nameof(Shell.FlyoutIsPresented)] = MapFlyoutPresentation,
			[nameof(Shell.FlyoutBehavior)] = MapFlyoutPresentation,
			[nameof(Shell.FlyoutWidth)] = MapFlyoutPresentation,
			[nameof(Shell.FlyoutBackgroundColor)] = MapFlyoutBackground,
			[nameof(Shell.FlyoutBackground)] = MapFlyoutBackground,
			[nameof(Shell.FlyoutHeader)] = MapFlyoutChrome,
			[nameof(Shell.FlyoutFooter)] = MapFlyoutChrome,
			[nameof(Shell.FlyoutHeaderTemplate)] = MapFlyoutChrome,
			[nameof(Shell.FlyoutFooterTemplate)] = MapFlyoutChrome,
			[nameof(Shell.FlyoutContent)] = MapFlyoutChrome,
			[nameof(Shell.FlyoutContentTemplate)] = MapFlyoutChrome,
			[nameof(Shell.ItemTemplate)] = MapFlyoutChrome,
			[nameof(Shell.MenuItemTemplate)] = MapFlyoutChrome,
		};

	public ShellHandler() : base(Mapper)
	{
	}

	IShellController Controller => (IShellController)VirtualView;

	Page? _page;
	SkiaView? _pageNode;
	ShellSection? _section;
	int _depth;
	bool _navigationAnimated = true;
	(View? View, SkiaView? Node) _header;
	(View? View, SkiaView? Node) _footer;
	(View? View, SkiaView? Node) _flyoutContent;
	readonly List<BindableObject> _chrome = new();
	readonly List<BaseShellItem> _tabItems = new();
	IReadOnlyList<ShellSection> _sections = [];
	IReadOnlyList<ShellContent> _contents = [];
	bool _docked;
	double _open;
	TimeSpan _animationStart = TimeSpan.MinValue;
	double _animationFrom;
	int _animationGeneration;

	protected override SkiaShellView CreatePlatformView() => new();

	protected override void ConnectHandler(SkiaShellView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Bar.Leading.Clicked += OnLeading;
		platformView.Scrim.Tapped += OnScrimTapped;
		platformView.Items.ItemSelected += OnFlyoutItemSelected;
		platformView.TopTabs.TabSelected += OnTopTab;
		platformView.BottomTabs.TabSelected += OnBottomTab;
		platformView.KeyDown += OnKeyDown;
		platformView.SwipeState = SwipeState;
		platformView.SwipeMoved += OnSwipeMoved;
		platformView.SwipeEnded += OnSwipeEnded;
		VirtualView.Navigated += OnNavigated;
		Controller.FlyoutItemsChanged += OnStructureChanged;
		Controller.StructureChanged += OnStructureChanged;
		Refresh();
	}

	protected override void DisconnectHandler(SkiaShellView platformView)
	{
		platformView.Bar.Leading.Clicked -= OnLeading;
		platformView.Scrim.Tapped -= OnScrimTapped;
		platformView.Items.ItemSelected -= OnFlyoutItemSelected;
		platformView.TopTabs.TabSelected -= OnTopTab;
		platformView.BottomTabs.TabSelected -= OnBottomTab;
		platformView.KeyDown -= OnKeyDown;
		platformView.SwipeState = null;
		platformView.SwipeMoved -= OnSwipeMoved;
		platformView.SwipeEnded -= OnSwipeEnded;
		VirtualView.Navigated -= OnNavigated;
		Controller.FlyoutItemsChanged -= OnStructureChanged;
		Controller.StructureChanged -= OnStructureChanged;
		ObserveSection(null);
		platformView.PageHost.Finish();
		ObserveChrome();
		ObserveTabs([]);
		ObserveFlyoutIcons([]);
		ObserveTabIcons(null, []);
		foreach (var entry in _flyoutItemViews.Values.ToList())
			RemoveFlyoutItemView(entry);
		_flyoutItemViews.Clear();
		base.DisconnectHandler(platformView);
	}

	void OnNavigated(object? sender, ShellNavigatedEventArgs e) => Refresh();

	void OnStructureChanged(object? sender, EventArgs e) => Refresh();

	void OnSectionNavigationRequested(object? sender, NavigationRequestedEventArgs e)
	{
		_navigationAnimated = e.Animated;
		Refresh();
	}

	void OnSectionPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == nameof(ShellSection.CurrentItem))
			Refresh();
	}

	void OnScrimTapped(object? sender, EventArgs e) => VirtualView.FlyoutIsPresented = false;

	(double Open, double Width)? SwipeState()
		=> _docked || VirtualView.FlyoutBehavior != FlyoutBehavior.Flyout ? null : (_open, PaneWidth(PlatformView.Width));

	void OnSwipeMoved(object? sender, double open)
	{
		_animationGeneration++; // a running open/close animation stops
		_open = open;
		ApplyFlyout();
	}

	void OnSwipeEnded(object? sender, double speed)
	{
		var target = SkiaSwipeTracker.Settle(_open, speed);
		var presented = target == 1;
		if (VirtualView.FlyoutIsPresented != presented)
			VirtualView.FlyoutIsPresented = presented; // MapFlyoutPresentation animates the rest of the way
		else
			AnimateFlyout(target);
	}

	void OnKeyDown(object? sender, SkiaKeyEventArgs e)
	{
		if (e.Key == "Escape" && !_docked && VirtualView.FlyoutIsPresented)
		{
			e.Handled = true;
			VirtualView.FlyoutIsPresented = false;
		}
		else if (e.Key == "ArrowLeft" && e.Modifiers == SkiaKeyModifiers.Alt && PlatformView.Bar.Leading is { IsVisible: true, Kind: SkiaBarButtonKind.Back })
		{
			e.Handled = true;
			OnLeading(this, EventArgs.Empty);
		}
	}

	void OnLeading(object? sender, EventArgs e)
	{
		if (PlatformView.Bar.Leading.Kind == SkiaBarButtonKind.Menu)
		{
			VirtualView.FlyoutIsPresented = !VirtualView.FlyoutIsPresented;
			return;
		}
		var behavior = _page is null ? null : Shell.GetBackButtonBehavior(_page);
		if (behavior?.Command is { } command)
		{
			if (command.CanExecute(behavior.CommandParameter))
				command.Execute(behavior.CommandParameter);
			return;
		}
		_ = GoBackAsync();
	}

	async Task GoBackAsync()
	{
		try
		{
			await VirtualView.GoToAsync("..");
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("Shell back navigation", ex);
		}
	}

	// ── Observing the shell's structure and chrome ──────────────────────────

	void ObserveSection(ShellSection? section)
	{
		if (_section == section)
			return;
		if (_section is { } old)
		{
			old.PropertyChanged -= OnSectionPropertyChanged;
			((IShellSectionController)old).NavigationRequested -= OnSectionNavigationRequested;
		}
		_section = section;
		if (section is not null)
		{
			section.PropertyChanged += OnSectionPropertyChanged;
			((IShellSectionController)section).NavigationRequested += OnSectionNavigationRequested;
		}
	}

	void ObserveChrome(params BindableObject?[] sources)
	{
		foreach (var source in _chrome)
			source.PropertyChanged -= OnChromePropertyChanged;
		_chrome.Clear();
		foreach (var source in sources.Where(s => s is not null))
		{
			source!.PropertyChanged += OnChromePropertyChanged;
			_chrome.Add(source);
		}
	}

	void OnChromePropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is "Title" or "TitleView" or "NavBarIsVisible" or "TabBarIsVisible" or "BackButtonBehavior" or "BackgroundColor" or "ForegroundColor" or "TitleColor" or "Icon" or "FlyoutIcon")
			UpdateChrome();
		// An app that switches between tabs and a sidebar as the window resizes sets TabBarIsVisible on the page on screen.
		if (e.PropertyName is "TabBarIsVisible")
			UpdateTabBarVisibility();
	}

	void UpdateTabBarVisibility()
	{
		var bottom = PlatformView.BottomTabs;
		var visible = (bool)Effective(_page, Shell.TabBarIsVisibleProperty) && _sections.Count > 1;
		if (bottom.IsVisible == visible)
			return;
		bottom.IsVisible = visible;
		PlatformView.InvalidateLayout();
	}

	void ObserveTabs(IEnumerable<BaseShellItem> items)
	{
		foreach (var item in _tabItems)
			item.PropertyChanged -= OnTabItemPropertyChanged;
		_tabItems.Clear();
		foreach (var item in items)
		{
			item.PropertyChanged += OnTabItemPropertyChanged;
			_tabItems.Add(item);
		}
	}

	void OnTabItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (sender is not BaseShellItem item)
			return;
		if (e.PropertyName is nameof(BaseShellItem.BadgeText) or nameof(BaseShellItem.BadgeColor) or nameof(BaseShellItem.BadgeTextColor))
		{
			var bottom = _sections.ToList().IndexOf(item as ShellSection ?? null!);
			if (bottom >= 0)
				PlatformView.BottomTabs.SetBadge(bottom, item.BadgeText, item.BadgeColor, item.BadgeTextColor);
			var top = _contents.ToList().IndexOf(item as ShellContent ?? null!);
			if (top >= 0)
				PlatformView.TopTabs.SetBadge(top, item.BadgeText, item.BadgeColor, item.BadgeTextColor);
		}
		else if (e.PropertyName is "Title" or "Icon" or "IsEnabled" or "IsVisible")
		{
			BuildTabs();
			BuildFlyoutItems();
		}
	}

	// ── Refresh ─────────────────────────────────────────────────────────────

	void Refresh()
	{
		if (VirtualView is not { } shell || MauiContext is null)
			return;
		var item = shell.CurrentItem;
		var section = item?.CurrentItem;
		var sameSection = _section == section;
		ObserveSection(section);

		var page = section is null ? null
			: section.Stack.Count > 1 ? section.Stack[^1]
			: (section.CurrentItem as IShellContentController)?.GetOrCreateContent();

		var depth = section?.Stack.Count ?? 0;
		if (page != _page)
		{
			// Within a section the stack pushes or pops; a tab or flyout item switch fades.
			var transition = !sameSection || depth == _depth ? SkiaPageTransition.Fade
				: !_navigationAnimated ? SkiaPageTransition.None
				: depth > _depth ? SkiaPageTransition.Push : SkiaPageTransition.Pop;
			_page = page;
			_pageNode = page is null ? null : ToPlatform(page);
			PlatformView.PageHost.Present(_pageNode, transition);
			_navigationAnimated = true;
		}
		_depth = depth;

		ObserveChrome(page, section?.CurrentItem, section, item);
		UpdateChrome();
		BuildTabs();
		BuildFlyoutItems();
		PlatformView.InvalidateLayout();
	}

	/// <summary>Shell attached properties apply from the nearest element that sets them: the page, its ShellContent/Section/Item, then the Shell.</summary>
	object Effective(Element? element, BindableProperty property)
	{
		for (var e = element; e is not null; e = e.Parent)
		{
			if (e.IsSet(property))
				return e.GetValue(property);
			if (e is Shell)
				break;
		}
		return VirtualView.IsSet(property) ? VirtualView.GetValue(property) : property.DefaultValue;
	}

	void UpdateChrome()
	{
		var shell = VirtualView;
		var page = _page;
		var section = shell.CurrentItem?.CurrentItem;
		var bar = PlatformView.Bar;
		Element source = (Element?)page ?? shell;

		bar.IsVisible = (bool)Effective(page, Shell.NavBarIsVisibleProperty);
		bar.SetTitle(page?.Title ?? section?.Title);
		bar.SetTitleView(page is null ? null : Shell.GetTitleView(page), MauiContext);
		var behavior = page is null ? null : Shell.GetBackButtonBehavior(page);
		var canGoBack = section is { Stack.Count: > 1 };
		var showBack = canGoBack && behavior?.IsVisible != false;
		var showMenu = !showBack && shell.FlyoutBehavior == FlyoutBehavior.Flyout;
		bar.Leading.IsVisible = showBack || showMenu;
		bar.Leading.Kind = showBack ? SkiaBarButtonKind.Back : SkiaBarButtonKind.Menu;
		bar.Leading.FlyoutOpen = () => shell.FlyoutIsPresented;
		bar.Leading.IsEnabled = behavior?.IsEnabled != false;
		bar.SetToolbarItems(page?.ToolbarItems ?? []);
		bar.BarBackgroundColor = Shell.GetBackgroundColor(source) ?? Shell.GetBackgroundColor(shell);
		bar.BarTextColor = Shell.GetTitleColor(source) ?? Shell.GetForegroundColor(source) ?? Shell.GetTitleColor(shell);
		bar.Invalidate();
		PlatformView.InvalidateLayout();
	}

	void BuildTabs()
	{
		var shell = VirtualView;
		var item = shell.CurrentItem;
		var section = item?.CurrentItem;
		_sections = item is null ? [] : ((IShellItemController)item).GetItems();
		_contents = section is null ? [] : ((IShellSectionController)section).GetItems();
		var tabBarVisible = (bool)Effective(_page, Shell.TabBarIsVisibleProperty);

		var bottom = PlatformView.BottomTabs;
		bottom.IsVisible = tabBarVisible && _sections.Count > 1;
		bottom.SetTabs(_sections.Select(s => new SkiaTab { Title = s.Title ?? "", AutomationId = s.AutomationId, IsEnabled = s.IsEnabled, Badge = s.BadgeText, BadgeColor = s.BadgeColor, BadgeTextColor = s.BadgeTextColor }));
		bottom.SelectedIndex = section is null ? -1 : _sections.ToList().IndexOf(section);
		var icons = Enumerable.Range(0, _sections.Count)
			.Where(i => _sections[i].Icon is not null)
			.Select(i => (Index: i, Source: _sections[i].Icon))
			.ToList();
		ObserveTabIcons(bottom, icons);
		foreach (var (index, icon) in icons.Where(i => !i.Source.IsEmpty))
			_ = LoadTabIconAsync(bottom, index, icon);

		var top = PlatformView.TopTabs;
		top.IsVisible = _contents.Count > 1;
		top.FillWidth = _contents.Count <= 4;
		top.SetTabs(_contents.Select(c => new SkiaTab { Title = c.Title ?? "", AutomationId = c.AutomationId, IsEnabled = c.IsEnabled, Badge = c.BadgeText, BadgeColor = c.BadgeColor, BadgeTextColor = c.BadgeTextColor }));
		top.SelectedIndex = section?.CurrentItem is { } content ? _contents.ToList().IndexOf(content) : -1;

		Element source = (Element?)_page ?? shell;
		bottom.BarBackgroundColor = Shell.GetTabBarBackgroundColor(source);
		bottom.UnselectedColor = Shell.GetTabBarUnselectedColor(source);
		bottom.SelectedColor = Shell.GetTabBarTitleColor(source) ?? Shell.GetTabBarForegroundColor(source);
		ObserveTabs(_sections.Cast<BaseShellItem>().Concat(_contents));
	}

	async Task LoadTabIconAsync(SkiaTabBar bar, int index, ImageSource source)
	{
		var loads = _tabIconLoads;
		var load = ++loads[index];
		var (image, _) = await SkiaImages.LoadAsync(source);
		// The tabs were built again, or a later load of this tab's icon started meanwhile.
		if (!ReferenceEquals(loads, _tabIconLoads) || load != loads[index])
			return;
		bar.SetIcon(index, image);
	}

	// A tab's icon is loaded once, so the tab watches its ImageSource and loads it again when the source changes, as a
	// drawn flyout row does (ObserveFlyoutIcons). The tabs stop watching when they are built again and when the handler
	// disconnects. _tabIconLoads counts each tab's loads; a new array per build drops the loads of the tabs before.
	readonly List<(ImageSource Source, PropertyChangedEventHandler Handler)> _tabIconSources = new();
	int[] _tabIconLoads = [];

	void ObserveTabIcons(SkiaTabBar? bar, IReadOnlyList<(int Index, ImageSource Source)> icons)
	{
		foreach (var (source, handler) in _tabIconSources)
			source.PropertyChanged -= handler;
		_tabIconSources.Clear();
		_tabIconLoads = new int[icons.Count == 0 ? 0 : icons.Max(i => i.Index) + 1];
		if (bar is null)
			return;
		foreach (var (index, source) in icons)
		{
			PropertyChangedEventHandler handler = (_, e) => OnTabIconChanged(bar, index, source, e.PropertyName);
			source.PropertyChanged += handler;
			_tabIconSources.Add((source, handler));
		}
	}

	void OnTabIconChanged(SkiaTabBar bar, int index, ImageSource source, string? property)
	{
		// The element's own properties are not part of the image.
		if (property is nameof(Element.Parent) or nameof(BindableObject.BindingContext))
			return;
		if (!source.IsEmpty)
		{
			_ = LoadTabIconAsync(bar, index, source);
			return;
		}
		_tabIconLoads[index]++;
		bar.SetIcon(index, null);
	}

	// Tab taps propose the change to the Shell first, as the native renderers do: that raises Shell.Navigating, which
	// can cancel it or defer it (an async "leave this page?" check).
	void OnBottomTab(object? sender, int index)
	{
		var item = VirtualView.CurrentItem;
		if (item is null || index < 0 || index >= _sections.Count)
			return;
		var section = _sections[index];
		if (item.CurrentItem != section)
			((IShellItemController)item).ProposeSection(section);
	}

	void OnTopTab(object? sender, int index)
	{
		var item = VirtualView.CurrentItem;
		var section = item?.CurrentItem;
		if (item is null || section is null || index < 0 || index >= _contents.Count)
			return;
		var content = _contents[index];
		if (section.CurrentItem != content &&
			Controller.ProposeNavigation(ShellNavigationSource.ShellContentChanged, item, section, content, section.Stack, true))
			section.CurrentItem = content;
	}

	// ── Flyout ──────────────────────────────────────────────────────────────

	void BuildFlyoutItems()
	{
		if (_flyoutContent.View is not null)
		{
			ObserveFlyoutIcons([]);
			return;
		}
		var shell = VirtualView;
		var rows = new List<SkiaShellFlyoutList.Row>();
		var styled = AppStyleClasses();
		var first = true;
		foreach (var group in Controller.GenerateFlyoutGrouping())
		{
			if (!first)
				rows.Add(new SkiaShellFlyoutList.Row(shell, "", true, false));
			first = false;
			foreach (var element in group)
			{
				var title = element switch
				{
					BaseShellItem b => b.Title,
					MenuItem m => m.Text,
					_ => element.ToString(),
				};
				var selected = element == shell.CurrentItem || element == shell.CurrentItem?.CurrentItem
					|| element == shell.CurrentItem?.CurrentItem?.CurrentItem;
				var view = FlyoutItemView(element, selected, styled);
				rows.Add(new SkiaShellFlyoutList.Row(element, title ?? "", false, selected) { View = view?.View, Node = view?.Node });
			}
		}
		RemoveStaleFlyoutItemViews(rows);
		PlatformView.Items.SetRows(rows);
		var icons = rows
			.Where(r => !r.IsSeparator && r.View is null)
			.Select(r => (Row: r, Source: r.Element switch
			{
				BaseShellItem b => b.FlyoutIcon ?? b.Icon,
				MenuItem m => m.IconImageSource,
				_ => null,
			}))
			.Where(i => i.Source is not null)
			.Select(i => (i.Row, Source: i.Source!))
			.ToList();
		ObserveFlyoutIcons(icons);
		foreach (var (row, icon) in icons.Where(i => !i.Source.IsEmpty))
			_ = LoadFlyoutIconAsync(row, icon);
	}

	async Task LoadFlyoutIconAsync(SkiaShellFlyoutList.Row row, ImageSource source)
	{
		var load = ++row.IconLoads;
		var (image, _) = await SkiaImages.LoadAsync(source);
		if (load != row.IconLoads)
			return;
		row.Icon = image;
		PlatformView.Items.RowsChanged();
	}

	// A drawn row loads its icon once, so the row watches its ImageSource and loads it again when the source changes
	// (a FontImageSource's Color, Glyph, Size or FontFamily, a FileImageSource's File...), as an Image does. The rows
	// stop watching when they are built again and when the handler disconnects. (A templated row's Image reloads by
	// itself: MAUI raises its Source property when the source changes.)
	readonly List<(ImageSource Source, PropertyChangedEventHandler Handler)> _flyoutIconSources = new();

	void ObserveFlyoutIcons(IReadOnlyList<(SkiaShellFlyoutList.Row Row, ImageSource Source)> icons)
	{
		foreach (var (source, handler) in _flyoutIconSources)
			source.PropertyChanged -= handler;
		_flyoutIconSources.Clear();
		foreach (var (row, source) in icons)
		{
			PropertyChangedEventHandler handler = (_, e) => OnFlyoutIconChanged(row, source, e.PropertyName);
			source.PropertyChanged += handler;
			_flyoutIconSources.Add((source, handler));
		}
	}

	void OnFlyoutIconChanged(SkiaShellFlyoutList.Row row, ImageSource source, string? property)
	{
		// The element's own properties are not part of the image.
		if (property is nameof(Element.Parent) or nameof(BindableObject.BindingContext))
			return;
		if (!source.IsEmpty)
		{
			_ = LoadFlyoutIconAsync(row, source);
			return;
		}
		row.IconLoads++;
		row.Icon = null;
		PlatformView.Items.RowsChanged();
	}

	// ── Flyout item templates ───────────────────────────────────────────────
	// Like native MAUI (Shell.GetFlyoutItemDataTemplate), an item uses its own Shell.ItemTemplate (MenuItemTemplate for
	// a menu item), else the Shell's, else the default. The default is drawn from SkiaTheme.FlyoutItem tokens, unless the
	// app styles the default template's parts (Style Class="FlyoutItemLabelStyle", "FlyoutItemImageStyle",
	// "FlyoutItemLayoutStyle", or the item's own StyleClass): then the row is a real Grid / Image / Label built like
	// MAUI's default template (BaseShellItem.CreateDefaultFlyoutItemCell), so those styles and their visual states apply.

	sealed record FlyoutItemEntry(object Template, View View, SkiaView Node);

	readonly Dictionary<Element, FlyoutItemEntry> _flyoutItemViews = new();

	static readonly string[] FlyoutItemStyleClasses = [FlyoutItem.LabelStyle, FlyoutItem.ImageStyle, FlyoutItem.LayoutStyle];
	const string DefaultLayoutClass = "Default_FlyoutItemLayoutStyle";
	const string DefaultLabelClass = "Default_FlyoutItemLabelStyle";
	const string DefaultImageClass = "Default_FlyoutItemImageStyle";

	DataTemplate? FlyoutItemTemplate(Element element)
	{
		var shell = VirtualView;
		var template = element is IMenuItemController
			? Shell.GetMenuItemTemplate(element) ?? shell.MenuItemTemplate
			: Shell.GetItemTemplate(element) ?? shell.ItemTemplate;
		return template?.SelectDataTemplate(element, shell);
	}

	/// <summary>The classes the app's styles have, from the Shell's and the application's resources (merged ones too).</summary>
	HashSet<string> AppStyleClasses()
	{
		var styles = ResourceStyles(VirtualView.Resources).Concat(ResourceStyles(Application.Current?.Resources));
		return styles.Select(s => s.Class).OfType<string>().ToHashSet();
	}

	static IEnumerable<Style> ResourceStyles(ResourceDictionary? resources)
	{
		if (resources is null)
			return [];
		// A class style is kept in a list of the class's styles; other styles are values themselves.
		var own = resources.Select(pair => pair.Value).SelectMany(value => value switch
		{
			Style style => [style],
			IEnumerable<Style> classStyles => classStyles,
			_ => Enumerable.Empty<Style>(),
		});
		return own.Concat(resources.MergedDictionaries.SelectMany(ResourceStyles));
	}

	static IEnumerable<string> ItemStyleClasses(Element element)
		=> element is NavigableElement { StyleClass: { } classes } ? classes : [];

	(View View, SkiaView Node)? FlyoutItemView(Element element, bool selected, HashSet<string> appClasses)
	{
		var template = FlyoutItemTemplate(element);
		var classes = FlyoutItemStyleClasses.Concat(ItemStyleClasses(element)).ToList();
		object? key = template is not null ? template : classes.Any(appClasses.Contains) ? DefaultItemTemplateKey : null;
		if (key is null || MauiContext is null)
			return null;

		if (!_flyoutItemViews.TryGetValue(element, out var entry) || entry.Template != key)
		{
			if (entry is not null)
				RemoveFlyoutItemView(entry);
			var view = template is not null ? template.CreateContent() as View : CreateDefaultItemView(element, classes);
			if (view is null)
				return null;
			view.BindingContext = element;
			VirtualView.AddLogicalChild(view);
			var node = ToPlatform(view);
			PlatformView.Items.Add(node);
			entry = new FlyoutItemEntry(key, view, node);
			_flyoutItemViews[element] = entry;
		}
		VisualStateManager.GoToState(entry.View, selected ? "Selected" : "Normal");
		return (entry.View, entry.Node);
	}

	static readonly object DefaultItemTemplateKey = new();

	static Color ToColor(SKColor color) => Color.FromRgba(color.Red, color.Green, color.Blue, color.Alpha);

	void RemoveStaleFlyoutItemViews(IReadOnlyList<SkiaShellFlyoutList.Row> rows)
	{
		var kept = rows.Where(r => r.View is not null).Select(r => r.Element).ToHashSet();
		foreach (var stale in _flyoutItemViews.Where(p => !kept.Contains(p.Key)).ToList())
		{
			RemoveFlyoutItemView(stale.Value);
			_flyoutItemViews.Remove(stale.Key);
		}
	}

	void RemoveFlyoutItemView(FlyoutItemEntry entry)
	{
		PlatformView.Items.Remove(entry.Node);
		VirtualView.RemoveLogicalChild(entry.View);
	}

	/// <summary>
	/// MAUI's default flyout item template, built with public API: a Grid (FlyoutItemLayout) with an Image
	/// (FlyoutItemImage) and a Label (FlyoutItemLabel), its default styles as class styles in the grid's resources, the
	/// app's FlyoutItem*Style classes and the item's own StyleClass on all three, and Normal / Selected visual states.
	/// Sizes and fonts come from <see cref="SkiaTheme.FlyoutItem"/> (the platform's native values on Android and iOS).
	/// </summary>
	View CreateDefaultItemView(Element element, List<string> appClasses)
	{
		var style = SkiaTheme.Current.FlyoutItem;
		var light = SkiaTheme.Light.FlyoutItem;
		var dark = SkiaTheme.Dark.FlyoutItem;
		var isMenuItem = element is MenuItem;

		var selectedState = new VisualState { Name = "Selected" };
		selectedState.Setters.Add(new Setter
		{
			Property = VisualElement.BackgroundColorProperty,
			Value = new AppThemeBinding
			{
				Light = ToColor(light.SelectedBackground ?? SkiaTheme.Light.PrimaryContainer),
				Dark = ToColor(dark.SelectedBackground ?? SkiaTheme.Dark.PrimaryContainer),
			},
		});
		var normalState = new VisualState { Name = "Normal" };
		normalState.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Transparent });
		var common = new VisualStateGroup { Name = "CommonStates" };
		common.States.Add(normalState);
		common.States.Add(selectedState);
		var groups = new VisualStateGroupList { common };

		var columns = new ColumnDefinitionCollection
		{
			new ColumnDefinition { Width = style.IconColumnWidth > 0 ? new GridLength(style.IconColumnWidth) : GridLength.Auto },
			new ColumnDefinition { Width = GridLength.Star },
		};
		var gridStyle = new Style(typeof(Grid)) { Class = DefaultLayoutClass };
		gridStyle.Setters.Add(new Setter { Property = VisualStateManager.VisualStateGroupsProperty, Value = groups });
		gridStyle.Setters.Add(new Setter { Property = VisualElement.HeightRequestProperty, Value = style.RowHeight });
		gridStyle.Setters.Add(new Setter { Property = Grid.ColumnDefinitionsProperty, Value = columns });

		var imageStyle = new Style(typeof(Image)) { Class = DefaultImageClass };
		imageStyle.Setters.Add(new Setter { Property = View.VerticalOptionsProperty, Value = LayoutOptions.Center });
		imageStyle.Setters.Add(new Setter { Property = VisualElement.WidthRequestProperty, Value = style.IconSize });
		imageStyle.Setters.Add(new Setter { Property = VisualElement.HeightRequestProperty, Value = style.IconSize });
		if (style.IconColumnWidth <= 0)
			imageStyle.Setters.Add(new Setter { Property = View.MarginProperty, Value = new Thickness(style.LeadingPadding, 0, 0, 0) });
		imageStyle.Setters.Add(new Setter
		{
			Property = Image.SourceProperty,
			Value = isMenuItem ? Binding.Create(static (MenuItem item) => item.IconImageSource) : Binding.Create(static (BaseShellItem item) => item.FlyoutIcon),
		});

		var labelStyle = new Style(typeof(Label)) { Class = DefaultLabelClass };
		labelStyle.Setters.Add(new Setter { Property = Label.VerticalTextAlignmentProperty, Value = TextAlignment.Center });
		labelStyle.Setters.Add(new Setter { Property = Label.FontSizeProperty, Value = style.FontSize });
		labelStyle.Setters.Add(new Setter { Property = View.MarginProperty, Value = new Thickness(style.TextMargin, 0, style.TrailingPadding, 0) });
		labelStyle.Setters.Add(new Setter
		{
			Property = Label.TextProperty,
			Value = isMenuItem ? Binding.Create(static (MenuItem item) => item.Text) : Binding.Create(static (BaseShellItem item) => item.Title),
		});
		if (SkiaFlyoutItemStyle.CurrentLook == SkiaFlyoutItemLook.Android)
			labelStyle.Setters.Add(new Setter { Property = Label.FontFamilyProperty, Value = "sans-serif-medium" });
		else if (style.FontWeight >= 600)
			labelStyle.Setters.Add(new Setter { Property = Label.FontAttributesProperty, Value = FontAttributes.Bold });
		else if (!string.IsNullOrEmpty(style.FontFamily))
			labelStyle.Setters.Add(new Setter { Property = Label.FontFamilyProperty, Value = style.FontFamily });

		var classes = new List<string> { DefaultLabelClass, DefaultImageClass, DefaultLayoutClass };
		classes.AddRange(appClasses);
		var image = new Image { StyleClass = classes };
		var label = new Label { StyleClass = classes };
		var grid = new Grid
		{
			ColumnSpacing = 0,
			RowSpacing = 0,
			Resources = new ResourceDictionary { gridStyle, labelStyle, imageStyle },
			StyleClass = classes,
		};
		grid.Add(image);
		grid.Add(label, 1, 0);
		INameScope names = new NameScope();
		NameScope.SetNameScope(grid, names);
		names.RegisterName("FlyoutItemLayout", grid);
		names.RegisterName("FlyoutItemImage", image);
		names.RegisterName("FlyoutItemLabel", label);
		if (element is BaseShellItem)
			grid.SetBinding(SemanticProperties.DescriptionProperty, static (BaseShellItem i) => i.Title);
		return grid;
	}

	void OnFlyoutItemSelected(object? sender, Element element) => _ = SelectFlyoutItemAsync(element);

	async Task SelectFlyoutItemAsync(Element element)
	{
		// Kept from before the selection: a menu item's command may replace the window's page (leaving this Shell),
		// which disconnects the handler and clears VirtualView.
		var shell = VirtualView;
		try
		{
			if (element is MenuItem menuItem)
				((IMenuItemController)menuItem).Activate();
			else
				await Controller.OnFlyoutItemSelectedAsync(element);
			if (!_docked && shell.Handler == this)
				shell.FlyoutIsPresented = false;
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("Shell flyout navigation", ex);
		}
	}

	public static void MapFlyoutPresentation(ShellHandler handler, Shell shell)
	{
		var behavior = shell.FlyoutBehavior;
		handler._docked = behavior == FlyoutBehavior.Locked;
		var target = handler._docked || (behavior == FlyoutBehavior.Flyout && shell.FlyoutIsPresented) ? 1 : 0;
		handler.PlatformView.Pane.IsOverlay = !handler._docked;
		if (target != handler._open)
			handler.AnimateFlyout(target);
		handler.UpdateChrome();
		handler.PlatformView.InvalidateLayout();
	}

	void AnimateFlyout(double target)
	{
		if (PlatformView.Root is null || _docked || PlatformView.Width <= 0 || SkiaAccessibilitySettings.ReduceMotion)
		{
			_open = target;
			ApplyFlyout();
			return;
		}
		_animationFrom = _open;
		_animationStart = TimeSpan.MinValue;
		var generation = ++_animationGeneration;
		PlatformView.RequestAnimationFrame(Step);

		void Step(TimeSpan now)
		{
			if (generation != _animationGeneration)
				return;
			if (_animationStart == TimeSpan.MinValue)
				_animationStart = now;
			var t = Math.Clamp((now - _animationStart).TotalMilliseconds / 220, 0, 1);
			_open = _animationFrom + (target - _animationFrom) * (1 - Math.Pow(1 - t, 3));
			ApplyFlyout();
			if (t < 1)
				PlatformView.RequestAnimationFrame(Step);
		}
	}

	// Shell.FlyoutWidth when the app sets it, else the platform default (SkiaTheme.FlyoutItem: 336 at most on Android,
	// 80% of the shorter side on an iPhone, 320 on an iPad, 300 on desktop and web).
	double PaneWidth(double available) => VirtualView.FlyoutWidth > 0
		? Math.Min(VirtualView.FlyoutWidth, available * 0.85)
		: Math.Min(SkiaTheme.Current.FlyoutItem.DefaultPaneWidth(new Size(available, PlatformView.Height)), available);

	void ApplyFlyout()
	{
		var node = PlatformView;
		var width = PaneWidth(node.Width);
		var rtl = node.IsRightToLeft;
		var hidden = (1 - _open) * width;
		node.Pane.Frame = new Rect(rtl ? node.Width - width + hidden : -hidden, 0, width, node.Height);
		node.Pane.IsVisible = _open > 0 && VirtualView.FlyoutBehavior != FlyoutBehavior.Disabled;
		node.Scrim.Frame = new Rect(0, 0, node.Width, node.Height);
		node.Scrim.Amount = _docked ? 0 : _open;
	}

	public static void MapFlyoutBackground(ShellHandler handler, Shell shell)
	{
		handler.PlatformView.Pane.Background = shell.FlyoutBackground is { } brush && !brush.IsEmpty
			? brush
			: shell.FlyoutBackgroundColor is { } color ? new SolidPaint(color) : null;
	}

	public static void MapFlyoutChrome(ShellHandler handler, Shell shell)
	{
		var controller = (IShellController)shell;
		handler._header = handler.Replace(handler._header, controller.FlyoutHeader);
		handler._footer = handler.Replace(handler._footer, controller.FlyoutFooter);
		handler._flyoutContent = handler.Replace(handler._flyoutContent, controller.FlyoutContent);
		handler.PlatformView.Items.IsVisible = handler._flyoutContent.View is null;
		handler.BuildFlyoutItems();
		handler.PlatformView.InvalidateLayout();
	}

	(View?, SkiaView?) Replace((View? View, SkiaView? Node) current, View? view)
	{
		if (current.View == view)
			return current;
		if (current.Node is not null)
			PlatformView.Pane.Remove(current.Node);
		var node = view is null || MauiContext is null ? null : ToPlatform(view);
		if (node is not null)
			PlatformView.Pane.Add(node);
		return (view, node);
	}

	// ── Layout ──────────────────────────────────────────────────────────────

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		var node = PlatformView;
		var paneWidth = PaneWidth(frame.Width);
		var rtl = node.IsRightToLeft;
		var mainX = _docked && !rtl ? paneWidth : 0;
		var mainWidth = Math.Max(0, frame.Width - (_docked ? paneWidth : 0));
		node.Main.Frame = new Rect(mainX, 0, mainWidth, frame.Height);
		if (_docked)
			_open = 1;
		ApplyFlyout();
		ArrangeFlyout(paneWidth, frame.Height);

		// The bars run under the system's (status bar, home indicator / navigation bar), their content clear of them.
		var y = 0.0;
		if (node.Bar.IsVisible)
		{
			var safe = SkiaSafeArea.BarInsets(node.Main, new Rect(0, 0, mainWidth, SkiaNavigationBar.DefaultHeight));
			node.Bar.SafeInsets = new Thickness(safe.Left, safe.Top, safe.Right, 0);
			node.Bar.Frame = new Rect(0, 0, mainWidth, SkiaNavigationBar.DefaultHeight + safe.Top);
			node.Bar.LayoutBar(mainWidth);
			y += node.Bar.Height;
		}
		if (node.TopTabs.IsVisible)
		{
			var safe = SkiaSafeArea.BarInsets(node.Main, new Rect(0, y, mainWidth, node.TopTabs.PreferredHeight));
			node.TopTabs.SafeInsets = new Thickness(safe.Left, safe.Top, safe.Right, 0);
			node.TopTabs.Frame = new Rect(0, y, mainWidth, node.TopTabs.PreferredHeight + safe.Top);
			y += node.TopTabs.Height;
		}
		var bottom = 0.0;
		if (node.BottomTabs.IsVisible)
		{
			var preferred = node.BottomTabs.PreferredHeight;
			var safe = SkiaSafeArea.BarInsets(node.Main, new Rect(0, frame.Height - preferred, mainWidth, preferred));
			node.BottomTabs.SafeInsets = new Thickness(safe.Left, 0, safe.Right, safe.Bottom);
			bottom = preferred + safe.Bottom;
			node.BottomTabs.Frame = new Rect(0, frame.Height - bottom, mainWidth, bottom);
		}

		var contentHeight = Math.Max(0, frame.Height - y - bottom);
		node.PageHost.Frame = new Rect(0, y, mainWidth, contentHeight);
		if (_page is IView page)
		{
			page.Measure(mainWidth, contentHeight);
			page.Arrange(new Rect(0, 0, mainWidth, contentHeight));
		}
	}

	void ArrangeFlyout(double width, double height)
	{
		// The drawn item list stays clear of the status bar and home indicator (a header or footer, MAUI views, pad
		// themselves as their SafeAreaEdges ask). Measured where the open pane sits.
		var open = new Rect(PlatformView.IsRightToLeft ? PlatformView.Width - width : 0, 0, width, height);
		var safe = SkiaSafeArea.BarInsets(PlatformView, open);
		var top = safe.Top;
		if (_header.View is IView header)
		{
			var size = header.Measure(width, double.PositiveInfinity);
			header.Arrange(new Rect(0, 0, width, size.Height));
			top = size.Height;
		}
		var bottom = height - safe.Bottom;
		if (_footer.View is IView footer)
		{
			var size = footer.Measure(width, double.PositiveInfinity);
			bottom = height - size.Height;
			footer.Arrange(new Rect(0, bottom, width, size.Height));
		}
		var middle = new Rect(safe.Left, top, Math.Max(0, width - safe.HorizontalThickness), Math.Max(0, bottom - top));
		if (_flyoutContent.View is IView content)
		{
			content.Measure(middle.Width, middle.Height);
			content.Arrange(middle);
		}
		else
		{
			PlatformView.Items.Frame = middle;
			PlatformView.Items.ArrangeTemplatedRows();
		}
	}
}
