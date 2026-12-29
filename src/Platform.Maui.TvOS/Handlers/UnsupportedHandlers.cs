using CoreGraphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// A control Apple TV can't show: WebView and HybridWebView (tvOS has no web view), ListView and TableView (obsolete in
/// MAUI; use CollectionView). It draws a dimmed outline naming the control, so the layout around it holds, and logs
/// once per control type, instead of failing with no handler.
/// </summary>
public class UnsupportedViewHandler : TvOSViewHandler<IView, UIView>
{
    public static readonly IPropertyMapper<IView, UnsupportedViewHandler> Mapper =
        new PropertyMapper<IView, UnsupportedViewHandler>(ViewMapper);

    public UnsupportedViewHandler() : base(Mapper)
    {
    }

#pragma warning disable CS0618 // ListView and TableView are obsolete
    string Name => VirtualView switch
    {
        Microsoft.Maui.Controls.HybridWebView => nameof(Microsoft.Maui.Controls.HybridWebView),
        Microsoft.Maui.Controls.WebView => nameof(Microsoft.Maui.Controls.WebView),
        Microsoft.Maui.Controls.ListView => nameof(Microsoft.Maui.Controls.ListView),
        Microsoft.Maui.Controls.TableView => nameof(Microsoft.Maui.Controls.TableView),
        _ => "This control",
    };
#pragma warning restore CS0618

#pragma warning disable CS0618 // ListView and TableView are obsolete: that is the point
    string Reason => VirtualView switch
    {
        Microsoft.Maui.Controls.WebView or Microsoft.Maui.Controls.HybridWebView => "tvOS has no web view",
        Microsoft.Maui.Controls.ListView or Microsoft.Maui.Controls.TableView => "use CollectionView",
        _ => "not supported on Apple TV",
    };
#pragma warning restore CS0618

    protected override UIView CreatePlatformView()
    {
        var view = new PlaceholderView();
        view.Layer.BorderColor = UIColor.FromWhiteAlpha(1, 0.25f).CGColor;
        view.Layer.BorderWidth = 2;
        view.Layer.CornerRadius = 12;
        return view;
    }

    protected override void ConnectHandler(UIView platformView)
    {
        base.ConnectHandler(platformView);
        var label = ((PlaceholderView)platformView).Label;
        label.Text = $"{Name} isn't available on Apple TV ({Reason})";
        TvOSNotice.Once(Name, $"{Name} isn't available on Apple TV ({Reason}); a placeholder is shown instead.");
    }

    sealed class PlaceholderView : UIView
    {
        public UILabel Label { get; } = new()
        {
            Font = UIFont.SystemFontOfSize(24, UIFontWeight.Medium),
            TextColor = UIColor.FromWhiteAlpha(1, 0.5f),
            TextAlignment = UITextAlignment.Center,
            Lines = 0,
        };

        public PlaceholderView()
        {
            AddSubview(Label);
        }

        public override CGSize SizeThatFits(CGSize size)
        {
            var width = size.Width >= nfloat.MaxValue / 2 ? 600 : size.Width;
            var text = Label.SizeThatFits(new CGSize(width - 48, nfloat.MaxValue));
            return new CGSize(width, Math.Max(120, text.Height + 48));
        }

        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            Label.Frame = Bounds.Inset(24, 24);
        }
    }
}

/// <summary>
/// SwipeView and RefreshView on Apple TV: the remote can't swipe a row aside or pull a list down, so they show their
/// content and nothing else (swipe items never open; RefreshView refreshes only when the app sets IsRefreshing). They
/// log once, so a missing gesture is easy to trace.
/// </summary>
public class ContentOnlyViewHandler : ContentViewHandler
{
    protected override void ConnectHandler(TvOSContainerView platformView)
    {
        base.ConnectHandler(platformView);
        var name = VirtualView switch
        {
            Microsoft.Maui.Controls.SwipeView => nameof(Microsoft.Maui.Controls.SwipeView),
            Microsoft.Maui.Controls.RefreshView => nameof(Microsoft.Maui.Controls.RefreshView),
            _ => "View",
        };
        var what = VirtualView is ISwipeView ? "its swipe items never open" : "it can't be pulled to refresh";
        TvOSNotice.Once(name, $"{name} shows its content on Apple TV, but {what}: the remote has no touch gestures for it.");
    }
}
