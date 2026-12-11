using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptChrome(IView view)
    {
        switch (view)
        {
            // Shiny's page layers (tooltips, the floating toolbar...) live in an overlay root it wraps each page's
            // content in; it does that before render through MAUI's own PageHandler mapper, which the tvOS backend
            // doesn't use, so here it happened at the first tooltip: moving the page's content while the remote's
            // focus was in it, which UIKit's focus engine fails on (NSInternalInconsistencyException). Wrap it now,
            // as the page gets its native view.
            case ContentPage page:
                TvChrome.WrapPage(page);
                break;

            // a tooltip opens on focus (there is no hover or long press on a remote), and its bubble never takes the focus
            case Tooltip tooltip:
                TvChrome.Adapt(tooltip);
                break;

            // a floating toolbar opens with Select on its target and keeps the focus on its items until Menu
            case FloatingToolbar toolbar:
                TvChrome.Adapt(toolbar);
                break;

            // an open FabMenu keeps the focus on its items; Menu closes it
            case FabMenu menu:
                TvChrome.Adapt(menu);
                break;

            case Fab fab:
                TvChrome.Adapt(fab);
                break;

            case FabMenuItem item:
                TvChrome.Adapt(item);
                break;

            // the bar inside the title-safe area, at 10-foot sizes; its buttons get a focus platter
            case ShinyNavBar bar:
                TvChrome.Adapt(bar);
                TvChrome.Platters(bar);
                break;

            // a ribbon's tabs and commands get a focus platter (their hover look needs a pointer)
            case Shiny.Maui.Controls.Ribbons.Ribbon ribbon:
                TvChrome.Platters(ribbon);
                TvChrome.Size(ribbon);
                break;
        }

        // a tooltip attached with TooltipProperties hangs off its target and never gets a handler of its own
        if (view is View target && TooltipProperties.GetTooltip(target) is { } attached)
            TvChrome.Adapt(attached);
    }
}

/// <summary>
/// Shiny's app chrome on the Siri Remote: tooltips, the floating toolbar, Fab and FabMenu, and the nav bar.
/// </summary>
static class TvChrome
{
    static readonly ConditionalWeakTable<BindableObject, object> Adapted = new();

    static bool First(BindableObject view)
    {
        if (Adapted.TryGetValue(view, out _))
            return false;
        Adapted.Add(view, new object());
        return true;
    }

    static void Default(BindableObject view, BindableProperty property, object value)
    {
        if (!view.IsSet(property))
            view.SetValue(property, value);
    }

    // ── Page overlay root ───────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "GetOrCreateRoot")]
    [return: UnsafeAccessorType("Shiny.Maui.Controls.Infrastructure.PageOverlay+ShinyOverlayRoot, Shiny.Maui.Controls")]
    static extern object GetOrCreateRoot([UnsafeAccessorType("Shiny.Maui.Controls.Infrastructure.PageOverlay, Shiny.Maui.Controls")] object? overlay, ContentPage page);

    public static void WrapPage(ContentPage page)
    {
        if (page.Content is not View content || content.GetType().Name == "ShinyOverlayRoot")
            return;
        GetOrCreateRoot(null, page);
    }

    // ── Tooltip ─────────────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "bubble")]
    static extern ref TooltipBubble? Bubble(Tooltip tooltip);

    static readonly ConditionalWeakTable<Tooltip, FocusWatcher> TooltipWatchers = new();
    static readonly List<WeakReference<Tooltip>> OpenTooltips = [];
    static bool remoteHooked;

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnBubbleTapped")]
    static extern void OnBubbleTapped(Tooltip tooltip, object? sender, TappedEventArgs e);

    /// <summary>
    /// Hover, long press and focus all become "while the target has the focus": the bubble shows as the remote lands
    /// on the target and goes as it leaves, as a hint does on Apple TV. A tap tooltip still toggles with Select, closes
    /// when the focus moves on and with Menu. Its catcher (a full-page tap target) would be a stray focus stop, so it is
    /// off, and so is the bubble's own input: the focus never leaves the target for the bubble.
    /// </summary>
    public static void Adapt(Tooltip tooltip)
    {
        if (!First(tooltip))
            return;

        var tv = TvTheme.Current;
        Default(tooltip, Tooltip.MaxBubbleWidthProperty, 640d);
        Default(tooltip, Tooltip.BubblePaddingProperty, new Thickness(24, 16));
        Default(tooltip, Tooltip.TailSizeProperty, 12d);
        Default(tooltip, Tooltip.OffsetProperty, 18d);
        Default(tooltip, Tooltip.ScreenMarginProperty, tv.Gutter);
        tooltip.DismissOnTapOutside = false;

        if (tooltip.Trigger is TooltipTrigger.Hover or TooltipTrigger.LongPress)
        {
            // a long press tooltip dismisses itself after a few seconds; one shown on focus stays while the focus does
            tooltip.Trigger = TooltipTrigger.Focus;
            tooltip.AutoDismissDelay = 0;
        }

        tooltip.Opened += (_, _) =>
        {
            if (Bubble(tooltip) is { } bubble)
                bubble.InputTransparent = true;
            TrackOpen(tooltip);
        };

        if (tooltip.Anchor is { } anchor)
            WatchAnchor(tooltip, anchor);
        else
            tooltip.Loaded += (_, _) => WatchAnchor(tooltip, tooltip.Anchor);
    }

    static void WatchAnchor(Tooltip tooltip, View? anchor)
    {
        if (anchor == null || TooltipWatchers.TryGetValue(tooltip, out _))
            return;
        TooltipWatchers.Add(tooltip, new FocusWatcher(anchor, focused =>
        {
            if (tooltip.Trigger == TooltipTrigger.Focus)
                tooltip.IsOpen = focused;
            else if (!focused && tooltip.Trigger == TooltipTrigger.Tap)
                tooltip.IsOpen = false;
        }));
    }

    static void TrackOpen(Tooltip tooltip)
    {
        OpenTooltips.RemoveAll(w => !w.TryGetTarget(out var t) || !t.IsOpen || ReferenceEquals(t, tooltip));
        OpenTooltips.Add(new WeakReference<Tooltip>(tooltip));
        if (remoteHooked)
            return;
        remoteHooked = true;
        TvRemote.Pressed += OnRemotePressed;
    }

    /// <summary>
    /// Menu closes an open tap tooltip before it goes back. Play/Pause on a target whose bubble is up is the bubble's
    /// tap: the focus stays on the target (Select is the target's own action), so this is how its <c>Tapped</c>,
    /// <c>Command</c> and <c>DismissOnTap</c> are reached.
    /// </summary>
    static void OnRemotePressed(object? sender, RemoteButtonEventArgs e)
    {
        if (!e.IsDown || e.Button is not (RemoteButton.Menu or RemoteButton.PlayPause))
            return;
        var open = OpenTooltips.Select(w => w.TryGetTarget(out var t) ? t : null).OfType<Tooltip>().Where(t => t.IsOpen).ToList();
        if (e.Button == RemoteButton.Menu)
        {
            var taps = open.Where(t => t.Trigger == TooltipTrigger.Tap).ToList();
            foreach (var t in taps)
                t.IsOpen = false;
            e.Handled = taps.Count > 0;
            return;
        }

        var focused = open.FirstOrDefault(t => t.Anchor is { } anchor && TvFocus.IsWithin(anchor));
        if (focused == null)
            return;
        OnBubbleTapped(focused, null, new TappedEventArgs(null));
        e.Handled = true;
    }

    // ── Ribbon ──────────────────────────────────────────────────────────

    static readonly ConditionalWeakTable<Element, object> SizedRibbons = new();

    /// <summary>
    /// The ribbon at 10-foot sizes. Shiny builds its commands with fixed desktop metrics (30 and 16 pt icons, 92 pt
    /// label width, small label type); each piece is resized as the ribbon (re)builds it.
    /// </summary>
    public static void Size(Shiny.Maui.Controls.Ribbons.Ribbon ribbon)
    {
        if (SizedRibbons.TryGetValue(ribbon, out _))
            return;
        SizedRibbons.Add(ribbon, new object());
        Default(ribbon, Shiny.Maui.Controls.Ribbons.Ribbon.SmallItemRowHeightProperty, 46d);
        ribbon.DescendantAdded += (_, e) => SizeRibbonPart(e.Element);
        foreach (var element in AdaptedTree.Descendants(ribbon))
            SizeRibbonPart(element);
    }

    static void SizeRibbonPart(Element element)
    {
        switch (element)
        {
            // a large command's icon, a small one's
            case Image { WidthRequest: 30 } large:
                large.WidthRequest = large.HeightRequest = 52;
                break;
            case Image { WidthRequest: 16 } small:
                small.WidthRequest = small.HeightRequest = 30;
                break;
            case Label label:
                if (label.FontSize < 26)
                    label.FontSize = 26;
                if (label.MaximumWidthRequest is > 0 and < 160)
                    label.MaximumWidthRequest = 160;
                break;
        }
    }

    // ── FloatingToolbar ─────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "layer")]
    static extern ref AbsoluteLayout? Layer(FloatingToolbar toolbar);

    // the bar (Shiny's internal FloatingToolbarStrip, a Border) in the toolbar's layer
    static View? Strip(FloatingToolbar toolbar) => Layer(toolbar)?.Children.OfType<Border>().LastOrDefault();

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "menuLayer")]
    static extern ref AbsoluteLayout? MenuLayer(FloatingToolbar toolbar);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CloseMenus")]
    static extern void CloseMenus(FloatingToolbar toolbar, int depth);

    sealed class ToolbarState
    {
        public IDisposable? Trap;
        public AbsoluteLayout? MenuLayer;
        public readonly Dictionary<Element, IDisposable> MenuTraps = [];
    }

    static readonly ConditionalWeakTable<FloatingToolbar, ToolbarState> Toolbars = new();

    /// <summary>
    /// The bar opens with Select on its target, whatever trigger the app chose: shown on focus or hover it would vanish
    /// as the remote moved onto it. Once up, the focus moves onto its items and stays there; Menu closes the bar (or
    /// the dropdown it opened) and the focus goes back to the target. The full-page tap catcher is off, as it would
    /// be a focus stop. Items are 10-foot sized.
    /// </summary>
    public static void Adapt(FloatingToolbar toolbar)
    {
        if (!First(toolbar))
            return;

        Default(toolbar, FloatingToolbar.ItemSizeProperty, 72d);
        Default(toolbar, FloatingToolbar.OffsetProperty, 18d);
        Default(toolbar, FloatingToolbar.ScreenMarginProperty, TvTheme.Current.Gutter);
        toolbar.DismissOnTapOutside = false;
        if (toolbar.Trigger is TooltipTrigger.Hover or TooltipTrigger.LongPress or TooltipTrigger.Focus)
            toolbar.Trigger = TooltipTrigger.Tap;

        var state = new ToolbarState();
        Toolbars.Add(toolbar, state);

        toolbar.Opened += (_, _) =>
        {
            if (Strip(toolbar) is not { } strip)
                return;
            SizeStrip(strip);
            state.Trap?.Dispose();
            state.Trap = TvFocusTrap.Activate(strip, () =>
            {
                toolbar.Hide();
                return true;
            });
            WatchMenus(toolbar, state);
        };
        toolbar.Closed += (_, _) =>
        {
            foreach (var trap in state.MenuTraps.Values.ToList())
                trap.Dispose();
            state.MenuTraps.Clear();
            state.Trap?.Dispose();
            state.Trap = null;
        };
    }

    // a dropdown (an item's children, or the overflow) opens in a layer of its own: it takes the focus while it's up,
    // and Menu closes just the dropdown
    static void WatchMenus(FloatingToolbar toolbar, ToolbarState state)
    {
        var layer = MenuLayer(toolbar);
        if (layer == null || ReferenceEquals(layer, state.MenuLayer))
            return;
        state.MenuLayer = layer;
        layer.ChildAdded += (_, e) =>
        {
            if (e.Element is not View menu)
                return;
            SizeStrip(menu);
            menu.HandlerChanged += (_, _) => TrapMenu(toolbar, state, menu);
            TrapMenu(toolbar, state, menu);
        };
        layer.ChildRemoved += (_, e) =>
        {
            if (state.MenuTraps.Remove(e.Element, out var trap))
                trap.Dispose();
        };
    }

    static void TrapMenu(FloatingToolbar toolbar, ToolbarState state, View menu)
    {
        if (menu.Handler == null || state.MenuTraps.ContainsKey(menu))
            return;
        state.MenuTraps[menu] = TvFocusTrap.Activate(menu, () =>
        {
            CloseMenus(toolbar, 0);
            return true;
        });
    }

    // the strip's items: a platter under the focus, and TV type
    static void SizeStrip(View strip)
    {
        var tv = TvTheme.Current;
        foreach (var element in AdaptedTree.Descendants(strip))
        {
            if (element is Label label && label.FontSize < 26)
                label.FontSize = 26;
            if (element is Border button && button.GestureRecognizers.OfType<TapGestureRecognizer>().Any() && !button.IsSet(TvFocus.EffectProperty))
            {
                TvFocus.SetEffect(button, TvFocusEffect.Scale);
                TvFocus.SetScale(button, 1.08);
                // a light platter rather than tvOS's white one: the item's icon is an image in the bar's own colour
                var platter = tv.TextPrimary.WithAlpha(0.24f);
                Watchers.AddOrUpdate(button, new FocusWatcher(button, focused =>
                    button.BackgroundColor = focused ? platter : Microsoft.Maui.Graphics.Colors.Transparent));
            }
        }
    }

    static readonly ConditionalWeakTable<VisualElement, FocusWatcher> Watchers = new();

    /// <summary>
    /// Every tappable Border in <paramref name="root"/> (now and as they come) grows and gets a light platter under the
    /// focus: the backend's thin ring alone is hard to see on a small icon from the sofa.
    /// </summary>
    public static void Platters(Element root)
    {
        if (PlatterRoots.TryGetValue(root, out _))
            return;
        PlatterRoots.Add(root, new object());
        root.DescendantAdded += (_, e) => Platter(e.Element);
        foreach (var element in AdaptedTree.Descendants(root))
            Platter(element);
    }

    static readonly ConditionalWeakTable<Element, object> PlatterRoots = new();

    static void Platter(Element element)
    {
        if (element is not Border button || button.IsSet(TvFocus.EffectProperty) || !button.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
            return;
        TvFocus.SetEffect(button, TvFocusEffect.Scale);
        TvFocus.SetScale(button, 1.12);
        var platter = TvTheme.Current.TextPrimary.WithAlpha(0.2f);
        // the resting colour is read as the focus arrives: a toggle's checked fill can change in between
        Color? resting = null;
        Watchers.AddOrUpdate(button, new FocusWatcher(button, focused =>
        {
            if (focused)
                resting = button.BackgroundColor;
            button.BackgroundColor = focused ? platter : resting;
        }));
    }

    // ── Fab, FabMenu ────────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "backdrop")]
    static extern ref BoxView Backdrop(FabMenu menu);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "mainFab")]
    static extern ref Fab MainFab(FabMenu menu);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "stack")]
    static extern ref VerticalStackLayout Stack(FabMenu menu);

    static readonly ConditionalWeakTable<FabMenu, IDisposable?[]> FabTraps = new();

    /// <summary>
    /// An open FabMenu holds the focus on its items and its main button (the backdrop is not a focus stop); Menu closes
    /// it and the focus goes back to the main button. Sizes default to 10-foot ones.
    /// </summary>
    public static void Adapt(FabMenu menu)
    {
        if (!First(menu))
            return;

        Default(menu, FabMenu.FabSizeProperty, 80d);
        // the button and its items sit inside the title-safe area, while the backdrop still covers the whole page
        if (!menu.IsSet(View.MarginProperty) && !menu.IsSet(ContentView.PaddingProperty))
            Stack(menu).Margin = new Thickness(TvTheme.Current.Gutter, 60);
        Backdrop(menu).InputTransparent = true;

        var slot = new IDisposable?[1];
        FabTraps.Add(menu, slot);
        void Update()
        {
            var open = menu.IsOpen && menu.Handler != null;
            if (open && slot[0] == null)
            {
                slot[0] = TvFocusTrap.Activate(Stack(menu), () =>
                {
                    menu.Close();
                    return true;
                });
            }
            else if (!open && slot[0] != null)
            {
                // the main button was inside the trap, so the trap has nowhere to hand the focus back to: it goes
                // to the button that opened the menu
                var returnHere = TvFocus.IsWithin(Stack(menu));
                slot[0]!.Dispose();
                slot[0] = null;
                if (returnHere)
                    menu.Dispatcher.Dispatch(() => TvFocus.Focus(MainFab(menu)));
            }
        }
        menu.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FabMenu.IsOpen))
                Update();
        };
        menu.HandlerChanged += (_, _) => Update();
    }

    public static void Adapt(Fab fab)
    {
        if (!First(fab))
            return;
        // a FabMenu sizes its own button through FabSize
        if (!InFabMenu(fab))
            Default(fab, Fab.SizeProperty, 80d);
        Default(fab, Fab.IconSizeProperty, 36d);
        Default(fab, Fab.FontSizeProperty, 28d);
    }

    static bool InFabMenu(Element element)
    {
        for (var parent = element.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is FabMenu)
                return true;
        }
        return false;
    }

    public static void Adapt(FabMenuItem item)
    {
        if (!First(item))
            return;
        Default(item, FabMenuItem.SizeProperty, 64d);
        Default(item, FabMenuItem.IconSizeProperty, 30d);
        Default(item, FabMenuItem.FontSizeProperty, 26d);
    }

    // ── ShinyNavBar ─────────────────────────────────────────────────────

    /// <summary>
    /// The bar's contents sit inside the title-safe area (the gutters and the top overscan) and get 10-foot sizes: a
    /// taller bar, bigger icons and title.
    /// </summary>
    public static void Adapt(ShinyNavBar bar)
    {
        if (!First(bar))
            return;

        var tv = TvTheme.Current;
        Default(bar, ShinyNavBar.BarHeightProperty, 150d);
        Default(bar, ShinyNavBar.BarPaddingProperty, new Thickness(tv.Gutter - 16, 50, tv.Gutter - 16, 0));
        Default(bar, ShinyNavBar.IconSizeProperty, 40d);
        Default(bar, ShinyNavBar.TitleFontSizeProperty, 40d);
        Default(bar, ShinyNavBar.ItemSpacingProperty, 16d);
    }
}
