using CoreGraphics;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>
/// A focusable control with the tvOS button look: a translucent platter that turns white when the remote is on it, a
/// lift (grow and shadow) and a press when Select goes down. Select raises <see cref="Activated"/>. The controls the
/// platform lacks (check boxes, radio buttons, multi-line text) are built on it. Its content is either native
/// subviews laid out by <see cref="LayoutContent"/>, or a MAUI view given through <see cref="CrossPlatformMeasure"/>
/// and <see cref="CrossPlatformArrange"/>.
/// </summary>
public class TvOSControlView : UIControl
{
    // UIKit can hand back this view after its managed wrapper is gone (a Superview lookup); recreate the wrapper
    // rather than throw
    protected TvOSControlView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    public static readonly UIColor DefaultPlatter = UIColor.FromWhiteAlpha(1, 0.14f);
    public static readonly UIColor FocusedText = UIColor.FromRGB(28, 28, 30);

    UIColor? _platter = DefaultPlatter;

    public TvOSControlView()
    {
        ClipsToBounds = false;
        Layer.CornerRadius = 12;
        BackgroundColor = _platter;
    }

    /// <summary>Raised when Select is released on the control.</summary>
    public event EventHandler? Activated;

    /// <summary>Raised when the control gains (true) or loses (false) the focus, inside the focus animation.</summary>
    public Action<bool>? FocusChanged { get; set; }

    /// <summary>The resting background; null for none (the focused look is still the white platter).</summary>
    public UIColor? Platter
    {
        get => _platter;
        set { _platter = value; ApplyColors(Focused); }
    }

    /// <summary>Whether focus turns the platter white (otherwise the platter is kept and only the lift shows focus).</summary>
    public bool WhitensOnFocus { get; set; } = true;

    /// <summary>The foreground (text and glyph) color at rest.</summary>
    public UIColor Foreground { get; set; } = UIColor.White;

    /// <summary>The foreground color now: dark on the white focused platter.</summary>
    public UIColor CurrentForeground => Focused && WhitensOnFocus ? FocusedText : Foreground;

    public Func<double, double, Graphics.Size>? CrossPlatformMeasure { get; set; }
    public Func<Graphics.Rect, Graphics.Size>? CrossPlatformArrange { get; set; }

    /// <summary>Lays out native content; called with the bounds on every layout pass.</summary>
    public Action<CGRect>? LayoutContent { get; set; }

    /// <summary>The size of native content within the size offered (when there is no MAUI content).</summary>
    public Func<CGSize, CGSize>? MeasureContent { get; set; }

    public override bool CanBecomeFocused => Enabled && !Hidden && Alpha > 0.01;

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        bool? focused = context.NextFocusedView == this ? true
            : context.PreviouslyFocusedView == this ? false
            : null;
        if (focused is not bool isFocused)
            return;

        TvOSFocusEffect.Animate(this, isFocused, coordinator);
        coordinator.AddCoordinatedAnimations(() =>
        {
            ApplyColors(isFocused);
            FocusChanged?.Invoke(isFocused);
        }, null);
    }

    /// <summary>Re-applies the colors for the current focus (after the app changes them).</summary>
    public void ApplyColors() => ApplyColors(Focused);

    /// <summary>What a control that doesn't whiten (an app-drawn template) shows behind itself while focused.</summary>
    public static readonly UIColor FocusedGlow = UIColor.FromWhiteAlpha(1, 0.16f);

    protected virtual void ApplyColors(bool focused)
    {
        BackgroundColor = focused
            ? (WhitensOnFocus ? UIColor.White : _platter ?? FocusedGlow)
            : _platter;
        TintColor = focused && WhitensOnFocus ? FocusedText : Foreground;
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsSelect(presses))
        {
            UIView.Animate(0.1, () => TvOSTransforms.SetFocusScale(this, TvOSFocusEffect.PressedScaleFor(this)));
            return;
        }
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsSelect(presses))
        {
            UIView.Animate(0.15, () => TvOSTransforms.SetFocusScale(this, Focused ? TvOSFocusEffect.FocusedScaleFor(this) : 1));
            if (Enabled)
                Activated?.Invoke(this, EventArgs.Empty);
            return;
        }
        base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsSelect(presses))
        {
            UIView.Animate(0.15, () => TvOSTransforms.SetFocusScale(this, Focused ? TvOSFocusEffect.FocusedScaleFor(this) : 1));
            return;
        }
        base.PressesCancelled(presses, evt);
    }

    static bool IsSelect(NSSet<UIPress> presses) => presses.ToArray().Any(p => p.Type == UIPressType.Select);

    public override CGSize SizeThatFits(CGSize size)
    {
        if (CrossPlatformMeasure != null)
        {
            var result = CrossPlatformMeasure(TvOSMeasure.Constraint(size.Width), TvOSMeasure.Constraint(size.Height));
            return new CGSize(result.Width, result.Height);
        }
        return MeasureContent?.Invoke(size) ?? base.SizeThatFits(size);
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        TvOSBackground.UpdateFrame(this);
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        if (CrossPlatformArrange != null)
        {
            CrossPlatformMeasure?.Invoke((double)bounds.Width, (double)bounds.Height);
            CrossPlatformArrange(new Graphics.Rect(0, 0, bounds.Width, bounds.Height));
            return;
        }
        LayoutContent?.Invoke(bounds);
    }
}

/// <summary>Where UIKit presentations (pickers, sheets) start: the front-most view controller of a view's window.</summary>
public static class TvOSPresenter
{
    public static UIViewController? TopViewController(UIView? view)
    {
        var controller = view?.Window?.RootViewController;
        while (controller?.PresentedViewController is { IsBeingDismissed: false } presented)
            controller = presented;
        return controller;
    }
}

/// <summary>Writes a one-line note to the log the first time each key is seen (a control used where tvOS can't show it).</summary>
static class TvOSNotice
{
    static readonly HashSet<string> Seen = [];

    public static void Once(string key, string message)
    {
        lock (Seen)
        {
            if (!Seen.Add(key))
                return;
        }
        Console.WriteLine($"[Platform.Maui.TvOS] {message}");
    }
}
