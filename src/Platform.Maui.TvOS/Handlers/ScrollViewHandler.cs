using CoreGraphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

public partial class ScrollViewHandler : TvOSViewHandler<IScrollView, UIScrollView>
{
    public static readonly IPropertyMapper<IScrollView, ScrollViewHandler> Mapper =
        new PropertyMapper<IScrollView, ScrollViewHandler>(ViewMapper)
        {
            [nameof(IScrollView.HorizontalScrollBarVisibility)] = MapHorizontalScrollBarVisibility,
            [nameof(IScrollView.VerticalScrollBarVisibility)] = MapVerticalScrollBarVisibility,
            [nameof(IScrollView.Orientation)] = MapOrientation,
            [nameof(IScrollView.ContentSize)] = MapContentSize,
            [nameof(IContentView.Content)] = MapContent,
        };

    public static readonly CommandMapper<IScrollView, ScrollViewHandler> CommandMapper =
        new(ViewCommandMapper)
        {
            [nameof(IScrollView.RequestScrollTo)] = MapRequestScrollTo,
        };

    public ScrollViewHandler() : base(Mapper, CommandMapper)
    {
    }

    /// <summary>ScrollToAsync: moves the content offset (clamped to the content) and completes when the scroll ends.</summary>
    public static void MapRequestScrollTo(ScrollViewHandler handler, IScrollView scrollView, object? args)
    {
        if (args is not ScrollToRequest request || handler.PlatformView is not { } platform)
            return;

        var maxX = Math.Max(0, (double)(platform.ContentSize.Width - platform.Bounds.Width));
        var maxY = Math.Max(0, (double)(platform.ContentSize.Height - platform.Bounds.Height));
        var target = new CGPoint(Math.Clamp(request.HorizontalOffset, 0, maxX), Math.Clamp(request.VerticalOffset, 0, maxY));
        var moves = Math.Abs((double)(target.X - platform.ContentOffset.X)) > 0.5 || Math.Abs((double)(target.Y - platform.ContentOffset.Y)) > 0.5;
        platform.SetContentOffset(target, !request.Instant && moves);
        if (request.Instant || !moves)
        {
            handler.ReportOffset();
            scrollView.ScrollFinished();
        }
    }

    void ReportOffset()
    {
        if (VirtualView is not { } view || PlatformView is not { } platform)
            return;
        view.HorizontalOffset = platform.ContentOffset.X;
        view.VerticalOffset = platform.ContentOffset.Y;
    }

    protected override UIScrollView CreatePlatformView()
    {
        return new TvOSScrollView { LayoutContent = () => LayoutContent(new Rect(0, 0, (double)PlatformView.Bounds.Width, (double)PlatformView.Bounds.Height)) };
    }

    protected override void ConnectHandler(UIScrollView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.Scrolled += OnScrolled;
        platformView.DecelerationEnded += OnDecelerationEnded;
        platformView.ScrollAnimationEnded += OnDecelerationEnded;
    }

    protected override void DisconnectHandler(UIScrollView platformView)
    {
        platformView.Scrolled -= OnScrolled;
        platformView.DecelerationEnded -= OnDecelerationEnded;
        platformView.ScrollAnimationEnded -= OnDecelerationEnded;
        base.DisconnectHandler(platformView);
    }

    // ScrollX / ScrollY and the Scrolled event follow the offset (the focus engine scrolls too)
    void OnScrolled(object? sender, EventArgs e) => ReportOffset();

    void OnDecelerationEnded(object? sender, EventArgs e)
    {
        VirtualView?.ScrollFinished();
    }

    // UIScrollView.SizeThatFits answers with its current bounds, so a ScrollView measured without a height (one nested
    // in a stack, like TimelineView's own scroller) came back 0 x 0 and was never laid out again. Measure the content
    // instead, unconstrained along the scroll axis, and take as much of the constraint as it needs.
    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        if (VirtualView?.PresentedContent is not IView content || content.Handler == null)
            return base.GetDesiredSize(widthConstraint, heightConstraint);

        var orientation = VirtualView.Orientation;
        var scrollsHorizontally = orientation is ScrollOrientation.Horizontal or ScrollOrientation.Both;
        var scrollsVertically = orientation is ScrollOrientation.Vertical or ScrollOrientation.Both;
        var contentSize = content.Measure(
            scrollsHorizontally ? double.PositiveInfinity : widthConstraint,
            scrollsVertically ? double.PositiveInfinity : heightConstraint);

        var width = Explicit(VirtualView.Width) ? VirtualView.Width : Math.Min(contentSize.Width, widthConstraint);
        var height = Explicit(VirtualView.Height) ? VirtualView.Height : Math.Min(contentSize.Height, heightConstraint);
        width = Math.Max(Explicit(VirtualView.MinimumWidth) ? VirtualView.MinimumWidth : 0, width);
        height = Math.Max(Explicit(VirtualView.MinimumHeight) ? VirtualView.MinimumHeight : 0, height);
        return new Size(width, height);
    }

    static bool Explicit(double value) => !double.IsNaN(value) && value >= 0;

    public override void PlatformArrange(Rect rect)
    {
        base.PlatformArrange(rect);
        LayoutContent(rect);
    }

    void LayoutContent(Rect rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        if (VirtualView?.PresentedContent is IView content && content.Handler != null)
        {
            var orientation = VirtualView.Orientation;

            // Measure the content with appropriate constraints based on scroll orientation
            double measureWidth = orientation == ScrollOrientation.Horizontal || orientation == ScrollOrientation.Both
                ? double.PositiveInfinity
                : rect.Width;

            double measureHeight = orientation == ScrollOrientation.Vertical || orientation == ScrollOrientation.Both
                ? double.PositiveInfinity
                : rect.Height;

            var contentSize = content.Measure(measureWidth, measureHeight);

            var arrangeWidth = orientation == ScrollOrientation.Vertical
                ? rect.Width
                : Math.Max(rect.Width, contentSize.Width);

            var arrangeHeight = orientation == ScrollOrientation.Horizontal
                ? rect.Height
                : Math.Max(rect.Height, contentSize.Height);

            content.Arrange(new Rect(0, 0, arrangeWidth, arrangeHeight));
            PlatformView.ContentSize = new CGSize(arrangeWidth, arrangeHeight);
        }
    }

    public static void MapContent(ScrollViewHandler handler, IScrollView scrollView)
    {
        if (handler.PlatformView == null || handler.MauiContext == null)
            return;

        // Clear existing content
        foreach (var subview in handler.PlatformView.Subviews)
            subview.RemoveFromSuperview();

        if (scrollView.PresentedContent is IView content)
        {
            var platformView = content.ToTvOSPlatform(handler.MauiContext);
            handler.PlatformView.AddSubview(platformView);
        }
    }

    public static void MapHorizontalScrollBarVisibility(ScrollViewHandler handler, IScrollView scrollView)
    {
        handler.PlatformView.ShowsHorizontalScrollIndicator = scrollView.HorizontalScrollBarVisibility != ScrollBarVisibility.Never;
    }

    public static void MapVerticalScrollBarVisibility(ScrollViewHandler handler, IScrollView scrollView)
    {
        handler.PlatformView.ShowsVerticalScrollIndicator = scrollView.VerticalScrollBarVisibility != ScrollBarVisibility.Never;
    }

    public static void MapOrientation(ScrollViewHandler handler, IScrollView scrollView)
    {
        var orientation = scrollView.Orientation;
        handler.PlatformView.AlwaysBounceHorizontal =
            orientation == ScrollOrientation.Horizontal || orientation == ScrollOrientation.Both;
        handler.PlatformView.AlwaysBounceVertical =
            orientation == ScrollOrientation.Vertical || orientation == ScrollOrientation.Both;
    }

    public static void MapContentSize(ScrollViewHandler handler, IScrollView scrollView)
    {
        var contentSize = scrollView.ContentSize;
        handler.PlatformView.ContentSize = new CGSize(contentSize.Width, contentSize.Height);
    }
}

/// <summary>
/// The ScrollView's platform view. Content that changes size after the first layout (rows added to a stack inside it)
/// invalidates up to here with SetNeedsLayout, but nothing above re-runs MAUI layout for a ScrollView whose own frame
/// didn't change: it measures and arranges its content again on every layout pass instead.
/// </summary>
public class TvOSScrollView : UIScrollView
{
    public Action? LayoutContent { get; set; }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        LayoutContent?.Invoke();
    }
}
