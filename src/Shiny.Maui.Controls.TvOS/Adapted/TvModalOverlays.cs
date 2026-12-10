using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's overlay services over a modal page. In 3.1.1 the toaster (<c>ToastManager.GetOrCreateOverlay</c>), the
/// dialog service (<c>DialogManager.GetOrCreateOverlay</c>), confetti (<c>ConfettiHost.FireAsync</c> through
/// <c>PageOverlay.CurrentPage</c>) and the progress line (<c>ProgressLineService.EnsureAttached</c>, the same) all
/// take <c>Application.Current.Windows[0].Page</c> and walk Navigation/Tabbed/Flyout/Shell pages down to a leaf
/// ContentPage; none of them reads the modal stack, and none takes a host. So with a modal up they add their layer to
/// the page underneath, which the tvOS backend draws below the modal with user interaction off: nothing shows, and a
/// dialog can't be answered.
/// </summary>
/// <remarks>
/// Shiny's layers stay where Shiny put them (its own bookkeeping - removing a dialog from the layer it captured, the
/// progress line re-checking its layer every tick - keeps working); only their native views move. While a modal is
/// up, each service layer of the page underneath is drawn in the topmost modal's container, above the modal page,
/// and goes back under the page when the modal closes. A layer arranges its own children in its own bounds, so
/// toasts, dialogs and confetti lay out and animate as usual, and the focus engine (and TvFocusTrap) sees them in
/// the modal.
/// </remarks>
static class TvModalOverlays
{
    // Shiny's service layers, found by the marks PageOverlay.GetOrCreateLayer puts on every layer (input transparent,
    // children not) and their z-index from PageOverlay.Layers (internal in 3.1.1): the progress line (8450), toasts
    // (9999), dialogs (10000) and confetti (10800). Page chrome (a docked tab bar, tooltips) stays on its page.
    static readonly HashSet<int> ServiceLayerZ = [8_450, 9_999, 10_000, 10_800];

    static readonly ConditionalWeakTable<Window, Relay> Relays = new();

    public static void Attach(Window window)
    {
        if (!Relays.TryGetValue(window, out _))
            Relays.Add(window, new Relay(window));
    }

    static bool IsServiceLayer(Element element) =>
        element is Layout { InputTransparent: true, CascadeInputTransparent: false } layer && ServiceLayerZ.Contains(layer.ZIndex);

    // the page Shiny's services pick: PageOverlay.LeafPage / ToastManager.GetLeafPage
    static ContentPage? Leaf(Page? page) => page switch
    {
        ContentPage content => content,
        NavigationPage nav when nav.CurrentPage is not null => Leaf(nav.CurrentPage),
        Shell shell when shell.CurrentPage is not null => Leaf(shell.CurrentPage),
        TabbedPage tabs when tabs.CurrentPage is not null => Leaf(tabs.CurrentPage),
        FlyoutPage flyout when flyout.Detail is not null => Leaf(flyout.Detail),
        _ => null,
    };

    sealed class Relay
    {
        readonly WeakReference<Window> owner;
        readonly HashSet<Layout> watchedLayers = [];
        readonly List<WeakReference<Layout>> moved = [];
        ContentPage? page;
        Layout? root;

        public Relay(Window window)
        {
            owner = new WeakReference<Window>(window);
            window.ModalPushed += (_, _) => Refresh();
            window.ModalPopped += (_, _) => Refresh();
            window.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Window.Page))
                    Refresh();
            };
        }

        /// <summary>The native view of the topmost modal's container, or null with no modal up.</summary>
        UIView? Host()
        {
            if (!owner.TryGetTarget(out var window) || window.Navigation.ModalStack.Count == 0)
                return null;
            if (window.Navigation.ModalStack[^1].Handler?.PlatformView is not UIView modal)
                return null;
            return modal.Superview ?? modal;
        }

        void Refresh() => Refresh(retry: true);

        void Refresh(bool retry)
        {
            owner.TryGetTarget(out var window);
            var host = Host();
            if (host == null)
            {
                Restore();
                Watch(null);

                // a modal whose native view isn't there yet: look again once the backend has presented it
                if (retry && window is { Navigation.ModalStack.Count: > 0 })
                    window.Dispatcher.Dispatch(() => Refresh(retry: false));
                return;
            }

            Watch(Leaf(window?.Page));
            foreach (var layer in watchedLayers.ToList())
                Move(layer, host);
        }

        void Watch(ContentPage? next)
        {
            if (!ReferenceEquals(next, page))
            {
                if (page != null)
                    page.PropertyChanged -= OnPagePropertyChanged;
                page = next;
                if (page != null)
                    page.PropertyChanged += OnPagePropertyChanged;
            }
            WatchRoot(page?.Content as Layout);
        }

        void WatchRoot(Layout? next)
        {
            if (ReferenceEquals(next, root))
                return;
            if (root != null)
                root.ChildAdded -= OnRootChildAdded;
            foreach (var layer in watchedLayers)
                layer.ChildAdded -= OnLayerChildAdded;
            watchedLayers.Clear();

            root = next;
            if (root == null)
                return;
            root.ChildAdded += OnRootChildAdded;
            foreach (var layer in root.Children.OfType<Layout>().Where(IsServiceLayer))
                WatchLayer(layer);
        }

        void WatchLayer(Layout layer)
        {
            if (watchedLayers.Add(layer))
                layer.ChildAdded += OnLayerChildAdded;
        }

        // Shiny wraps the page's content in its overlay root the first time it needs one
        void OnPagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ContentPage.Content))
                WatchRoot(page?.Content as Layout);
        }

        void OnRootChildAdded(object? sender, ElementEventArgs e)
        {
            if (!IsServiceLayer(e.Element))
                return;
            var layer = (Layout)e.Element;
            WatchLayer(layer);
            if (Host() is { } host)
                Move(layer, host);
        }

        // a toast, dialog or confetti canvas arrives: its layer moves before the view lays out or takes the focus
        void OnLayerChildAdded(object? sender, ElementEventArgs e)
        {
            if (sender is Layout layer && Host() is { } host)
                Move(layer, host);
        }

        void Move(Layout layer, UIView host)
        {
            if (layer.Handler?.PlatformView is not UIView view || ReferenceEquals(view.Superview, host))
                return;

            host.AddSubview(view);
            view.Frame = host.Bounds;
            if (!moved.Any(w => w.TryGetTarget(out var l) && ReferenceEquals(l, layer)))
                moved.Add(new WeakReference<Layout>(layer));

            // stacked as Shiny orders them: confetti over dialogs over toasts over the progress line
            foreach (var other in Live().Where(l => l.Handler?.PlatformView is UIView v && ReferenceEquals(v.Superview, host)).OrderBy(l => l.ZIndex))
                host.BringSubviewToFront((UIView)other.Handler!.PlatformView!);
        }

        IEnumerable<Layout> Live()
        {
            moved.RemoveAll(w => !w.TryGetTarget(out _));
            return moved.Select(w => w.TryGetTarget(out var l) ? l : null).OfType<Layout>().ToList();
        }

        // back under the page they belong to, above its content
        void Restore()
        {
            foreach (var layer in Live().OrderBy(l => l.ZIndex))
            {
                if (layer.Handler?.PlatformView is UIView view && (layer.Parent as VisualElement)?.Handler?.PlatformView is UIView parent)
                {
                    parent.AddSubview(view);
                    parent.SetNeedsLayout();
                }
            }
            moved.Clear();
        }
    }
}
