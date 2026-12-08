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
	public SkiaView PageHost { get; } = new() { ClipsToBounds = true };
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

/// <summary>Shell's flyout items: a row per item or menu item (icon and title), in groups divided by separators.</summary>
public class SkiaShellFlyoutList : SkiaScrollView
{
	public sealed record Row(Element Element, string Title, bool IsSeparator, bool IsSelected)
	{
		public SKImage? Icon { get; set; }
	}

	const double RowHeight = 44;
	const double SeparatorHeight = 13;
	IReadOnlyList<Row> _rows = [];
	readonly List<TextLayout?> _layouts = new();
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

	IEnumerable<int> ItemRows => Enumerable.Range(0, _rows.Count).Where(i => !_rows[i].IsSeparator);

	protected internal override SkiaSemanticCollection? SemanticCollection
	{
		get
		{
			var count = ItemRows.Count();
			return new SkiaSemanticCollection(count, count, 1, SkiaSemanticSelectionMode.Single);
		}
	}

	protected internal override void AddVirtualSemantics(List<SkiaVirtualSemantic> items)
	{
		var origin = ToRoot(Point.Zero);
		var viewport = BoundsInRoot();
		var rows = ItemRows.ToList();
		var y = 8 - ScrollOffset.Y;
		var tops = new List<double>();
		foreach (var row in _rows)
		{
			tops.Add(y);
			y += row.IsSeparator ? SeparatorHeight : RowHeight;
		}
		items.AddRange(rows
			.Select((i, position) => (Index: i, Position: position, Rect: new Rect(origin.X, origin.Y + tops[i], Width, RowHeight).Intersect(viewport)))
			.Where(x => x.Rect.Height > 1)
			.Select(x => new SkiaVirtualSemantic(SkiaSemanticRole.ListItem, _rows[x.Index].Title, x.Rect, _rows[x.Index].IsSelected)
			{
				CollectionItem = new SkiaSemanticCollectionItem(x.Position, rows.Count),
			}));
	}

	public void SetRows(IReadOnlyList<Row> rows)
	{
		_rows = rows;
		_layouts.Clear();
		_layouts.AddRange(rows.Select(r => r.IsSeparator ? null : new TextLayout(r.Title, new TextStyle { FontSize = 14, FontWeight = r.IsSelected ? 600 : 400, Color = SKColors.Black }, new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation })));
		Invalidate();
	}

	public override Size ContentSize => new(Width, _rows.Sum(r => r.IsSeparator ? SeparatorHeight : RowHeight) + 16);

	(int Index, Rect Bounds) RowAt(Point p)
	{
		var y = 8 - ScrollOffset.Y;
		for (var i = 0; i < _rows.Count; i++)
		{
			var h = _rows[i].IsSeparator ? SeparatorHeight : RowHeight;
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
		var y = 8 - ScrollOffset.Y;
		using var paint = new SKPaint { IsAntialias = true };
		var save = canvas.Save();
		canvas.ClipRect(Bounds.ToSKRect());
		for (var i = 0; i < _rows.Count; i++)
		{
			var row = _rows[i];
			if (row.IsSeparator)
			{
				paint.Color = theme.Outline;
				canvas.DrawRect(16, (float)(y + SeparatorHeight / 2), (float)Width - 32, 1, paint);
				y += SeparatorHeight;
			}
			else
			{
				var rect = new Rect(8, y + 2, Width - 16, RowHeight - 4);
				if (row.IsSelected || i == _hover)
				{
					paint.Color = row.IsSelected ? theme.PrimaryContainer : theme.OnSurface.WithOpacity(0.05);
					using var highlight = SkiaPaints.RoundRect(rect, 22);
					canvas.DrawRoundRect(highlight, paint);
				}
				var color = row.IsSelected ? theme.Primary : theme.OnSurface;
				var x = rect.X + 16;
				if (row.Icon is { } icon)
				{
					using var tint = new SKPaint { IsAntialias = true, ColorFilter = SKColorFilter.CreateBlendMode(color, SKBlendMode.SrcIn) };
					var iconRect = SkiaImages.AspectRect(Aspect.AspectFit, new Size(icon.Width, icon.Height), new Rect(x, rect.Center.Y - 11, 22, 22));
					canvas.DrawImage(icon, iconRect.ToSKRect(), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), tint);
					x += 34;
				}
				if (_layouts[i] is { } layout)
				{
					using var layer = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode(color, SKBlendMode.SrcIn) };
					var textBounds = new SKRect((float)x, (float)rect.Y, (float)(rect.Right - 12), (float)rect.Bottom);
					canvas.SaveLayer(textBounds, layer);
					layout.Draw(canvas, (float)x, (float)(rect.Center.Y - layout.Size.Height / 2), (float)(rect.Right - 12 - x));
					canvas.Restore();
				}
				y += RowHeight;
			}
		}
		canvas.RestoreToCount(save);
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
	const double DefaultFlyoutWidth = 300;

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
		};

	public ShellHandler() : base(Mapper)
	{
	}

	IShellController Controller => (IShellController)VirtualView;

	Page? _page;
	SkiaView? _pageNode;
	ShellSection? _section;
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
		ObserveChrome();
		ObserveTabs([]);
		base.DisconnectHandler(platformView);
	}

	void OnNavigated(object? sender, ShellNavigatedEventArgs e) => Refresh();

	void OnStructureChanged(object? sender, EventArgs e) => Refresh();

	void OnSectionNavigationRequested(object? sender, NavigationRequestedEventArgs e) => Refresh();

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
		ObserveSection(section);

		var page = section is null ? null
			: section.Stack.Count > 1 ? section.Stack[^1]
			: (section.CurrentItem as IShellContentController)?.GetOrCreateContent();

		if (page != _page)
		{
			if (_pageNode is not null)
				PlatformView.PageHost.Remove(_pageNode);
			var animate = _page is not null;
			_page = page;
			_pageNode = page is null ? null : ToPlatform(page);
			if (_pageNode is not null)
				PlatformView.PageHost.Add(_pageNode);
			if (animate && _pageNode is not null)
				SkiaTransitions.FadeIn(PlatformView.PageHost, 120);
		}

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
		for (var i = 0; i < _sections.Count; i++)
		{
			if (_sections[i].Icon is { IsEmpty: false } icon)
				_ = LoadTabIconAsync(bottom, i, icon);
		}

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

	static async Task LoadTabIconAsync(SkiaTabBar bar, int index, ImageSource source)
	{
		var (image, _) = await SkiaImages.LoadAsync(source);
		bar.SetIcon(index, image);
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
			return;
		var shell = VirtualView;
		var rows = new List<SkiaShellFlyoutList.Row>();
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
				rows.Add(new SkiaShellFlyoutList.Row(element, title ?? "", false, selected));
			}
		}
		PlatformView.Items.SetRows(rows);
		foreach (var row in rows.Where(r => !r.IsSeparator))
		{
			var icon = row.Element switch
			{
				BaseShellItem b => b.FlyoutIcon ?? b.Icon,
				MenuItem m => m.IconImageSource,
				_ => null,
			};
			if (icon is { IsEmpty: false })
				_ = LoadFlyoutIconAsync(row, icon);
		}
	}

	async Task LoadFlyoutIconAsync(SkiaShellFlyoutList.Row row, ImageSource source)
	{
		var (image, _) = await SkiaImages.LoadAsync(source);
		row.Icon = image;
		PlatformView.Items.Invalidate();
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

	double PaneWidth(double available) => Math.Min(VirtualView.FlyoutWidth > 0 ? VirtualView.FlyoutWidth : DefaultFlyoutWidth, available * 0.85);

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

		var y = 0.0;
		if (node.Bar.IsVisible)
		{
			node.Bar.Frame = new Rect(0, 0, mainWidth, SkiaNavigationBar.DefaultHeight);
			node.Bar.LayoutBar(mainWidth);
			y += SkiaNavigationBar.DefaultHeight;
		}
		if (node.TopTabs.IsVisible)
		{
			node.TopTabs.Frame = new Rect(0, y, mainWidth, node.TopTabs.PreferredHeight);
			y += node.TopTabs.PreferredHeight;
		}
		var bottom = node.BottomTabs.IsVisible ? node.BottomTabs.PreferredHeight : 0;
		if (node.BottomTabs.IsVisible)
			node.BottomTabs.Frame = new Rect(0, frame.Height - bottom, mainWidth, bottom);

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
		var top = 0.0;
		if (_header.View is IView header)
		{
			var size = header.Measure(width, double.PositiveInfinity);
			header.Arrange(new Rect(0, 0, width, size.Height));
			top = size.Height;
		}
		var bottom = height;
		if (_footer.View is IView footer)
		{
			var size = footer.Measure(width, double.PositiveInfinity);
			bottom = height - size.Height;
			footer.Arrange(new Rect(0, bottom, width, size.Height));
		}
		var middle = new Rect(0, top, width, Math.Max(0, bottom - top));
		if (_flyoutContent.View is IView content)
		{
			content.Measure(middle.Width, middle.Height);
			content.Arrange(middle);
		}
		else
		{
			PlatformView.Items.Frame = middle;
		}
	}
}
