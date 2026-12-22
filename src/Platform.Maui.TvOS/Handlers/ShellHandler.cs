using System.ComponentModel;
using System.Runtime.CompilerServices;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// Shell on tvOS: the current item's sections as the tab bar along the top, the current section's contents as a second
/// row of tabs, the current page of the current section below them, and the flyout as the focus-driven side menu
/// FlyoutPage uses (<see cref="TvOSFlyoutView"/>).
/// </summary>
/// <remarks>
/// <para>Navigation is MAUI's own (GoToAsync with routes and query parameters, the section's PushAsync/PopAsync); this
/// handler shows the result. Menu goes back: Shell's back handling first (the page's OnBackButtonPressed, the
/// BackButtonBehavior command, then a pop of the current section), then it opens a closed flyout, then it leaves the app.</para>
/// <para>FlyoutBehavior Flyout is the overlay menu (moving the focus left past the page's leftmost item opens it),
/// Locked docks it beside the page, Disabled (TabBar sets it) has none. The flyout lists Shell's flyout items as text;
/// FlyoutHeader, FlyoutFooter and FlyoutContent are shown. Icons and badges aren't drawn. There is no navigation bar
/// (tvOS apps have none): Menu is the back button.</para>
/// </remarks>
public partial class ShellHandler : TvOSViewHandler<Shell, TvOSFlyoutView>
{
    public static readonly IPropertyMapper<Shell, ShellHandler> Mapper =
        new PropertyMapper<Shell, ShellHandler>(ViewMapper)
        {
            [nameof(Shell.CurrentItem)] = MapRefresh,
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
            [nameof(IView.Background)] = MapBackground,
        };

    public ShellHandler() : base(Mapper)
    {
    }

    TvOSShellSectionView _section = null!;
    TvOSShellFlyoutList _flyout = null!;
    readonly ConditionalWeakTable<Page, WeakReference<UIView>> _lastFocused = new();
    readonly List<BindableObject> _chromeSources = new();
    readonly List<Element> _flyoutElements = new();
    IReadOnlyList<ShellSection> _sections = Array.Empty<ShellSection>();
    IReadOnlyList<ShellContent> _contents = Array.Empty<ShellContent>();
    ShellSection? _observedSection;
    Page? _page;
    View? _header, _footer, _flyoutContent;

    IShellController Controller => (IShellController)VirtualView;

    // The Shell while the handler is connected, else null. The callbacks below can run after a disconnect (choosing a
    // flyout item that replaces the window's page, a focus update already queued), and VirtualView throws then.
    Shell? Connected => ((IElementHandler)this).VirtualView as Shell;

    protected override TvOSFlyoutView CreatePlatformView()
    {
        _section = new TvOSShellSectionView
        {
            SectionSelected = OnSectionSelected,
            ContentSelected = OnContentSelected,
            MenuPressed = OnMenuPressed,
            PageLayout = OnPageLayout,
        };
        _flyout = new TvOSShellFlyoutList
        {
            ItemChosen = OnFlyoutItemChosen,
            ChromeLayout = OnFlyoutChromeLayout,
        };
        var view = new TvOSFlyoutView
        {
            PresentationRequested = OnPresentationRequested,
        };
        view.SetDetail(_section);
        view.SetFlyout(_flyout);
        return view;
    }

    protected override void ConnectHandler(TvOSFlyoutView platformView)
    {
        base.ConnectHandler(platformView);
        VirtualView.Navigated += OnNavigated;
        Controller.FlyoutItemsChanged += OnStructureChanged;
        Controller.StructureChanged += OnStructureChanged;
        Refresh();
    }

    protected override void DisconnectHandler(TvOSFlyoutView platformView)
    {
        VirtualView.Navigated -= OnNavigated;
        Controller.FlyoutItemsChanged -= OnStructureChanged;
        Controller.StructureChanged -= OnStructureChanged;
        ObserveSection(null);
        ObserveChrome();
        platformView.PresentationRequested = null;
        _section.SectionSelected = null;
        _section.ContentSelected = null;
        _section.MenuPressed = null;
        _section.PageLayout = null;
        _flyout.ItemChosen = null;
        _flyout.ChromeLayout = null;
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

    void ObserveSection(ShellSection? section)
    {
        if (_observedSection == section)
            return;
        if (_observedSection is { } old)
        {
            ((IShellSectionController)old).NavigationRequested -= OnSectionNavigationRequested;
            old.PropertyChanged -= OnSectionPropertyChanged;
        }
        _observedSection = section;
        if (section is not null)
        {
            ((IShellSectionController)section).NavigationRequested += OnSectionNavigationRequested;
            section.PropertyChanged += OnSectionPropertyChanged;
        }
    }

    // TabBarIsVisible and FlyoutBehavior can be set anywhere from the page up to its ShellItem, after the bars are built
    void ObserveChrome(params BindableObject?[] sources)
    {
        foreach (var source in _chromeSources)
            source.PropertyChanged -= OnChromePropertyChanged;
        _chromeSources.Clear();
        foreach (var source in sources.OfType<BindableObject>())
        {
            source.PropertyChanged += OnChromePropertyChanged;
            _chromeSources.Add(source);
        }
    }

    void OnChromePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == Shell.TabBarIsVisibleProperty.PropertyName || e.PropertyName == Shell.FlyoutBehaviorProperty.PropertyName)
            Refresh();
    }

    public static void MapRefresh(ShellHandler handler, Shell shell) => handler.Refresh();

    /// <summary>Re-resolves the page, the tabs and the flyout items from the Shell's state.</summary>
    void Refresh()
    {
        if (Connected is not { } shell || MauiContext is null || _section is null)
            return;

        var item = shell.CurrentItem;
        var section = item?.CurrentItem;
        ObserveSection(section);

        var page = section is null ? null
            : section.Stack.Count > 1 ? section.Stack[^1]
            : (section.CurrentItem as IShellContentController)?.GetOrCreateContent();

        ObserveChrome(page, section?.CurrentItem, section, item);
        ShowPage(page);
        UpdateTabs(item, section);
        UpdateFlyoutItems();
        UpdateFlyoutPresentation();
    }

    void ShowPage(Page? page)
    {
        if (page == _page || MauiContext is null)
            return;

        var old = _section.Page;
        var focused = PlatformView.Window?.WindowScene?.FocusSystem?.FocusedItem as UIView;
        var hadFocus = false;
        // remember where the remote was, so coming back to this page returns there
        if (_page != null && old != null && focused != null && focused.IsDescendantOfView(old))
        {
            _lastFocused.AddOrUpdate(_page, new WeakReference<UIView>(focused));
            hadFocus = true;
        }

        _page = page;
        var view = page is null ? null : ((IView)page).ToTvOSPlatform(MauiContext);
        _section.ShowPage(view);
        if (view == null)
            return;

        _section.LayoutIfNeeded();
        if (page != null && _lastFocused.TryGetValue(page, out var memory) && memory.TryGetTarget(out var previous)
            && previous.IsDescendantOfView(view))
        {
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => TvOSFocusSystem.RequestFocus(previous));
        }
        // the focused view just left the screen (a push or pop from inside the page): without this the focus engine
        // falls back to the first focusable view, the first tab, which would switch sections
        else if (hadFocus)
        {
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => TvOSFocusSystem.RequestFocus(view));
        }
    }

    void UpdateTabs(ShellItem? item, ShellSection? section)
    {
        _sections = item is null ? Array.Empty<ShellSection>() : ((IShellItemController)item).GetItems().ToArray();
        _contents = section is null ? Array.Empty<ShellContent>() : ((IShellSectionController)section).GetItems().ToArray();

        var tabBarVisible = (bool)Effective(_page, Shell.TabBarIsVisibleProperty);
        _section.SetSections(tabBarVisible ? _sections.Select(s => s.Title ?? "").ToArray() : null,
            section is null ? -1 : IndexOf(_sections, section));
        _section.SetContents(_contents.Select(c => c.Title ?? "").ToArray(),
            section?.CurrentItem is { } content ? IndexOf(_contents, content) : -1);
    }

    static int IndexOf<T>(IReadOnlyList<T> list, T item) where T : class
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == item)
                return i;
        }
        return -1;
    }

    // Tabs propose the change to the Shell first, as the native renderers do: that raises Shell.Navigating, which can
    // cancel it. A canceled change puts the selection back.
    void OnSectionSelected(int index)
    {
        if (Connected?.CurrentItem is not { } item || index < 0 || index >= _sections.Count)
            return;
        var section = _sections[index];
        if (item.CurrentItem != section)
            ((IShellItemController)item).ProposeSection(section);
        if (item.CurrentItem != section)
            UpdateTabs(item, item.CurrentItem);
    }

    void OnContentSelected(int index)
    {
        if (Connected is not { CurrentItem: { CurrentItem: { } section } item } shell || index < 0 || index >= _contents.Count)
            return;
        var content = _contents[index];
        if (section.CurrentItem != content &&
            ((IShellController)shell).ProposeNavigation(ShellNavigationSource.ShellContentChanged, item, section, content, section.Stack, true))
        {
            section.CurrentItem = content;
        }
        if (section.CurrentItem != content)
            UpdateTabs(item, section);
    }

    // Shell's own back handling: the BackButtonBehavior command, the page's OnBackButtonPressed, a pop of the current
    // section, and at the root a Navigating (Pop) the app can cancel to stay. False lets Menu go on: to open the
    // flyout, or out of the app.
    bool OnMenuPressed() => Connected?.SendBackButtonPressed() == true;

    // ── Flyout ──────────────────────────────────────────────────────────────

    FlyoutBehavior EffectiveFlyoutBehavior() => (FlyoutBehavior)Effective(_page, Shell.FlyoutBehaviorProperty);

    void UpdateFlyoutPresentation()
    {
        if (Connected is not { } shell)
            return;
        var behavior = EffectiveFlyoutBehavior();
        var hasItems = _flyoutElements.Count > 0 || _flyoutContent != null;
        PlatformView.PaneWidth = shell.FlyoutWidth;
        PlatformView.Configure(enabled: behavior != FlyoutBehavior.Disabled && hasItems,
            docked: behavior == FlyoutBehavior.Locked, edgeOpens: true);
        PlatformView.SetPresented(behavior == FlyoutBehavior.Flyout && shell.FlyoutIsPresented);
    }

    void OnPresentationRequested(bool open)
    {
        if (Connected is not { } shell || EffectiveFlyoutBehavior() != FlyoutBehavior.Flyout)
            return;
        shell.FlyoutIsPresented = open;
    }

    void UpdateFlyoutItems()
    {
        _flyoutElements.Clear();
        var groups = new List<IReadOnlyList<string>>();
        if (Connected is not { } shell)
            return;
        var selected = -1;
        foreach (var group in ((IShellController)shell).GenerateFlyoutGrouping())
        {
            var titles = new List<string>();
            foreach (var element in group)
            {
                if (element == shell.CurrentItem || element == shell.CurrentItem?.CurrentItem
                    || element == shell.CurrentItem?.CurrentItem?.CurrentItem)
                {
                    selected = selected < 0 ? _flyoutElements.Count : selected;
                }
                _flyoutElements.Add(element);
                titles.Add(element switch
                {
                    BaseShellItem b => b.Title ?? "",
                    MenuItem m => m.Text ?? "",
                    _ => element.ToString() ?? "",
                });
            }
            if (titles.Count > 0)
                groups.Add(titles);
        }
        _flyout.SetItems(groups, selected);
    }

    void OnFlyoutItemChosen(int index)
    {
        if (index < 0 || index >= _flyoutElements.Count)
            return;
        SelectFlyoutItem(_flyoutElements[index]);
    }

    async void SelectFlyoutItem(Element element)
    {
        try
        {
            if (element is MenuItem menuItem)
                ((IMenuItemController)menuItem).Activate();
            else if (Connected is { } current)
                await ((IShellController)current).OnFlyoutItemSelectedAsync(element);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[tvOS Shell] flyout navigation failed: {ex}");
        }

        if (Connected is { } shell && EffectiveFlyoutBehavior() == FlyoutBehavior.Flyout)
            shell.FlyoutIsPresented = false;
    }

    (nfloat Header, nfloat Footer) OnFlyoutChromeLayout(CGRect bounds)
    {
        var width = (double)bounds.Width;
        var height = (double)bounds.Height;
        nfloat top = 0, bottom = 0;
        if (_header is IView header)
        {
            var size = header.Measure(width, double.PositiveInfinity);
            header.Arrange(new Rect(0, 0, width, size.Height));
            top = (nfloat)size.Height;
        }
        if (_footer is IView footer)
        {
            var size = footer.Measure(width, double.PositiveInfinity);
            footer.Arrange(new Rect(0, height - size.Height, width, size.Height));
            bottom = (nfloat)size.Height;
        }
        if (_flyoutContent is IView content)
        {
            var middle = new Rect(0, (double)top, width, Math.Max(0, height - (double)top - (double)bottom));
            content.Measure(middle.Width, middle.Height);
            content.Arrange(middle);
        }
        return (top, bottom);
    }

    public static void MapFlyoutPresentation(ShellHandler handler, Shell shell) => handler.UpdateFlyoutPresentation();

    public static void MapFlyoutBackground(ShellHandler handler, Shell shell)
    {
        if (handler._flyout is null)
            return;
        Paint? paint = !Brush.IsNullOrEmpty(shell.FlyoutBackground) ? shell.FlyoutBackground
            : shell.FlyoutBackgroundColor is { } color ? new SolidPaint(color)
            : null;
        TvOSBackground.Apply(handler._flyout, paint);
    }

    public static void MapFlyoutChrome(ShellHandler handler, Shell shell)
    {
        if (handler.MauiContext is null || handler._flyout is null)
            return;
        var controller = (IShellController)shell;
        handler._header = controller.FlyoutHeader;
        handler._footer = controller.FlyoutFooter;
        handler._flyoutContent = controller.FlyoutContent;
        handler._flyout.SetChrome(
            ((IView?)handler._header)?.ToTvOSPlatform(handler.MauiContext),
            ((IView?)handler._footer)?.ToTvOSPlatform(handler.MauiContext),
            ((IView?)handler._flyoutContent)?.ToTvOSPlatform(handler.MauiContext));
        handler.UpdateFlyoutPresentation();
    }

    public static void MapBackground(ShellHandler handler, Shell shell) =>
        TvOSBackground.Apply(handler.PlatformView, ((IView)shell).Background);

    // ── Layout ──────────────────────────────────────────────────────────────

    void OnPageLayout(CGRect bounds)
    {
        if (_page is not IView page || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        page.Measure((double)bounds.Width, (double)bounds.Height);
        page.Arrange(new Rect(0, 0, (double)bounds.Width, (double)bounds.Height));
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
        new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

    /// <summary>
    /// Shell attached properties apply from the nearest element that sets them: the page, its ShellContent, section and
    /// item, then the Shell itself.
    /// </summary>
    object Effective(Element? element, BindableProperty property)
    {
        for (var e = element; e is not null && e is not Shell; e = e.Parent)
        {
            if (e.IsSet(property))
                return e.GetValue(property);
        }
        return Connected?.GetValue(property) ?? property.DefaultValue;
    }
}
