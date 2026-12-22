using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// FlyoutPage as a side menu the focus engine opens (<see cref="TvOSFlyoutView"/>): moving the focus left past the
/// detail's leftmost item, or pressing Menu with nothing to go back to, opens the flyout over the detail; moving the
/// focus back right, or the app setting <see cref="FlyoutPage.IsPresented"/> to false after an item is chosen, closes it.
/// </summary>
/// <remarks>
/// <see cref="FlyoutLayoutBehavior.Split"/> and <see cref="FlyoutLayoutBehavior.SplitOnLandscape"/> (a TV is always
/// landscape) dock the flyout beside the detail; every other behavior is the overlay. <see cref="FlyoutPage.IsGestureEnabled"/>
/// set to false keeps the focus from opening it (Menu and IsPresented still do).
/// </remarks>
public partial class FlyoutPageHandler : TvOSViewHandler<IFlyoutView, TvOSFlyoutView>
{
    public static readonly IPropertyMapper<IFlyoutView, FlyoutPageHandler> Mapper =
        new PropertyMapper<IFlyoutView, FlyoutPageHandler>(ViewMapper)
        {
            [nameof(IFlyoutView.Flyout)] = MapFlyout,
            [nameof(IFlyoutView.Detail)] = MapDetail,
            [nameof(IFlyoutView.IsPresented)] = MapIsPresented,
            [nameof(FlyoutPage.FlyoutLayoutBehavior)] = MapLayout,
            [nameof(FlyoutPage.IsGestureEnabled)] = MapLayout,
            [nameof(IFlyoutView.FlyoutWidth)] = MapLayout,
            [nameof(IView.Background)] = MapBackground,
        };

    public FlyoutPageHandler() : base(Mapper)
    {
    }

    // The page while the handler is connected, else null: the view's callbacks can run after a disconnect (a focus
    // update already queued), and VirtualView throws then.
    IFlyoutView? Connected => ((IElementHandler)this).VirtualView as IFlyoutView;

    FlyoutPage? FlyoutPage => Connected as FlyoutPage;

    bool Docked => FlyoutPage?.FlyoutLayoutBehavior is FlyoutLayoutBehavior.Split or FlyoutLayoutBehavior.SplitOnLandscape;

    protected override TvOSFlyoutView CreatePlatformView() => new()
    {
        PresentationRequested = OnPresentationRequested,
        PaneLayout = OnPaneLayout,
        DetailLayout = OnDetailLayout,
    };

    protected override void ConnectHandler(TvOSFlyoutView platformView)
    {
        base.ConnectHandler(platformView);
        AllowPresentationChanges();
    }

    protected override void DisconnectHandler(TvOSFlyoutView platformView)
    {
        platformView.PresentationRequested = null;
        platformView.PaneLayout = null;
        platformView.DetailLayout = null;
        base.DisconnectHandler(platformView);
    }

    // FlyoutPage recomputes CanChangeIsPresented from the device idiom and orientation (OnAppearing and when its
    // layout behavior changes) and then rejects IsPresented changes. This handler knows whether the flyout is docked:
    // an overlay can always be opened and closed, a docked flyout is always presented.
    void AllowPresentationChanges()
    {
        if (Connected is IFlyoutPageController controller)
            controller.CanChangeIsPresented = !Docked;
    }

    void OnPresentationRequested(bool open)
    {
        if (Connected is not { } view || Docked)
            return;
        AllowPresentationChanges();
        view.IsPresented = open;
    }

    void OnPaneLayout(CGRect bounds)
    {
        if (Connected?.Flyout is not { } flyout || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        flyout.Measure((double)bounds.Width, (double)bounds.Height);
        flyout.Arrange(new Rect(0, 0, (double)bounds.Width, (double)bounds.Height));
    }

    void OnDetailLayout(CGRect bounds)
    {
        if (Connected?.Detail is not { } detail || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        // the platform may have reset it since the last change (OnAppearing)
        AllowPresentationChanges();
        detail.Measure((double)bounds.Width, (double)bounds.Height);
        detail.Arrange(new Rect(0, 0, (double)bounds.Width, (double)bounds.Height));
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
        new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

    public static void MapFlyout(FlyoutPageHandler handler, IFlyoutView view)
    {
        if (handler.MauiContext == null)
            return;
        handler.PlatformView.SetFlyout(view.Flyout?.ToTvOSPlatform(handler.MauiContext));
    }

    public static void MapDetail(FlyoutPageHandler handler, IFlyoutView view)
    {
        if (handler.MauiContext == null)
            return;
        handler.PlatformView.SetDetail(view.Detail?.ToTvOSPlatform(handler.MauiContext));
    }

    public static void MapIsPresented(FlyoutPageHandler handler, IFlyoutView view) =>
        handler.PlatformView.SetPresented(view.IsPresented);

    public static void MapLayout(FlyoutPageHandler handler, IFlyoutView view)
    {
        var docked = handler.Docked;
        handler.PlatformView.PaneWidth = view.FlyoutWidth;
        handler.PlatformView.Configure(enabled: true, docked: docked, edgeOpens: handler.FlyoutPage?.IsGestureEnabled != false);

        // MAUI's semantics: a docked flyout is presented and can't be dismissed
        if (docked && handler.VirtualView is IFlyoutPageController controller && !view.IsPresented)
        {
            controller.CanChangeIsPresented = true;
            view.IsPresented = true;
        }
        handler.AllowPresentationChanges();
    }

    public static void MapBackground(FlyoutPageHandler handler, IFlyoutView view) =>
        TvOSBackground.Apply(handler.PlatformView, view.Background);
}
