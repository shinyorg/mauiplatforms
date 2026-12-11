using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

public class TvOSContainerView : UIView, ITvOSFocusableView
{
    // UIKit can hand back this view after its managed wrapper is gone (a Superview lookup); recreate the wrapper
    // rather than throw
    protected TvOSContainerView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    public Func<double, double, Graphics.Size>? CrossPlatformMeasure { get; set; }
    public Func<Graphics.Rect, Graphics.Size>? CrossPlatformArrange { get; set; }

    public Action? PrimaryAction { get; set; }
    public Action<bool>? FocusChanged { get; set; }

    public TvOSContainerView()
    {
        BackgroundColor = UIColor.Clear;
    }

    public override bool CanBecomeFocused => TvOSFocusableBehavior.CanBecomeFocused(this, PrimaryAction);

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);

        if (context.NextFocusedView == this)
        {
            TvOSFocusEffect.Animate(this, true, coordinator);
            FocusChanged?.Invoke(true);
        }
        else if (context.PreviouslyFocusedView == this)
        {
            TvOSFocusEffect.Animate(this, false, coordinator);
            FocusChanged?.Invoke(false);
        }
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!TvOSFocusableBehavior.HandlePressesBegan(this, presses, PrimaryAction))
            base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!TvOSFocusableBehavior.HandlePressesEnded(this, presses, PrimaryAction))
            base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!TvOSFocusableBehavior.HandlePressesCancelled(this, presses, PrimaryAction))
            base.PressesCancelled(presses, evt);
    }

    public override CGSize SizeThatFits(CGSize size)
    {
        if (CrossPlatformMeasure == null)
            return base.SizeThatFits(size);

        var result = CrossPlatformMeasure(TvOSMeasure.Constraint(size.Width), TvOSMeasure.Constraint(size.Height));
        return new CGSize(result.Width, result.Height);
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();

        // a gradient background follows the view's size, however it was sized (a modal page's frame is set directly,
        // not through a MAUI arrange)
        TvOSBackground.UpdateFrame(this);

        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        // Measure pass must happen before arrange — MAUI's layout engine
        // requires IView.Measure() to be called (which sets DesiredSize) before
        // IView.Arrange() can produce correct results.
        CrossPlatformMeasure?.Invoke((double)bounds.Width, (double)bounds.Height);

        CrossPlatformArrange?.Invoke(new Graphics.Rect(
            0, 0,
            bounds.Width,
            bounds.Height));
    }

    public override CGSize IntrinsicContentSize => CGSize.Empty;
}

/// <summary>Turns UIKit's "as big as you like" sizes back into MAUI's unconstrained (infinite) measure.</summary>
public static class TvOSMeasure
{
    /// <summary>
    /// <paramref name="value"/> as a MAUI measure constraint: NaN, infinity and nfloat.MaxValue (what SizeThatFits is
    /// handed for an unconstrained axis) become infinity. Passed on as a finite number, a layout that fills its space,
    /// such as a wrapping FlexLayout, measured itself as tall as double.MaxValue.
    /// </summary>
    public static double Constraint(nfloat value) =>
        double.IsNaN(value) || double.IsInfinity(value) || value >= nfloat.MaxValue / 2 ? double.PositiveInfinity : (double)value;
}
