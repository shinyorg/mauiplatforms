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

    /// <summary>
    /// Offered each remote press that reaches this view (pressed on it, or on a focused view inside it that didn't
    /// take it) before the focus engine acts on it: an adjustable control takes Left/Right while it has the focus.
    /// Return true to take the press; its release is then taken too.
    /// </summary>
    public Func<UIPressType, bool>? PressFilter { get; set; }

    /// <summary>
    /// Asked when the focus engine would move the focus out of this view with an arrow: true keeps it here, because
    /// the view takes that arrow itself (see <see cref="PressFilter"/>). The focus engine can act on an arrow before
    /// the view's press handling sees it, so taking the press alone doesn't always stop the move.
    /// </summary>
    public Func<UIPressType, bool>? HoldsFocus { get; set; }

    public override bool ShouldUpdateFocus(UIFocusUpdateContext context)
    {
        if (HoldsFocus != null && ArrowFor(context.FocusHeading) is { } arrow && Leaves(context) && HoldsFocus(arrow))
            return false;
        return base.ShouldUpdateFocus(context);
    }

    bool Leaves(UIFocusUpdateContext context) =>
        context.PreviouslyFocusedView is { } from && from.IsDescendantOfView(this) &&
        !(context.NextFocusedView is { } to && to.IsDescendantOfView(this));

    static UIPressType? ArrowFor(UIFocusHeading heading) =>
        heading.HasFlag(UIFocusHeading.Left) ? UIPressType.LeftArrow
        : heading.HasFlag(UIFocusHeading.Right) ? UIPressType.RightArrow
        : heading.HasFlag(UIFocusHeading.Up) ? UIPressType.UpArrow
        : heading.HasFlag(UIFocusHeading.Down) ? UIPressType.DownArrow
        : null;

    readonly HashSet<UIPressType> _filtered = [];

    NSSet<UIPress>? Unfiltered(NSSet<UIPress> presses, bool began)
    {
        if (PressFilter == null && _filtered.Count == 0)
            return presses;
        var passed = presses.ToArray().Where(p => began ? !TakeFiltered(p.Type) : !_filtered.Remove(p.Type)).ToArray();
        return passed.Length == 0 ? null : new NSSet<UIPress>(passed);
    }

    bool TakeFiltered(UIPressType type)
    {
        var taken = PressFilter?.Invoke(type) == true;
        if (taken)
            _filtered.Add(type);
        return taken;
    }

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
        if (Unfiltered(presses, true) is not { } rest)
            return;
        if (!TvOSFocusableBehavior.HandlePressesBegan(this, rest, PrimaryAction))
            base.PressesBegan(rest, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (Unfiltered(presses, false) is not { } rest)
            return;
        if (!TvOSFocusableBehavior.HandlePressesEnded(this, rest, PrimaryAction))
            base.PressesEnded(rest, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (Unfiltered(presses, false) is not { } rest)
            return;
        if (!TvOSFocusableBehavior.HandlePressesCancelled(this, rest, PrimaryAction))
            base.PressesCancelled(rest, evt);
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
