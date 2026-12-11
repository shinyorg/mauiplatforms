using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using UIKit;
using FloatingPanelView = Shiny.Maui.Controls.FloatingPanel.FloatingPanel;
using OverlayHostView = Shiny.Maui.Controls.FloatingPanel.OverlayHost;
using Shiny.Maui.Controls.Flyout;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptPanels(IView view)
    {
        switch (view)
        {
            // the page's panel host stops hiding the page from the focus engine while nothing in it is shown
            case OverlayHostView host:
                TvPanels.Attach(host);
                break;

            // an open sheet keeps the focus; Menu closes it
            case FloatingPanelView panel:
                TvPanels.Attach(panel);
                break;

            // an expanded flyout keeps the focus; Menu collapses it
            case FlyoutPanel flyout:
                TvPanels.Attach(flyout);
                break;

            // a running tour keeps the focus on its callout: Select moves on, Menu skips the rest
            case Walkthrough tour:
                TvWalkthroughs.Attach(tour);
                break;
        }
    }
}

/// <summary>
/// Shiny's panels on the Siri Remote: the OverlayHost of a ShinyContentPage, FloatingPanel (bottom and top sheets,
/// and the panel a DurationPicker opens) and FlyoutPanel.
/// </summary>
/// <remarks>
/// <para>
/// OverlayHost is a full-page grid over the page's content, input transparent with its children not. The backend
/// keeps such a layout hit-testable, and the focus engine treats a hit-testable view on top as covering what is under
/// it: on a ShinyContentPage the remote could only reach the view focused in code. The host now takes input only
/// while one of its children (the backdrop, the loading overlay, a panel) is visible.
/// </para>
/// <para>
/// While a sheet is open, or a flyout is expanded over the page, the focus is trapped in it (the page and the
/// backdrop or scrim stop taking it), moves into it as it opens and goes back where it was when it closes. Menu
/// closes the sheet (a locked one too: on TV Menu is the way out) or returns the flyout to its collapsed state.
/// </para>
/// </remarks>
static class TvPanels
{
    static readonly ConditionalWeakTable<VisualElement, object> Attached = new();
    static readonly ConditionalWeakTable<VisualElement, IDisposable> Traps = new();

    // ── OverlayHost ─────────────────────────────────────────────────────

    public static void Attach(OverlayHostView host)
    {
        if (!Attached.TryAdd(host, new object()))
            return;
        foreach (var child in host.Children.OfType<VisualElement>())
            Watch(host, child);
        host.ChildAdded += (_, e) =>
        {
            if (e.Element is VisualElement child)
                Watch(host, child);
            Update(host);
        };
        host.ChildRemoved += (_, _) => Update(host);
        host.HandlerChanged += (_, _) => Update(host);
        Update(host);
    }

    static void Watch(OverlayHostView host, VisualElement child) =>
        child.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(VisualElement.IsVisible))
                Update(host);
        };

    static void Update(OverlayHostView host)
    {
        if (host.Handler?.PlatformView is UIView view)
            view.UserInteractionEnabled = host.Children.OfType<VisualElement>().Any(c => c.IsVisible);
    }

    // ── FloatingPanel ───────────────────────────────────────────────────

    public static void Attach(FloatingPanelView panel)
    {
        if (!Attached.TryAdd(panel, new object()))
            return;

        // the trap is released before Shiny starts closing, so its backdrop goes back to ignoring input as Shiny says
        panel.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(FloatingPanelView.IsOpen) && panel.IsOpen)
                Release(panel);
        };
        panel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FloatingPanelView.IsOpen) && panel.IsOpen)
                Trap(panel, () => panel.IsOpen = false);
        };
        panel.HandlerChanged += (_, _) =>
        {
            if (panel.Handler == null)
                Release(panel);
            else if (panel.IsOpen)
                Trap(panel, () => panel.IsOpen = false);
        };
        if (panel.IsOpen)
            Trap(panel, () => panel.IsOpen = false);
    }

    // ── FlyoutPanel ─────────────────────────────────────────────────────

    public static void Attach(FlyoutPanel flyout)
    {
        if (!Attached.TryAdd(flyout, new object()))
            return;

        void Update()
        {
            // a docked panel (Push) is part of the page; one that slides over it is modal while expanded
            var modal = flyout.State == FlyoutPanelState.Expanded && (flyout.Presentation != FlyoutPresentation.Push || flyout.HasScrim);
            if (modal && flyout.Handler != null)
                Trap(flyout, () => flyout.State = flyout.CollapsedState);
            else
                Release(flyout);
        }
        flyout.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FlyoutPanel.State))
                Update();
        };
        flyout.HandlerChanged += (_, _) => Update();
        Update();
    }

    // ── shared ──────────────────────────────────────────────────────────

    /// <summary>Traps the focus in <paramref name="view"/> once it has its native view; Menu runs <paramref name="close"/>.</summary>
    public static void Trap(VisualElement view, Action close)
    {
        if (Traps.TryGetValue(view, out _) || view.Handler == null)
            return;

        // a panel's content gets its native views as it opens: trapped any sooner, the trap finds nothing to focus
        // and parks the focus on a stand-in. Until the trap takes over, a Menu catcher closes the panel (Menu pressed
        // right after Select would otherwise leave the app).
        var pending = new PendingTrap { Catcher = TvMenuCatcher.Catch(close) };
        Traps.Add(view, pending);
        view.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(120), () =>
        {
            if (pending.Released)
                return;
            pending.Trap = TvFocusTrap.Activate(view, () =>
            {
                close();
                return true;
            });
            pending.Catcher?.Dispose();
            pending.Catcher = null;
        });
    }

    sealed class PendingTrap : IDisposable
    {
        public IDisposable? Trap;
        public IDisposable? Catcher;
        public bool Released;

        public void Dispose()
        {
            Released = true;
            Catcher?.Dispose();
            Trap?.Dispose();
        }
    }

    public static void Release(VisualElement view)
    {
        if (!Traps.TryGetValue(view, out var trap))
            return;
        Traps.Remove(view);
        trap.Dispose();
    }
}

/// <summary>
/// Takes Menu at the root (a press no focused view took) and runs an action instead of leaving the app, for the moment
/// between a panel opening and its focus trap starting.
/// </summary>
sealed class TvMenuCatcher : IDisposable
{
    readonly Action onMenu;
    bool disposed;

    TvMenuCatcher(Action onMenu)
    {
        this.onMenu = onMenu;
        TvRemote.Pressed += OnPressed;
    }

    public static IDisposable Catch(Action onMenu) => new TvMenuCatcher(onMenu);

    void OnPressed(object? sender, RemoteButtonEventArgs e)
    {
        if (disposed || e.Button != RemoteButton.Menu)
            return;
        e.Handled = true;
        if (e.IsDown)
            onMenu();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        TvRemote.Pressed -= OnPressed;
    }
}

/// <summary>
/// Shiny's <see cref="Walkthrough"/> on the Siri Remote. Its callout's Skip, Back and Next are tappable labels in a
/// page layer, which the layer adapter (<see cref="TvOverlayLayers"/>) left without input, so the remote could not
/// reach them and the tour could not be left. While the tour runs the layer takes input, the focus is trapped in the
/// callout and lands on Next at each step (Select moves on, Left and Right reach Back and Skip), and Menu skips the
/// rest of the tour. The links turn white like tvOS buttons under the focus, and the callout is sized for 10 feet.
/// </summary>
static class TvWalkthroughs
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "callout")]
    static extern ref TooltipBubble? Callout(Walkthrough tour);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "nextLabel")]
    static extern ref Label? NextLabel(Walkthrough tour);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "backLabel")]
    static extern ref Label? BackLabel(Walkthrough tour);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "skipLabel")]
    static extern ref Label? SkipLabel(Walkthrough tour);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "counterLabel")]
    static extern ref Label? CounterLabel(Walkthrough tour);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_TitleLabel")]
    static extern Label TitleLabel(TooltipBubble bubble);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_TextLabel")]
    static extern Label TextLabel(TooltipBubble bubble);

    sealed class Run
    {
        public IDisposable? Trap;
        public IDisposable? Catcher;
        public TooltipBubble? Callout;
        public Layout? Layer;
    }

    static readonly ConditionalWeakTable<Walkthrough, Run> Runs = new();

    public static void Attach(Walkthrough tour)
    {
        if (Runs.TryGetValue(tour, out _))
            return;
        var run = new Run();
        Runs.Add(tour, run);

        if (!tour.IsSet(Walkthrough.MaxCalloutWidthProperty))
            tour.MaxCalloutWidth = 760;

        tour.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Walkthrough.IsRunning) && !tour.IsRunning)
                End(run);
        };
        // each step rebuilds what the callout shows: size it, then put the focus on Next once it is visible
        tour.StepChanged += (_, _) => tour.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(50), () => Step(tour, run));
        tour.Started += (_, _) =>
        {
            // until the callout is up and trapped, Menu skips the tour rather than leaving the app
            run.Catcher ??= TvMenuCatcher.Catch(tour.Skip);
            tour.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(50), () => Step(tour, run));
        };
    }

    static void Step(Walkthrough tour, Run run)
    {
        if (!tour.IsRunning || Callout(tour) is not { } callout)
            return;

        var tv = TvTheme.Current;
        TitleLabel(callout).FontSize = tv.SubtitleSize;
        TextLabel(callout).FontSize = tv.BodySize;
        if (CounterLabel(tour) is { } counter)
            counter.FontSize = tv.CaptionSize;
        // Shiny re-tints the links each step: a link that kept the focus keeps its focused look
        foreach (var link in new[] { SkipLabel(tour), BackLabel(tour), NextLabel(tour) }.OfType<Label>())
        {
            StyleLink(link);
            if (TvFocus.IsWithin(link))
                ShowFocus(link, true);
        }

        if (!ReferenceEquals(run.Callout, callout))
        {
            run.Trap?.Dispose();
            run.Trap = null;
            run.Callout = callout;
        }

        // the callout's layer has no buttons, so the layer adapter left it ignoring input
        if (callout.Parent is Layout layer)
        {
            run.Layer = layer;
            TvOverlayLayers.TakeInputWhile(layer, () => tour.IsRunning);
        }

        run.Trap ??= TvFocusTrap.Activate(callout, () =>
        {
            tour.Skip();
            return true;
        });
        run.Catcher?.Dispose();
        run.Catcher = null;
        FocusNext(tour, 0);
    }

    // the callout fades in (the focus engine skips an invisible view): try until Next takes the focus
    static void FocusNext(Walkthrough tour, int attempt)
    {
        tour.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(attempt == 0 ? 150 : 120), () =>
        {
            if (!tour.IsRunning || NextLabel(tour) is not { } next)
                return;
            if (!TvFocus.Focus(next) && attempt < 10)
                FocusNext(tour, attempt + 1);
        });
    }

    static readonly ConditionalWeakTable<Label, object> Links = new();

    // a link is a pill that turns white with dark text under the focus, like a tvOS button
    static void StyleLink(Label link)
    {
        link.FontSize = TvTheme.Current.BodySize;
        if (!Links.TryAdd(link, new object()))
            return;
        link.Padding = new Thickness(22, 10);
        TvFocus.SetEffect(link, TvFocusEffect.Scale);
        TvFocus.SetScale(link, 1.08);
        void Round()
        {
            if (link.Handler?.PlatformView is UIView native)
            {
                native.Layer.CornerRadius = 12;
                native.ClipsToBounds = true;
            }
        }
        link.HandlerChanged += (_, _) => Round();
        Round();

        Links.AddOrUpdate(link, new FocusWatcher(link, focused => ShowFocus(link, focused)));
    }

    static readonly ConditionalWeakTable<Label, Color> RestingColors = new();

    static void ShowFocus(Label link, bool focused)
    {
        if (focused)
        {
            if (link.TextColor != TvTheme.Current.OnFocused)
                RestingColors.AddOrUpdate(link, link.TextColor);
            link.BackgroundColor = TvTheme.Current.Focused;
            link.TextColor = TvTheme.Current.OnFocused;
        }
        else
        {
            link.BackgroundColor = Colors.Transparent;
            if (RestingColors.TryGetValue(link, out var resting))
                link.TextColor = resting;
        }
    }

    static void End(Run run)
    {
        run.Catcher?.Dispose();
        run.Catcher = null;
        run.Trap?.Dispose();
        run.Trap = null;
        run.Callout = null;
        if (run.Layer is { } layer)
            TvOverlayLayers.Refresh(layer);
        run.Layer = null;
    }
}
