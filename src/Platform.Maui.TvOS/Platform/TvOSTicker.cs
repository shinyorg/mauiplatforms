using CoreAnimation;
using Foundation;
using Microsoft.Maui.Animations;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>
/// Drives MAUI animations (<c>Animate</c>, <c>FadeTo</c>, <c>Animation.Commit</c>...) from a <see cref="CADisplayLink"/>
/// on the main run loop, so every tick runs on the UI thread in step with the display, as MAUI's own iOS ticker does.
/// Without it the platform-neutral MAUI build falls back to a <c>System.Threading.Timer</c> ticker, which fires on the
/// thread pool and would set UIKit properties off the main thread.
/// </summary>
public class TvOSTicker : Ticker
{
    // Only touched on the main thread (Start/Stop marshal there), so no locking is needed.
    CADisplayLink? _link;

    // What the last Start/Stop asked for. AnimationManager can call them from any thread, and the display link is
    // created on the main thread a moment later, so IsRunning reports the request rather than the link.
    volatile bool _running;

    public override bool IsRunning => _running;

    /// <summary>
    /// MAUI's iOS ticker leaves this true: Reduce Motion asks apps to tone down big motion, not to stop animating
    /// (animations that finished instantly would also skip their completion timing). Apps that honour Reduce Motion
    /// check <c>UIAccessibility.IsReduceMotionEnabled</c> themselves, as Shiny's controls do.
    /// </summary>
    public override bool SystemEnabled => true;

    public override void Start()
    {
        if (_running)
            return;
        _running = true;
        OnMainThread(StartLink);
    }

    public override void Stop()
    {
        if (!_running)
            return;
        _running = false;
        OnMainThread(StopLink);
    }

    void StartLink()
    {
        // A Stop that arrived before this ran wins; a Start after a pending Stop finds the link still there.
        if (!_running || _link != null)
            return;

        _link = CADisplayLink.Create(OnFrame);
        // Common modes: keep ticking while the focus engine scrolls (tracking mode), like UIKit's own animations.
        _link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
    }

    void StopLink()
    {
        if (_running || _link == null)
            return;

        _link.Invalidate();
        _link.Dispose();
        _link = null;
    }

    void OnFrame()
    {
        try
        {
            Fire?.Invoke();
        }
        catch (Exception ex)
        {
            // An exception escaping a display link callback would take the app down from inside the run loop.
            Console.Error.WriteLine($"[maui-tvos] Animation tick failed: {ex}");
        }
    }

    static void OnMainThread(Action action)
    {
        if (NSThread.IsMain)
            action();
        else
            NSRunLoop.Main.BeginInvokeOnMainThread(action);
    }
}
