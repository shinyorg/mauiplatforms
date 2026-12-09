using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>NavigationPage's node: a navigation bar over the top page of the stack.</summary>
public class ImpellerNavigationView : ImpellerView
{
	public ImpellerNavigationView()
	{
		Add(PageHost);
		Add(Bar);
	}

	/// <summary>Holds the current page; it slides in on a push.</summary>
	public ImpellerView PageHost { get; } = new() { ClipsToBounds = true };

	public ImpellerNavigationBar Bar { get; } = new();

	public bool IsBarVisible { get; set; } = true;
}

/// <summary>
/// NavigationPage: a drawn navigation bar (back or menu button, title or TitleView, toolbar items) over the top page
/// of the stack. Pages below the top keep their handlers, so going back is instant.
/// </summary>
public class NavigationPageHandler : ImpellerViewHandler<IStackNavigationView, ImpellerNavigationView>
{
	public static IPropertyMapper<IStackNavigationView, NavigationPageHandler> Mapper =
		new PropertyMapper<IStackNavigationView, NavigationPageHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(NavigationPage.BarBackgroundColor)] = MapBarAppearance,
			[nameof(NavigationPage.BarBackground)] = MapBarAppearance,
			[nameof(NavigationPage.BarTextColor)] = MapBarAppearance,
		};

	public static CommandMapper<IStackNavigationView, NavigationPageHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(IStackNavigation.RequestNavigation)] = MapRequestNavigation,
	};

	public NavigationPageHandler() : base(Mapper, CommandMapper)
	{
	}

	IView? _current;
	ImpellerView? _currentNode;
	int _depth;
	Page? _watched;

	protected override ImpellerNavigationView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerNavigationView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Bar.Leading.Clicked += OnLeading;
		platformView.KeyDown += OnKeyDown;
	}

	protected override void DisconnectHandler(ImpellerNavigationView platformView)
	{
		platformView.Bar.Leading.Clicked -= OnLeading;
		platformView.KeyDown -= OnKeyDown;
		Watch(null);
		base.DisconnectHandler(platformView);
	}

	/// <summary>The FlyoutPage whose detail this navigation page is, if any.</summary>
	FlyoutPage? FlyoutParent
	{
		get
		{
			for (var e = (VirtualView as Element)?.Parent; e is not null; e = e.Parent)
			{
				if (e is FlyoutPage flyout)
					return flyout;
			}
			return null;
		}
	}

	void OnLeading(object? sender, EventArgs e)
	{
		if (PlatformView.Bar.Leading.Kind == ImpellerBarButtonKind.Menu)
		{
			if (FlyoutParent is { } flyout && ((IFlyoutPageController)flyout).CanChangeIsPresented)
				flyout.IsPresented = !flyout.IsPresented;
			return;
		}
		if (VirtualView is NavigationPage { Navigation.NavigationStack.Count: > 1 } page)
			_ = page.PopAsync();
	}

	// Alt+← goes back, as in a browser.
	void OnKeyDown(object? sender, ImpellerKeyEventArgs e)
	{
		if (e.Key == "ArrowLeft" && e.Modifiers == ImpellerKeyModifiers.Alt && PlatformView.Bar.Leading.Kind == ImpellerBarButtonKind.Back && PlatformView.Bar.Leading.IsVisible)
		{
			e.Handled = true;
			OnLeading(this, EventArgs.Empty);
		}
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		var node = PlatformView;
		// The bar runs under the status bar (its background fills the band, its content sits below it), as UIKit's
		// and Material's bars do; the page under it is then clear of the band.
		var safe = ImpellerSafeArea.BarInsets(node, new Rect(0, 0, frame.Width, ImpellerNavigationBar.DefaultHeight));
		var barHeight = ImpellerNavigationBar.DefaultHeight + safe.Top;
		var top = node.IsBarVisible ? barHeight : 0;
		node.Bar.IsVisible = node.IsBarVisible;
		node.Bar.SafeInsets = new Thickness(safe.Left, safe.Top, safe.Right, 0);
		node.Bar.Frame = new Rect(0, 0, frame.Width, barHeight);
		node.Bar.LayoutBar(frame.Width);

		var content = new Rect(0, top, frame.Width, Math.Max(0, frame.Height - top));
		node.PageHost.Frame = content;
		if (_current is { } page)
		{
			page.Measure(content.Width, content.Height);
			page.Arrange(new Rect(0, 0, content.Width, content.Height));
		}
	}

	public static void MapRequestNavigation(NavigationPageHandler handler, IStackNavigationView view, object? args)
	{
		if (args is not NavigationRequest request)
			return;
		var stack = request.NavigationStack;
		var top = stack.Count > 0 ? stack[^1] : null;
		if (top != handler._current)
		{
			var pushing = stack.Count > handler._depth;
			var animate = request.Animated && handler._current is not null && !ImpellerAccessibilitySettings.ReduceMotion;
			if (handler._currentNode is not null)
				handler.PlatformView.PageHost.Remove(handler._currentNode);
			handler._current = top;
			handler._currentNode = top is null ? null : handler.ToPlatform(top);
			if (handler._currentNode is { } node)
				handler.PlatformView.PageHost.Add(node);
			if (animate && handler._currentNode is not null)
				ImpellerTransitions.SlideIn(handler.PlatformView.PageHost, fromEnd: pushing);
		}
		handler._depth = stack.Count;

		handler.RefreshBar();
		view.NavigationFinished(stack);
	}

	/// <summary>Re-reads the bar's state: title, buttons and toolbar items of the top page, and the flyout mode.</summary>
	public void RefreshBar()
	{
		var bar = PlatformView.Bar;
		var page = _current as Page;
		var depth = (VirtualView as NavigationPage)?.Navigation.NavigationStack.Count ?? 0;
		PlatformView.IsBarVisible = page is null || NavigationPage.GetHasNavigationBar(page);

		var canGoBack = depth > 1 && page is not null && NavigationPage.GetHasBackButton(page);
		var flyout = FlyoutParent;
		var showMenu = !canGoBack && flyout is not null && !FlyoutPageHandler.IsSplit(flyout);
		bar.Leading.IsVisible = canGoBack || showMenu;
		bar.Leading.Kind = canGoBack ? ImpellerBarButtonKind.Back : ImpellerBarButtonKind.Menu;
		bar.Leading.FlyoutOpen = flyout is null ? null : () => flyout.IsPresented;

		Watch(page);
		bar.SetTitle(page?.Title);
		bar.SetTitleView(page is null ? null : NavigationPage.GetTitleView(page), MauiContext);
		bar.SetToolbarItems(page?.ToolbarItems ?? []);
		if (VirtualView is NavigationPage navigationPage)
			MapBarAppearance(this, navigationPage);
		PlatformView.InvalidateLayout();
	}

	void Watch(Page? page)
	{
		if (_watched == page)
			return;
		if (_watched is not null)
		{
			_watched.PropertyChanged -= OnPagePropertyChanged;
			((INotifyCollectionChanged)_watched.ToolbarItems).CollectionChanged -= OnToolbarItemsChanged;
		}
		_watched = page;
		if (page is not null)
		{
			page.PropertyChanged += OnPagePropertyChanged;
			((INotifyCollectionChanged)page.ToolbarItems).CollectionChanged += OnToolbarItemsChanged;
		}
	}

	void OnToolbarItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshBar();

	void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == Page.TitleProperty.PropertyName)
			PlatformView.Bar.SetTitle(_watched?.Title);
		else if (e.PropertyName == NavigationPage.HasNavigationBarProperty.PropertyName
			|| e.PropertyName == NavigationPage.HasBackButtonProperty.PropertyName
			|| e.PropertyName == NavigationPage.TitleViewProperty.PropertyName)
			RefreshBar();
	}

	public static void MapBarAppearance(NavigationPageHandler handler, IStackNavigationView view)
	{
		if (view is not NavigationPage page)
			return;
		var bar = handler.PlatformView.Bar;
		bar.BarBackground = page.BarBackground is SolidColorBrush ? null : page.BarBackground;
		bar.BarBackgroundColor = (page.BarBackground as SolidColorBrush)?.Color ?? page.BarBackgroundColor;
		bar.BarTextColor = page.BarTextColor;
		bar.Invalidate();
	}
}

/// <summary>Shared page transitions.</summary>
public static class ImpellerTransitions
{
	/// <summary>Slides and fades <paramref name="host"/> in from the end (a push) or the start (a pop).</summary>
	public static void SlideIn(ImpellerView host, bool fromEnd)
	{
		var start = TimeSpan.MinValue;
		var distance = Math.Max(48, host.Width * 0.25) * (fromEnd ? 1 : -1) * (host.IsRightToLeft ? -1 : 1);
		host.Opacity = 0;
		host.TranslationX = distance;
		host.RequestAnimationFrame(Step);

		void Step(TimeSpan now)
		{
			if (start == TimeSpan.MinValue)
				start = now;
			var t = Math.Clamp((now - start).TotalMilliseconds / 220, 0, 1);
			var eased = 1 - Math.Pow(1 - t, 3);
			host.TranslationX = distance * (1 - eased);
			host.Opacity = eased;
			if (t < 1)
				host.RequestAnimationFrame(Step);
		}
	}

	/// <summary>Fades <paramref name="host"/> in (a tab switch).</summary>
	public static void FadeIn(ImpellerView host, double milliseconds = 150)
	{
		var start = TimeSpan.MinValue;
		host.Opacity = 0;
		host.RequestAnimationFrame(Step);

		void Step(TimeSpan now)
		{
			if (start == TimeSpan.MinValue)
				start = now;
			var t = Math.Clamp((now - start).TotalMilliseconds / milliseconds, 0, 1);
			host.Opacity = t;
			if (t < 1)
				host.RequestAnimationFrame(Step);
		}
	}
}
