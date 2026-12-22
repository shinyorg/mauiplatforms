using CoreGraphics;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>
/// A detail with a side menu, driven by the focus engine: FlyoutPage's flyout and Shell's flyout both use it.
/// </summary>
/// <remarks>
/// <para><b>Docked</b> (<see cref="Configure"/>): the menu sits beside the detail and focus moves between them freely.</para>
/// <para><b>Overlay</b>: the menu is closed, off-screen. Moving the focus left past the detail's leftmost item, or
/// pressing Menu where nothing inside the detail takes it (a NavigationPage with nothing to go back to), asks to open it
/// (<see cref="PresentationRequested"/>); it slides in over the dimmed detail and takes the focus. Moving the focus back
/// right into the detail asks to close it, as does choosing an item (the owner's job). Menu with the menu open is left
/// to the system, so it still leaves the app from the root, as tvOS requires.</para>
/// <para>The owner decides: it answers <see cref="PresentationRequested"/> by calling <see cref="SetPresented"/> (or
/// not). A request to open that isn't granted sends the focus back to where it was.</para>
/// </remarks>
public class TvOSFlyoutView : UIView
{
    // UIKit can hand back this view after its managed wrapper is gone (a Superview lookup); recreate the wrapper
    // rather than throw
    protected TvOSFlyoutView(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        _detailHost = new UIView();
        _pane = new UIView();
        _paneHost = new UIView();
        _paneBlur = new UIVisualEffectView();
        _dim = new UIView();
        _edge = new FlyoutEdgeView();
    }

    /// <summary>The default width of the menu, in points, when the owner gives none.</summary>
    public const double DefaultPaneWidth = 560;

    const double AnimationDuration = 0.25;

    readonly UIView _detailHost;
    readonly UIView _pane;
    readonly UIView _paneHost;
    readonly UIVisualEffectView _paneBlur;
    readonly UIView _dim;
    readonly FlyoutEdgeView _edge;
    UIView? _flyout;
    UIView? _detail;
    WeakReference<UIView>? _detailFocus;
    bool _presented;
    bool _docked;
    bool _enabled = true;
    bool _edgeOpens = true;
    bool _handledMenu;

    public TvOSFlyoutView()
    {
        BackgroundColor = UIColor.Clear;

        _detailHost = new UIView { BackgroundColor = UIColor.Clear };
        _dim = new UIView
        {
            BackgroundColor = UIColor.FromWhiteAlpha(0, 0.55f),
            Alpha = 0,
            UserInteractionEnabled = false,
        };
        _paneBlur = new UIVisualEffectView(UIBlurEffect.FromStyle(UIBlurEffectStyle.Dark));
        _paneHost = new UIView { BackgroundColor = UIColor.Clear };
        _pane = new UIView { BackgroundColor = UIColor.Clear, ClipsToBounds = false, Hidden = true };
        _pane.Layer.ShadowColor = UIColor.Black.CGColor;
        _pane.Layer.ShadowOpacity = 0.5f;
        _pane.Layer.ShadowRadius = 40;
        _pane.Layer.ShadowOffset = new CGSize(12, 0);
        _pane.AddSubview(_paneBlur);
        _pane.AddSubview(_paneHost);

        _edge = new FlyoutEdgeView { Entered = OnEdgeEntered };

        AddSubview(_detailHost);
        AddSubview(_dim);
        AddSubview(_edge);
        AddSubview(_pane);
        UpdateState(false);
    }

    /// <summary>The user asked to open (true) or close (false) the menu. Grant it with <see cref="SetPresented"/>.</summary>
    public Action<bool>? PresentationRequested { get; set; }

    /// <summary>Lays out the menu's MAUI content in the given bounds (the menu's own coordinates).</summary>
    public Action<CGRect>? PaneLayout { get; set; }

    /// <summary>Lays out the detail's MAUI content in the given bounds (the detail's own coordinates).</summary>
    public Action<CGRect>? DetailLayout { get; set; }

    /// <summary>The menu's width; <see cref="DefaultPaneWidth"/> when not positive. At most 85% of the view's width.</summary>
    public double PaneWidth { get; set; } = DefaultPaneWidth;

    /// <summary>Whether the menu is open (always, when docked).</summary>
    public bool IsPresented => _enabled && (_docked || _presented);

    /// <summary>Whether the menu is docked beside the detail.</summary>
    public bool IsDocked => _enabled && _docked;

    /// <summary>The view the menu's content goes in.</summary>
    public UIView PaneHost => _paneHost;

    /// <summary>The view the detail goes in.</summary>
    public UIView DetailHost => _detailHost;

    /// <summary>
    /// <paramref name="enabled"/>: whether there is a menu at all. <paramref name="docked"/>: beside the detail rather
    /// than over it. <paramref name="edgeOpens"/>: whether moving the focus left past the detail opens it (Menu always
    /// does).
    /// </summary>
    public void Configure(bool enabled, bool docked, bool edgeOpens)
    {
        if (_enabled == enabled && _docked == docked && _edgeOpens == edgeOpens)
            return;
        _enabled = enabled;
        _docked = docked;
        _edgeOpens = edgeOpens;
        UpdateState(false);
        SetNeedsLayout();
    }

    public void SetFlyout(UIView? view)
    {
        if (_flyout == view)
            return;
        _flyout?.RemoveFromSuperview();
        _flyout = view;
        if (view != null)
        {
            view.Frame = _paneHost.Bounds;
            _paneHost.AddSubview(view);
        }
        SetNeedsLayout();
    }

    public void SetDetail(UIView? view)
    {
        if (_detail == view)
            return;
        _detail?.RemoveFromSuperview();
        _detail = view;
        if (view != null)
        {
            view.Frame = _detailHost.Bounds;
            _detailHost.AddSubview(view);
        }
        SetNeedsLayout();
    }

    /// <summary>Opens or closes the overlay menu. Ignored while docked or disabled.</summary>
    public void SetPresented(bool presented, bool animated = true)
    {
        if (_presented == presented)
            return;
        _presented = presented;
        UpdateState(animated);
    }

    void UpdateState(bool animated)
    {
        var overlay = _enabled && !_docked;
        var open = _enabled && (_docked || _presented);
        var width = (nfloat)CurrentPaneWidth();

        // the edge stands in for the closed menu: the focus engine needs something to move onto
        _edge.Focusable = overlay && !_presented && _edgeOpens;
        _pane.Layer.ShadowOpacity = overlay ? 0.5f : 0;

        if (open)
            _pane.Hidden = false;

        var closedTransform = CGAffineTransform.MakeTranslation(-(width + 60), 0);
        void Apply()
        {
            _pane.Transform = open ? CGAffineTransform.MakeIdentity() : closedTransform;
            _dim.Alpha = overlay && _presented ? 1 : 0;
        }
        void Done()
        {
            // a closed menu takes no focus: hidden, the focus engine skips it
            if (!(_enabled && (_docked || _presented)))
                _pane.Hidden = true;
        }

        if (animated && Window != null)
        {
            UIView.Animate(AnimationDuration, 0, UIViewAnimationOptions.CurveEaseOut | UIViewAnimationOptions.BeginFromCurrentState, Apply, Done);
        }
        else
        {
            Apply();
            Done();
        }

        if (overlay && _presented)
            MoveFocusInto(_paneHost);
        else if (overlay && FocusIsIn(_pane))
            MoveFocusInto(RememberedDetailFocus() ?? _detailHost);
    }

    double CurrentPaneWidth()
    {
        var requested = PaneWidth > 0 ? PaneWidth : DefaultPaneWidth;
        var available = Bounds.Width > 0 ? (double)Bounds.Width : requested / 0.85;
        return Math.Min(requested, available * 0.85);
    }

    void MoveFocusInto(UIView view)
    {
        if (Window == null)
            return;
        CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            if (view.Window != null)
                TvOSFocusSystem.RequestFocus(view);
        });
    }

    UIView? FocusedView => Window?.WindowScene?.FocusSystem?.FocusedItem as UIView;

    bool FocusIsIn(UIView container) => FocusedView is { } focused && focused.IsDescendantOfView(container);

    UIView? RememberedDetailFocus()
    {
        if (_detailFocus?.TryGetTarget(out var view) == true && view.Window != null && view.IsDescendantOfView(_detailHost))
            return view;
        return null;
    }

    void RememberDetailFocus(UIView? view)
    {
        if (view != null && view.IsDescendantOfView(_detailHost))
            _detailFocus = new WeakReference<UIView>(view);
    }

    void OnEdgeEntered(UIView? from)
    {
        RememberDetailFocus(from);
        PresentationRequested?.Invoke(true);
        // not granted: the focus can't stay on the invisible edge
        if (!_presented)
            MoveFocusInto(RememberedDetailFocus() ?? _detailHost);
    }

    public override IUIFocusEnvironment[] PreferredFocusEnvironments
    {
        get
        {
            var preferred = new List<IUIFocusEnvironment>();
            if (_enabled && !_docked && _presented)
                preferred.Add(_paneHost);
            if (RememberedDetailFocus() is { } remembered)
                preferred.Add(remembered);
            preferred.Add(_detail ?? _detailHost);
            return preferred.ToArray();
        }
    }

    // Moving from the open overlay menu into the detail closes the menu instead, and the focus goes back where it was
    // before the menu opened: the nearest view to the menu's right edge (what the focus engine would pick) is rarely it.
    public override bool ShouldUpdateFocus(UIFocusUpdateContext context)
    {
        var from = context.PreviouslyFocusedView;
        var to = context.NextFocusedView;
        if (_enabled && !_docked && _presented && from != null && from.IsDescendantOfView(_pane)
            && to != null && to.IsDescendantOfView(_detailHost))
        {
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => PresentationRequested?.Invoke(false));
            return false;
        }
        return base.ShouldUpdateFocus(context);
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        // Menu that nothing inside the detail took opens the closed overlay menu
        if (IsMenu(presses) && _enabled && !_docked && !_presented && FocusIsIn(_detailHost))
        {
            RememberDetailFocus(FocusedView);
            PresentationRequested?.Invoke(true);
            if (_presented)
            {
                _handledMenu = true;
                return;
            }
        }
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsMenu(presses) && _handledMenu)
        {
            _handledMenu = false;
            return;
        }
        base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsMenu(presses) && _handledMenu)
        {
            _handledMenu = false;
            return;
        }
        base.PressesCancelled(presses, evt);
    }

    static bool IsMenu(NSSet<UIPress> presses) => presses.ToArray().Any(p => p.Type == UIPressType.Menu);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var width = (nfloat)CurrentPaneWidth();
        var docked = _enabled && _docked;
        var detailX = docked ? width : 0;

        _detailHost.Frame = new CGRect(detailX, 0, bounds.Width - detailX, bounds.Height);
        _dim.Frame = _detailHost.Frame;
        _edge.Frame = new CGRect(0, 0, 2, bounds.Height);

        // bounds and center rather than a frame, which is undefined under the closed menu's transform
        _pane.Bounds = new CGRect(0, 0, width, bounds.Height);
        _pane.Center = new CGPoint(width / 2, bounds.Height / 2);
        _pane.Transform = _enabled && (_docked || _presented) ? CGAffineTransform.MakeIdentity()
            : CGAffineTransform.MakeTranslation(-(width + 60), 0);

        _paneBlur.Frame = _pane.Bounds;
        _paneHost.Frame = _pane.Bounds;
        if (_flyout != null)
            _flyout.Frame = _paneHost.Bounds;
        if (_detail != null)
            _detail.Frame = _detailHost.Bounds;

        PaneLayout?.Invoke(_paneHost.Bounds);
        DetailLayout?.Invoke(_detailHost.Bounds);
    }

    /// <summary>A strip along the left edge that the focus moves onto when the closed menu should open.</summary>
    sealed class FlyoutEdgeView : UIView
    {
        public FlyoutEdgeView()
        {
            BackgroundColor = UIColor.Clear;
        }

        public bool Focusable { get; set; }

        public Action<UIView?>? Entered { get; set; }

        public override bool CanBecomeFocused => Focusable;

        public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
        {
            base.DidUpdateFocus(context, coordinator);
            if (context.NextFocusedView == this)
            {
                var from = context.PreviouslyFocusedView;
                // let this focus update finish before the menu takes the focus
                CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => Entered?.Invoke(from));
            }
        }
    }
}
