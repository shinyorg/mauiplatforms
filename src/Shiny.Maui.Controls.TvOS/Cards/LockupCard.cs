using CoreGraphics;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// A focusable card on TVUIKit's <c>TVCardView</c> around any MAUI <see cref="Content"/>: the system platter, lift
/// and motion on focus, Select raises <see cref="TvLockupView.Clicked"/>. The card is "Focused" (visual state) while
/// the remote is on it, so the content can restyle itself.
/// </summary>
[ContentProperty(nameof(Content))]
public class LockupCard : TvLockupView
{
    public static readonly BindableProperty ContentProperty = BindableProperty.Create(nameof(Content), typeof(View), typeof(LockupCard), propertyChanged: OnContentChanged);
    public static readonly BindableProperty PaddingProperty = BindableProperty.Create(nameof(Padding), typeof(Thickness), typeof(LockupCard), new Thickness(28), propertyChanged: (b, o, n) => ((LockupCard)b).InvalidateMeasure());
    public static readonly BindableProperty CardColorProperty = BindableProperty.Create(nameof(CardColor), typeof(Color), typeof(LockupCard));

    public View? Content
    {
        get => (View?)GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    /// <summary>Space between the card's edge and its content.</summary>
    public Thickness Padding
    {
        get => (Thickness)GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    /// <summary>The card's platter colour (TVUIKit's translucent platter when null).</summary>
    public Color? CardColor
    {
        get => (Color?)GetValue(CardColorProperty);
        set => SetValue(CardColorProperty, value);
    }

    static void OnContentChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var card = (LockupCard)bindable;
        if (oldValue is View old)
            card.RemoveLogicalChild(old);
        if (newValue is View content)
            card.AddLogicalChild(content);
        card.InvalidateMeasure();
    }
}

public class LockupCardHandler() : TvLockupHandler<LockupCard, TvCardNativeView>(Mapper)
{
    public static readonly IPropertyMapper<LockupCard, LockupCardHandler> Mapper = new PropertyMapper<LockupCard, LockupCardHandler>(ViewMapper)
    {
        [nameof(LockupCard.Content)] = (h, v) => h.UpdateContent(),
        [nameof(LockupCard.CardColor)] = (h, v) => h.PlatformView.CardBackgroundColor = TvTheme.ToUI(v.CardColor ?? TvTheme.Current.SurfaceRaised),
        [nameof(LockupCard.IsEnabled)] = (h, v) => h.PlatformView.Enabled = v.IsEnabled,
        [nameof(LockupCard.AutomationId)] = (h, v) => h.PlatformView.AccessibilityIdentifier = v.AutomationId,
        [nameof(IView.Semantics)] = (h, v) => h.UpdateAccessibility(),
    };

    protected override TvCardNativeView CreatePlatformView() => new();

    protected override void ConnectHandler(TvCardNativeView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.Hosted = new TvOSContainerView
        {
            CrossPlatformMeasure = MeasureContent,
            CrossPlatformArrange = ArrangeContent,
        };
    }

    protected override void DisconnectHandler(TvCardNativeView platformView)
    {
        if (platformView.Hosted is TvOSContainerView host)
        {
            host.CrossPlatformMeasure = null;
            host.CrossPlatformArrange = null;
        }
        platformView.Hosted = null;
        base.DisconnectHandler(platformView);
    }

    void UpdateContent()
    {
        if (PlatformView.Hosted is not { } host || MauiContext == null)
            return;
        foreach (var child in host.Subviews)
            child.RemoveFromSuperview();
        if (VirtualView.Content is IView content)
            host.AddSubview(content.ToTvOSPlatform(MauiContext));
        UpdateAccessibility();
        VirtualView.InvalidateMeasure();
    }

    void UpdateAccessibility()
    {
        var description = SemanticProperties.GetDescription(VirtualView);
        PlatformView.AccessibilityLabel = !string.IsNullOrWhiteSpace(description) ? description : TextOf(VirtualView.Content);
    }

    // the card reads as the text in it unless it's described
    static string? TextOf(Element? element) => element switch
    {
        Label label => label.Text,
        Layout layout => string.Join(", ", layout.Children.OfType<Element>().Select(TextOf).Where(x => !string.IsNullOrWhiteSpace(x))),
        ContentView view => TextOf(view.Content),
        Border border => TextOf(border.Content),
        _ => null,
    };

    Size MeasureContent(double width, double height)
    {
        var padding = VirtualView?.Padding ?? default;
        if (VirtualView?.Content is not IView content)
            return Size.Zero;
        var size = content.Measure(Math.Max(0, width - padding.HorizontalThickness), Math.Max(0, height - padding.VerticalThickness));
        return new Size(size.Width + padding.HorizontalThickness, size.Height + padding.VerticalThickness);
    }

    Size ArrangeContent(Rect bounds)
    {
        var padding = VirtualView?.Padding ?? default;
        if (VirtualView?.Content is IView content)
            content.Arrange(new Rect(padding.Left, padding.Top, Math.Max(0, bounds.Width - padding.HorizontalThickness), Math.Max(0, bounds.Height - padding.VerticalThickness)));
        return bounds.Size;
    }

    // TVCardView insets its content by -FocusSizeIncrease on every side: room to grow into on focus
    Thickness Growth
    {
        get
        {
            var increase = PlatformView.FocusSizeIncrease;
            return new Thickness(Math.Max(0, -(double)increase.Leading), Math.Max(0, -(double)increase.Top), Math.Max(0, -(double)increase.Trailing), Math.Max(0, -(double)increase.Bottom));
        }
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        var growth = Growth;
        var width = VirtualView.WidthRequest;
        var height = VirtualView.HeightRequest;
        var measured = MeasureContent(
            (IsSet(width) ? width : widthConstraint) - growth.HorizontalThickness,
            (IsSet(height) ? height : heightConstraint) - growth.VerticalThickness);
        var size = new Size(
            IsSet(width) ? width : measured.Width + growth.HorizontalThickness,
            IsSet(height) ? height : measured.Height + growth.VerticalThickness);
        PlatformView.ContentSize = new CGSize(size.Width, size.Height);
        return size;
    }

    public override void PlatformArrange(Rect rect)
    {
        PlatformView.ContentSize = new CGSize(rect.Width, rect.Height);
        base.PlatformArrange(rect);
        PlatformView.Hosted?.SetNeedsLayout();
    }
}
