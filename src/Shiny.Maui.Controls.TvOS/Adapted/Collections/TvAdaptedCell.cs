using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS;
using Shiny.Maui.Controls.Collections;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// A collection cell for the tvOS ports of Shiny's native grids: hosts one MAUI item view, lifts under the remote's focus
/// (the item's <see cref="TvFocus"/> style when it has one), presses down with Select, and reads its labels to
/// VoiceOver.
/// </summary>
public class TvAdaptedCell : UICollectionViewCell
{
    public static readonly NSString ReuseId = new("ShinyTvAdaptedCell");

    UIView? platformView;

    [Export("initWithFrame:")]
    public TvAdaptedCell(CGRect frame) : base(frame)
    {
        ClipsToBounds = false;
        ContentView.ClipsToBounds = false;
        BackgroundColor = UIColor.Clear;
        IsAccessibilityElement = true;
    }

    /// <summary>The MAUI view showing this cell's item.</summary>
    public View? MauiView { get; private set; }

    /// <summary>Where the item view sits inside the cell (VirtualizedGrid's cell padding).</summary>
    public Thickness Inset { get; set; }

    /// <summary>Shows <paramref name="item"/>, reusing the cell's view when the template is the same.</summary>
    public void Bind(CollectionControlBase control, IMauiContext context, object item)
    {
        var template = AdaptedItems.TemplateFor(control, item);
        if (MauiView == null || !ReferenceEquals(MauiView.GetValue(TemplateProperty), template))
        {
            Unbind(control);
            MauiView = AdaptedItems.CreateItemView(control, item, template);
            MauiView.SetValue(TemplateProperty, template);
            platformView = MauiView.ToTvOSPlatform(context);
            ContentView.AddSubview(platformView);
            TvOSFocusEffect.SetStyle(this, TvOSFocusEffect.GetStyle(platformView));
        }
        else
        {
            MauiView.BindingContext = item;
        }

        AccessibilityLabel = AdaptedItems.SpokenText(MauiView, item);
        SetNeedsLayout();
    }

    public void Unbind(CollectionControlBase control)
    {
        if (MauiView == null)
            return;
        platformView?.RemoveFromSuperview();
        MauiView.Handler?.DisconnectHandler();
        control.RemoveLogicalChild(MauiView);
        MauiView = null;
        platformView = null;
    }

    static readonly BindableProperty TemplateProperty = BindableProperty.CreateAttached(
        "TvAdaptedTemplate", typeof(DataTemplate), typeof(TvAdaptedCell), null);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (MauiView is not IView view)
            return;

        var bounds = ContentView.Bounds;
        var inset = Inset;
        var width = Math.Max(0, bounds.Width - inset.HorizontalThickness);
        var height = Math.Max(0, bounds.Height - inset.VerticalThickness);
        view.Measure(width, height);
        view.Arrange(new Rect(inset.Left, inset.Top, width, height));
    }

    /// <summary>The collection's layout scales the cell for focus (CarouselGallery), so the cell only adds the shadow.</summary>
    public bool LayoutScalesFocus { get; set; }

    /// <summary>The cell reports its item's measured height to a layout with estimated sizes (VirtualizedGrid).</summary>
    public bool SelfSizing { get; set; }

    public override UICollectionViewLayoutAttributes PreferredLayoutAttributesFittingAttributes(UICollectionViewLayoutAttributes layoutAttributes)
    {
        if (!SelfSizing || MauiView is not IView view)
            return layoutAttributes;

        var width = layoutAttributes.Frame.Width;
        var size = view.Measure(Math.Max(0, width - Inset.HorizontalThickness), double.PositiveInfinity);
        var frame = layoutAttributes.Frame;
        frame.Size = new CGSize(width, Math.Ceiling(size.Height + Inset.VerticalThickness));
        layoutAttributes.Frame = frame;
        return layoutAttributes;
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);

        bool? focused = context.NextFocusedView == this ? true
            : context.PreviouslyFocusedView == this ? false
            : null;
        if (focused is not bool isFocused)
            return;

        if (LayoutScalesFocus)
        {
            // the layout grows the cell; the lift's shadow still comes with the focus
            coordinator.AddCoordinatedAnimations(() =>
            {
                Layer.ShadowColor = UIColor.Black.CGColor;
                Layer.ShadowOpacity = isFocused ? 0.55f : 0;
                Layer.ShadowRadius = 24;
                Layer.ShadowOffset = new CGSize(0, 18);
            }, null);
        }
        else
        {
            TvOSFocusEffect.Animate(this, isFocused, coordinator);
        }
        if (MauiView != null)
            VisualStateManager.GoToState(MauiView, isFocused ? "Focused" : "Normal");
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!LayoutScalesFocus && presses.ToArray().Any(p => p.Type == UIPressType.Select))
            UIView.Animate(0.1, () => TvOSTransforms.SetFocusScale(this, TvOSFocusEffect.PressedScaleFor(this)));
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!LayoutScalesFocus && presses.ToArray().Any(p => p.Type == UIPressType.Select))
            UIView.Animate(0.15, () => TvOSTransforms.SetFocusScale(this, Focused ? TvOSFocusEffect.FocusedScaleFor(this) : 1));
        base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!LayoutScalesFocus)
            UIView.Animate(0.15, () => TvOSTransforms.SetFocusScale(this, Focused ? TvOSFocusEffect.FocusedScaleFor(this) : 1));
        base.PressesCancelled(presses, evt);
    }
}

/// <summary>A supplementary view (VirtualizedGrid's group headers and Load More footer) hosting one MAUI view.</summary>
public class TvAdaptedSupplementaryView : UICollectionReusableView
{
    public static readonly NSString ReuseId = new("ShinyTvAdaptedSupplementary");

    UIView? platformView;

    [Export("initWithFrame:")]
    public TvAdaptedSupplementaryView(CGRect frame) : base(frame)
    {
        ClipsToBounds = false;
    }

    public View? MauiView { get; private set; }

    public void Show(Element owner, IMauiContext context, View view)
    {
        Clear(owner);
        MauiView = view;
        owner.AddLogicalChild(view);
        platformView = view.ToTvOSPlatform(context);
        AddSubview(platformView);
        SetNeedsLayout();
    }

    public void Clear(Element owner)
    {
        if (MauiView == null)
            return;
        platformView?.RemoveFromSuperview();
        MauiView.Handler?.DisconnectHandler();
        owner.RemoveLogicalChild(MauiView);
        MauiView = null;
        platformView = null;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (MauiView is not IView view)
            return;
        view.Measure(Bounds.Width, Bounds.Height);
        view.Arrange(new Rect(0, 0, Bounds.Width, Bounds.Height));
    }
}
