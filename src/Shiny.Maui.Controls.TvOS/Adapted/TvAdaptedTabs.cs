using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptTabs(IView view)
    {
        // Shiny's tabbed page the tvOS way: the bar along the top, the tab under the focus shown, Menu back to the bar
        if (view is ShinyTabbedPage page)
            TvTabbedPages.Attach(page);
    }
}

/// <summary>
/// Shiny's <see cref="ShinyTabbedPage"/> on Apple TV, where the tab bar is a row along the top of the screen:
/// <list type="bullet">
/// <item>The bar moves to the top (Shiny docks it at the bottom, the phone place, where Down from the tabs led
/// nowhere and the content was only reachable with Up).</item>
/// <item>Moving the focus along the bar shows each tab, as tvOS's own tab bar does; Select still works.</item>
/// <item>Menu inside a tab's content brings the focus back to its tab (Menu on the bar leaves, as usual).</item>
/// <item>The content takes the focus: Shiny's full-page centre-menu layer no longer covers it while the menu is
/// closed.</item>
/// <item>10-foot sizes for the bar, its icons and labels, unless the app set them.</item>
/// </list>
/// </summary>
static class TvTabbedPages
{
    static readonly ConditionalWeakTable<ShinyTabbedPage, object> Attached = new();

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "rootGrid")]
    static extern ref Grid RootGrid(ShinyTabbedPage page);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "barGrid")]
    static extern ref Grid BarGrid(ShinyTabBar bar);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "menuLayer")]
    static extern ref Grid MenuLayer(ShinyTabbedPage page);

    public static void Attach(ShinyTabbedPage page)
    {
        if (Attached.TryGetValue(page, out _))
            return;
        Attached.Add(page, new object());

        Default(page, ShinyTabbedPage.BarHeightProperty, 100d);
        Default(page, ShinyTabbedPage.IconSizeProperty, 34d);
        Default(page.TabBar, ShinyTabBar.FontSizeProperty, 24d);
        // a TV has no home indicator to keep clear of
        Default(page.TabBar, ShinyTabBar.RespectSafeAreaProperty, false);

        // the bar on top: Shiny lays the page out as content (row 0) over the bar (row 1), and widens the content
        // over both rows when it runs behind the bar (floating or glass), which still holds with the rows swapped
        var root = RootGrid(page);
        root.RowDefinitions.Clear();
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        Grid.SetRow(page.TabBar, 0);
        void PlaceContent() => Grid.SetRow(page.ContentHost, Grid.GetRowSpan(page.ContentHost) > 1 ? 0 : 1);
        PlaceContent();
        page.ContentHost.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == Grid.RowSpanProperty.PropertyName)
                PlaceContent();
        };

        // Shiny's centre-menu layer spans the whole page above the tabs (input transparent, its children not), which
        // the backend leaves hit-testable and the focus engine then treats as covering the content: it takes input
        // only while the menu is in it
        var menuLayer = MenuLayer(page);
        void UpdateMenuLayer()
        {
            if (menuLayer.Handler?.PlatformView is UIView layer)
                layer.UserInteractionEnabled = menuLayer.Children.Count > 0;
        }
        menuLayer.ChildAdded += (_, _) => UpdateMenuLayer();
        menuLayer.ChildRemoved += (_, _) => menuLayer.Dispatcher.Dispatch(UpdateMenuLayer);
        menuLayer.HandlerChanged += (_, _) => UpdateMenuLayer();
        UpdateMenuLayer();

        // the tab under the focus is shown
        var weak = new WeakReference<ShinyTabbedPage>(page);
        void OnMoved()
        {
            if (!weak.TryGetTarget(out var target))
            {
                TvFocus.Moved -= OnMoved;
                return;
            }
            var index = FocusedTab(target);
            if (index >= 0 && index != target.SelectedIndex)
                target.GoTo(index);
        }
        TvFocus.Moved += OnMoved;

        // Menu in a tab's content goes back to its tab
        void OnPressed(object? sender, RemoteButtonEventArgs e)
        {
            if (!weak.TryGetTarget(out var target))
            {
                TvRemote.Pressed -= OnPressed;
                return;
            }
            if (e.Button != RemoteButton.Menu || !target.IsLoaded || !TvFocus.IsWithin(target.ContentHost))
                return;
            e.Handled = true;
            if (e.IsDown)
                return;
            var tabs = TabViews(target);
            var selected = target.SelectedIndex;
            if (selected >= 0 && selected < tabs.Count)
                TvFocus.Focus(tabs[selected]);
        }
        TvRemote.Pressed += OnPressed;
    }

    /// <summary>The bar's tab cells, in order (the tappable views Shiny lays out in the bar's grid, one per tab).</summary>
    static List<View> TabViews(ShinyTabbedPage page) =>
        BarGrid(page.TabBar).Children
            .OfType<View>()
            .Where(v => v.IsVisible && v.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
            .OrderBy(Grid.GetColumn)
            .ToList();

    static int FocusedTab(ShinyTabbedPage page)
    {
        var focused = TvFocus.FocusedView;
        if (focused == null)
            return -1;
        var tabs = TabViews(page);
        // only when the cells line up with the tabs (every tab shown, no overflow cell)
        if (tabs.Count != page.Tabs.Count)
            return -1;
        return tabs.FindIndex(t => t.Handler?.PlatformView is UIView platform && focused.IsDescendantOfView(platform));
    }

    static void Default(BindableObject view, BindableProperty property, object value)
    {
        if (!view.IsSet(property))
            view.SetValue(property, value);
    }
}
