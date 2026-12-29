using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Layout;

/// <summary>
/// SafeAreaEdges in the drawn backend (ImpellerSafeArea): the window is 400x800 with a 59 unit status bar, a 34 unit home
/// indicator and, for landscape-like cases, side rails. The tests run on the desktop, so they check MAUI's portable
/// defaults and the iOS-style geometry (margins and insets overlap).
/// </summary>
[Collection("Impeller app")]
public class SafeAreaTests
{
	static readonly Thickness Phone = new(0, 59, 0, 34);

	static Rect BoundsOf(IView view) => ((ImpellerView)view.Handler!.PlatformView!).BoundsInRoot();

	static ImpellerRoot Open(Func<Page> page, Thickness safeArea) => TestImpellerApplication.Instance.Open(page, 400, 800, safeArea);

	static BoxView Box() => new() { HeightRequest = 20, VerticalOptions = LayoutOptions.Start };

	[Fact]
	public void OverlapIsHowFarARectReachesIntoEachBand()
	{
		var window = new Size(400, 800);
		Assert.Equal(new Thickness(0, 59, 0, 34), ImpellerSafeArea.Overlap(new Rect(0, 0, 400, 800), window, Phone));
		Assert.Equal(new Thickness(0, 39, 0, 0), ImpellerSafeArea.Overlap(new Rect(0, 20, 400, 100), window, Phone));
		Assert.Equal(new Thickness(0, 0, 0, 10), ImpellerSafeArea.Overlap(new Rect(0, 600, 400, 176), window, Phone));
		Assert.Equal(default, ImpellerSafeArea.Overlap(new Rect(0, 100, 400, 600), window, Phone));
		Assert.Equal(new Thickness(44, 0, 44, 0), ImpellerSafeArea.Overlap(new Rect(0, 100, 400, 100), window, new Thickness(44, 0, 44, 21)));
	}

	[Fact]
	public void RegionsFollowMauisDefaults()
	{
		Assert.Equal(SafeAreaEdges.None, ImpellerSafeArea.RegionsOf(new ContentPage()));
		Assert.Equal(SafeAreaEdges.Container, ImpellerSafeArea.RegionsOf(new Grid()));
		Assert.Equal(SafeAreaEdges.Default, ImpellerSafeArea.RegionsOf(new ScrollView()));
		Assert.Equal(SafeAreaEdges.None, ImpellerSafeArea.RegionsOf(new ContentView()));
		Assert.Equal(SafeAreaEdges.None, ImpellerSafeArea.RegionsOf(new Border()));
		// Pages without SafeAreaEdges use the legacy ios:Page.UseSafeArea, off by default.
		Assert.Equal(SafeAreaEdges.None, ImpellerSafeArea.RegionsOf(new NavigationPage()));
		Assert.Null(ImpellerSafeArea.RegionsOf(new Label()));
		Assert.True(ImpellerSafeArea.AvoidsBars(SafeAreaRegions.Container));
		Assert.True(ImpellerSafeArea.AvoidsBars(SafeAreaRegions.All));
		Assert.True(ImpellerSafeArea.AvoidsBars(SafeAreaRegions.Default));
		Assert.False(ImpellerSafeArea.AvoidsBars(SafeAreaRegions.None));
		Assert.False(ImpellerSafeArea.AvoidsBars(SafeAreaRegions.SoftInput));
		Assert.True(ImpellerSafeArea.AvoidsBars(SafeAreaRegions.Container | SafeAreaRegions.SoftInput));
	}

	[Fact]
	public void DefaultPageKeepsItsContentInsideTheSafeArea()
	{
		var top = Box();
		var bottom = new BoxView { HeightRequest = 20, VerticalOptions = LayoutOptions.End };
		var grid = new Grid { Children = { top, bottom } };
		var page = new ContentPage { Content = grid };
		Open(() => page, Phone);

		// The page and its layout fill the window (their backgrounds run under the bars); the layout pads its content.
		Assert.Equal(new Rect(0, 0, 400, 800), BoundsOf(page));
		Assert.Equal(new Rect(0, 0, 400, 800), BoundsOf(grid));
		Assert.Equal(59, BoundsOf(top).Y);
		Assert.Equal(800 - 34 - 20, BoundsOf(bottom).Y);
	}

	[Fact]
	public void NoneDrawsUnderTheBars()
	{
		var top = Box();
		var bottom = new BoxView { HeightRequest = 20, VerticalOptions = LayoutOptions.End };
		var grid = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { top, bottom } };
		Open(() => new ContentPage { SafeAreaEdges = SafeAreaEdges.None, Content = grid }, Phone);

		Assert.Equal(0, BoundsOf(top).Y);
		Assert.Equal(800 - 20, BoundsOf(bottom).Y);
	}

	[Fact]
	public void EdgesAreIndependent()
	{
		var top = Box();
		var bottom = new BoxView { HeightRequest = 20, VerticalOptions = LayoutOptions.End };
		var grid = new Grid
		{
			SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.None, SafeAreaRegions.Container, SafeAreaRegions.Container),
			Children = { top, bottom },
		};
		Open(() => new ContentPage { Content = grid }, Phone);

		Assert.Equal(0, BoundsOf(top).Y);
		Assert.Equal(800 - 34 - 20, BoundsOf(bottom).Y);
	}

	[Fact]
	public void ANestedLayoutPadsOnlyWhereItReachesTheBand()
	{
		// The Telepathic layout: an edge-to-edge page and grid, with a floating button stack (a layout, Container by
		// default) at the bottom: the stack keeps its button above the home indicator; a stack set to None doesn't.
		var button = new BoxView { HeightRequest = 50 };
		var stack = new VerticalStackLayout { VerticalOptions = LayoutOptions.End, Children = { button } };
		var free = new BoxView { HeightRequest = 50 };
		var freeStack = new VerticalStackLayout { SafeAreaEdges = SafeAreaEdges.None, VerticalOptions = LayoutOptions.End, HorizontalOptions = LayoutOptions.End, WidthRequest = 60, Children = { free } };
		var middle = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { new BoxView { HeightRequest = 50 } } };
		var grid = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { stack, freeStack, middle } };
		Open(() => new ContentPage { SafeAreaEdges = SafeAreaEdges.None, Content = grid }, Phone);

		Assert.Equal(new Rect(0, 800 - 84, 400, 84), BoundsOf(stack));
		Assert.Equal(800 - 34 - 50, BoundsOf(button).Y);
		Assert.Equal(800 - 50, BoundsOf(free).Y);
		Assert.Equal(50, BoundsOf(middle).Height);
	}

	[Fact]
	public void AnEdgeIsPaddedOnce()
	{
		var top = Box();
		var inner = new VerticalStackLayout { Children = { top } };
		var page = new ContentPage { SafeAreaEdges = SafeAreaEdges.Container, Content = new Grid { Children = { inner } } };
		Open(() => page, Phone);

		Assert.Equal(59, BoundsOf(top).Y);
		Assert.Equal(59, BoundsOf(inner).Y);
	}

	[Fact]
	public void MarginsOverlapTheInsetAsOnIos()
	{
		var top = Box();
		var grid = new Grid { Margin = new Thickness(20), Children = { top } };
		Open(() => new ContentPage { Content = grid }, Phone);

		// UIKit's safe area of a view 20 below the top is what's left of the band: the content starts at 59.
		Assert.Equal(20, BoundsOf(grid).Y);
		Assert.Equal(59, BoundsOf(top).Y);
	}

	[Fact]
	public void AScrollViewInsetsItsContent()
	{
		var first = Box();
		var content = new VerticalStackLayout { Children = { first, new BoxView { HeightRequest = 2000 } } };
		var scroll = new ScrollView { Content = content };
		Open(() => new ContentPage { Content = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { scroll } } }, Phone);

		// The content starts below the status bar and scrolls under it; the extent leaves room above the home indicator.
		Assert.Equal(59, BoundsOf(first).Y);
		var node = (ImpellerScrollView)scroll.Handler!.PlatformView!;
		Assert.Equal(59 + 2020 + 34, node.ContentSize.Height, 3);
		// The content's own layout doesn't pad again inside the scroll view.
		Assert.Equal(default, ((ImpellerView)content.Handler!.PlatformView!).SafeAreaPadding);
	}

	static readonly Thickness Landscape = new(44, 0, 44, 21);

	[Fact]
	public void ADefaultScrollViewInsetsOnlyItsScrollingAxis()
	{
		// UIKit's automatic content inset adjustment: a vertical scroll view gets the top and bottom bands, not the side
		// rails; a horizontal one the side rails, not the bottom band.
		var vertical = new ScrollView { Content = new BoxView { HeightRequest = 2000 } };
		Open(() => new ContentPage { Content = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { vertical } } }, Landscape);
		Assert.Equal(new Thickness(0, 0, 0, 21), ((ImpellerScrollView)vertical.Handler!.PlatformView!).ContentInset);

		var horizontal = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = new BoxView { WidthRequest = 2000 } };
		Open(() => new ContentPage { Content = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { horizontal } } }, Landscape);
		Assert.Equal(new Thickness(44, 0, 44, 0), ((ImpellerScrollView)horizontal.Handler!.PlatformView!).ContentInset);
	}

	[Fact]
	public void AScrollViewSetToContainerInsetsAllFourEdges()
	{
		var scroll = new ScrollView { SafeAreaEdges = SafeAreaEdges.Container, Content = new BoxView { HeightRequest = 2000 } };
		Open(() => new ContentPage { Content = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { scroll } } }, Landscape);
		Assert.Equal(Landscape, ((ImpellerScrollView)scroll.Handler!.PlatformView!).ContentInset);
	}

	[Fact]
	public void ScrollAxisRegionsDropOnlyDefaultEdgesAcrossTheAxis()
	{
		Assert.Equal(new SafeAreaEdges(SafeAreaRegions.None, SafeAreaRegions.Default, SafeAreaRegions.None, SafeAreaRegions.Default),
			ImpellerSafeArea.ScrollAxisRegions(SafeAreaEdges.Default, ScrollOrientation.Vertical));
		Assert.Equal(SafeAreaEdges.Default, ImpellerSafeArea.ScrollAxisRegions(SafeAreaEdges.Default, ScrollOrientation.Both));
		Assert.Equal(SafeAreaEdges.Default, ImpellerSafeArea.ScrollAxisRegions(SafeAreaEdges.Default, ScrollOrientation.Neither));
		var mixed = new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.Default, SafeAreaRegions.Default, SafeAreaRegions.Default);
		Assert.Equal(new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.Default, SafeAreaRegions.None, SafeAreaRegions.Default),
			ImpellerSafeArea.ScrollAxisRegions(mixed, ScrollOrientation.Vertical));
	}

	[Fact]
	public void AScrollViewSetToNoneStartsUnderTheBar()
	{
		var first = Box();
		var scroll = new ScrollView { SafeAreaEdges = SafeAreaEdges.None, Content = new VerticalStackLayout { Children = { first } } };
		Open(() => new ContentPage { Content = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { scroll } } }, Phone);

		Assert.Equal(0, BoundsOf(first).Y);
	}

	[Fact]
	public void TheNavigationBarRunsUnderTheStatusBar()
	{
		var top = Box();
		var bottom = new BoxView { HeightRequest = 20, VerticalOptions = LayoutOptions.End };
		var navigation = new NavigationPage(new ContentPage { Title = "Title", Content = new Grid { Children = { top, bottom } } });
		Open(() => navigation, Phone);

		var bar = ((Microsoft.Maui.Platform.Impeller.Handlers.ImpellerNavigationView)navigation.Handler!.PlatformView!).Bar;
		Assert.Equal(new Rect(0, 0, 400, 59 + ImpellerNavigationBar.DefaultHeight), bar.BoundsInRoot());
		// The page under the bar is clear of the status bar: no second top inset; the bottom one still applies.
		Assert.Equal(59 + ImpellerNavigationBar.DefaultHeight, BoundsOf(top).Y);
		Assert.Equal(800 - 34 - 20, BoundsOf(bottom).Y);
	}

	[Fact]
	public void TheTabBarRunsUnderTheHomeIndicator()
	{
		var bottom = new BoxView { HeightRequest = 20, VerticalOptions = LayoutOptions.End };
		var tabs = new TabbedPage { Children = { new ContentPage { Title = "One", Content = new Grid { Children = { bottom } } }, new ContentPage { Title = "Two" } } };
		Open(() => tabs, Phone);

		var bar = ((Microsoft.Maui.Platform.Impeller.Handlers.ImpellerTabbedView)tabs.Handler!.PlatformView!).TabBar;
		var barBounds = bar.BoundsInRoot();
		Assert.Equal(800, barBounds.Bottom);
		Assert.Equal(64 + 34, barBounds.Height);
		// The page ends at the bar: no bottom inset left for it.
		Assert.Equal(barBounds.Top - 20, BoundsOf(bottom).Y);
	}

	[Fact]
	public void WithoutInsetsNothingMoves()
	{
		var top = Box();
		var grid = new Grid { Children = { top } };
		Open(() => new ContentPage { Content = grid }, default);

		Assert.Equal(0, BoundsOf(top).Y);
		Assert.Equal(default, ((ImpellerView)grid.Handler!.PlatformView!).SafeAreaPadding);
	}

	[Fact]
	public void PopupsStayInTheSafeArea()
	{
		var root = Open(() => new ContentPage { Content = new Grid() }, Phone);
		Assert.Equal(new Rect(0, 59, 400, 800 - 59 - 34), root.SafeBounds);
	}
}
