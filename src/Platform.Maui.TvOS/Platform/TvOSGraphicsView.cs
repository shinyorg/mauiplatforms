using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>
/// The UIView behind a GraphicsView: UIKit calls <see cref="Draw"/>, which paints the background and then the
/// <see cref="Drawable"/> through a <see cref="TvOSCanvas"/> on the view's CoreGraphics context.
/// <para>
/// Invalidations are coalesced: any number of <see cref="Invalidate"/> calls between two screen refreshes (from a
/// ticker, a timer, property changes, any thread) mark the view once and it draws once, on the next display pass.
/// </para>
/// <para>
/// Like the other tvOS containers it becomes focusable when its MAUI view has a TapGestureRecognizer, and the
/// remote's Select button raises the tap (see <see cref="ITvOSFocusableView"/>).
/// </para>
/// </summary>
public class TvOSGraphicsView : UIView, ITvOSFocusableView
{
    readonly TvOSCanvas _canvas = new();
    IDrawable? _drawable;
    Paint? _backgroundPaint;
    int _invalidatePending;

    // UIKit can hand back this view after its managed wrapper is gone; recreate the wrapper rather than throw.
    protected TvOSGraphicsView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    public TvOSGraphicsView()
    {
        // Transparent wherever neither the background nor the drawable paints.
        Opaque = false;
        BackgroundColor = UIColor.Clear;
        // A resize redraws at the new size rather than stretching the old bitmap.
        ContentMode = UIViewContentMode.Redraw;
        // Draw at the screen's pixel density (2x on a 4K Apple TV) so strokes and text stay crisp.
        ContentScaleFactor = UIScreen.MainScreen.Scale;
    }

    public Action? PrimaryAction { get; set; }

    public Action<bool>? FocusChanged { get; set; }

    /// <summary>
    /// The touch interaction a Select press stands for: StartInteraction when Select goes down, EndInteraction when it
    /// comes up, at the view's centre (the remote has no pointer). Set by the handler.
    /// </summary>
    public Action<Graphics.PointF, bool>? SelectInteraction { get; set; }

    static bool IsSelect(NSSet<UIPress> presses) => presses.ToArray().Any(p => p.Type == UIPressType.Select);

    Graphics.PointF Centre => new((float)(Bounds.Width / 2), (float)(Bounds.Height / 2));

    /// <summary>What the view draws.</summary>
    public IDrawable? Drawable
    {
        get => _drawable;
        set
        {
            _drawable = value;
            Invalidate();
        }
    }

    /// <summary>Painted under the drawable: a colour, gradient, image or pattern filling the bounds.</summary>
    public Paint? BackgroundPaint
    {
        get => _backgroundPaint;
        set
        {
            _backgroundPaint = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Asks for a redraw on the next display pass. Safe from any thread; calls between two passes collapse into one
    /// draw (UIKit coalesces SetNeedsDisplay, and calls from other threads queue at most one hop to the main thread).
    /// </summary>
    public void Invalidate()
    {
        if (NSThread.IsMain)
        {
            SetNeedsDisplay();
            return;
        }

        if (Interlocked.Exchange(ref _invalidatePending, 1) == 1)
            return;
        BeginInvokeOnMainThread(() =>
        {
            Interlocked.Exchange(ref _invalidatePending, 0);
            SetNeedsDisplay();
        });
    }

    public override void Draw(CGRect rect)
    {
        var context = UIGraphics.GetCurrentContext();
        var bounds = Bounds;
        if (context == null || bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var dirty = new RectF(0, 0, (float)bounds.Width, (float)bounds.Height);
        _canvas.DisplayScale = (float)ContentScaleFactor;
        _canvas.Begin(context);
        try
        {
            if (_backgroundPaint != null)
            {
                _canvas.SaveState();
                _canvas.SetFillPaint(_backgroundPaint, dirty);
                _canvas.FillRectangle(dirty);
                _canvas.RestoreState();
            }
            _drawable?.Draw(_canvas, dirty);
        }
        catch (Exception ex)
        {
            // A drawable that throws must not take the app down from inside UIKit's display pass.
            Console.Error.WriteLine($"[maui-tvos] GraphicsView drawable failed: {ex}");
        }
        finally
        {
            _canvas.End();
        }
    }

    /// <summary>A GraphicsView has no natural size: it takes the size layout gives it (or its Width/HeightRequest).</summary>
    public override CGSize SizeThatFits(CGSize size) => CGSize.Empty;

    public override CGSize IntrinsicContentSize => new(UIView.NoIntrinsicMetric, UIView.NoIntrinsicMetric);

    // ----- Focus and the remote's Select button (only when the MAUI view has a tap) -----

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
        if (Focused && IsSelect(presses))
            SelectInteraction?.Invoke(Centre, true);
        if (!TvOSFocusableBehavior.HandlePressesBegan(this, presses, PrimaryAction))
            base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (Focused && IsSelect(presses))
            SelectInteraction?.Invoke(Centre, false);
        if (!TvOSFocusableBehavior.HandlePressesEnded(this, presses, PrimaryAction))
            base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!TvOSFocusableBehavior.HandlePressesCancelled(this, presses, PrimaryAction))
            base.PressesCancelled(presses, evt);
    }
}
