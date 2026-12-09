using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>TabbedPage's node: the tab bar and the current page.</summary>
public class ImpellerTabbedView : ImpellerView
{
	public ImpellerTabbedView()
	{
		Add(PageHost);
		Add(TabBar);
	}

	public ImpellerView PageHost { get; } = new() { ClipsToBounds = true };

	public ImpellerTabBar TabBar { get; } = new();
}

/// <summary>
/// TabbedPage: a tab per child page, on top on wide windows and along the bottom on narrow ones (as on phones), with
/// each page's title and icon. Only the current page is attached; the others keep their handlers.
/// </summary>
public class TabbedPageHandler : ImpellerViewHandler<IView, ImpellerTabbedView>
{
	/// <summary>Window width below which tabs move to the bottom.</summary>
	public static double BottomTabsThreshold { get; set; } = 700;

	public static IPropertyMapper<IView, TabbedPageHandler> Mapper =
		new PropertyMapper<IView, TabbedPageHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(TabbedPage.CurrentPage)] = (h, _) => h.ShowCurrent(),
			[nameof(TabbedPage.BarBackgroundColor)] = MapBarAppearance,
			[nameof(TabbedPage.BarBackground)] = MapBarAppearance,
			[nameof(TabbedPage.BarTextColor)] = MapBarAppearance,
			[nameof(TabbedPage.SelectedTabColor)] = MapBarAppearance,
			[nameof(TabbedPage.UnselectedTabColor)] = MapBarAppearance,
		};

	public TabbedPageHandler() : base(Mapper)
	{
	}

	TabbedPage Tabbed => (TabbedPage)VirtualView;

	Page? _current;
	ImpellerView? _currentNode;
	readonly List<Page> _watched = new();

	protected override ImpellerTabbedView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerTabbedView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.TabBar.TabSelected += OnTabSelected;
		((INotifyCollectionChanged)Tabbed.Children).CollectionChanged += OnChildrenChanged;
		RebuildTabs();
		ShowCurrent();
	}

	protected override void DisconnectHandler(ImpellerTabbedView platformView)
	{
		platformView.TabBar.TabSelected -= OnTabSelected;
		((INotifyCollectionChanged)Tabbed.Children).CollectionChanged -= OnChildrenChanged;
		Unwatch();
		base.DisconnectHandler(platformView);
	}

	void OnTabSelected(object? sender, int index)
	{
		if (index >= 0 && index < Tabbed.Children.Count)
			Tabbed.CurrentPage = Tabbed.Children[index];
	}

	void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		RebuildTabs();
		ShowCurrent();
	}

	void Unwatch()
	{
		foreach (var page in _watched)
			page.PropertyChanged -= OnChildPropertyChanged;
		_watched.Clear();
	}

	void OnChildPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == Page.TitleProperty.PropertyName || e.PropertyName == Page.IconImageSourceProperty.PropertyName || e.PropertyName == VisualElement.IsEnabledProperty.PropertyName)
			RebuildTabs();
	}

	void RebuildTabs()
	{
		Unwatch();
		var pages = Tabbed.Children.ToList();
		var tabs = pages.Select(p => new ImpellerTab { Title = p.Title ?? "", AutomationId = p.AutomationId, IsEnabled = p.IsEnabled }).ToList();
		PlatformView.TabBar.SetTabs(tabs);
		for (var i = 0; i < pages.Count; i++)
		{
			var page = pages[i];
			page.PropertyChanged += OnChildPropertyChanged;
			_watched.Add(page);
			if (page.IconImageSource is { IsEmpty: false } icon)
				_ = LoadIconAsync(i, icon);
		}
		PlatformView.TabBar.SelectedIndex = pages.IndexOf(Tabbed.CurrentPage);
	}

	async Task LoadIconAsync(int index, ImageSource source)
	{
		var (image, _) = await ImpellerImages.LoadAsync(source);
		PlatformView.TabBar.SetIcon(index, image);
	}

	void ShowCurrent()
	{
		var page = Tabbed.CurrentPage;
		if (page == _current)
			return;
		if (_currentNode is not null)
			PlatformView.PageHost.Remove(_currentNode);
		var animate = _current is not null;
		_current = page;
		_currentNode = page is null || MauiContext is null ? null : ToPlatform(page);
		if (_currentNode is not null)
			PlatformView.PageHost.Add(_currentNode);
		if (animate && _currentNode is not null)
			ImpellerTransitions.FadeIn(PlatformView.PageHost);
		PlatformView.TabBar.SelectedIndex = Tabbed.Children.IndexOf(page!);
		PlatformView.InvalidateLayout();
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		var bar = PlatformView.TabBar;
		bar.Placement = frame.Width < BottomTabsThreshold ? ImpellerTabBarPlacement.Bottom : ImpellerTabBarPlacement.Top;
		bar.FillWidth = bar.Placement == ImpellerTabBarPlacement.Bottom || Tabbed.Children.Count <= 5;
		var bottom = bar.Placement == ImpellerTabBarPlacement.Bottom;
		// The bar runs under the home indicator / navigation bar (or the status bar, on top), its tabs clear of it.
		var safe = ImpellerSafeArea.BarInsets(PlatformView, new Rect(0, bottom ? frame.Height - bar.PreferredHeight : 0, frame.Width, bar.PreferredHeight));
		bar.SafeInsets = bottom ? new Thickness(safe.Left, 0, safe.Right, safe.Bottom) : new Thickness(safe.Left, safe.Top, safe.Right, 0);
		var barHeight = bar.PreferredHeight + (bottom ? safe.Bottom : safe.Top);
		bar.Frame = new Rect(0, bottom ? frame.Height - barHeight : 0, frame.Width, barHeight);
		var content = new Rect(0, bottom ? 0 : barHeight, frame.Width, Math.Max(0, frame.Height - barHeight));
		PlatformView.PageHost.Frame = content;
		if (_current is IView page)
		{
			page.Measure(content.Width, content.Height);
			page.Arrange(new Rect(0, 0, content.Width, content.Height));
		}
	}

	static void MapBarAppearance(TabbedPageHandler handler, IView view)
	{
		if (view is not TabbedPage tabbed)
			return;
		var bar = handler.PlatformView.TabBar;
		bar.BarBackground = tabbed.BarBackground is SolidColorBrush ? null : tabbed.BarBackground;
		bar.BarBackgroundColor = (tabbed.BarBackground as SolidColorBrush)?.Color ?? tabbed.BarBackgroundColor;
		bar.SelectedColor = tabbed.SelectedTabColor ?? tabbed.BarTextColor;
		bar.UnselectedColor = tabbed.UnselectedTabColor;
		bar.Invalidate();
	}
}
