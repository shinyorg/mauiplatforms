using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>The phase of a swipe on the remote's touch surface.</summary>
public enum RemoteDragState
{
    Began,
    Changed,
    Ended,
    Cancelled,
}

/// <summary>
/// A swipe on the remote's touch surface: how far it has gone and how fast, as shares of the catcher's size
/// (1 = a swipe across the whole view).
/// </summary>
public readonly record struct RemoteDrag(RemoteDragState State, double X, double Y, double VelocityX, double VelocityY);

/// <summary>
/// An invisible layer that, while <see cref="IsActive"/>, takes the focus and every remote press and swipe, and
/// keeps the focus so nothing behind it moves: for a page's own modes, like scrubbing video, carrying a row to a
/// new place or a game. Lay it over the area it controls.
/// </summary>
public class RemoteCatcher : View
{
    public static readonly BindableProperty IsActiveProperty = BindableProperty.Create(nameof(IsActive), typeof(bool), typeof(RemoteCatcher), false);

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>A button went down or came up. Set Handled to take it (its release is then taken too).</summary>
    public event EventHandler<RemoteButtonEventArgs>? Pressed;

    /// <summary>A swipe on the touch surface.</summary>
    public event EventHandler<RemoteDrag>? Dragged;

    /// <summary>Takes the focus (set <see cref="IsActive"/> first).</summary>
    public bool TakeFocus() => Handler?.PlatformView is UIView view && TvOSFocusSystem.RequestFocus(view);

    internal bool RaisePressed(RemoteButton button, bool down)
    {
        var args = new RemoteButtonEventArgs(button, down);
        Pressed?.Invoke(this, args);
        return args.Handled;
    }

    internal void RaiseDragged(RemoteDrag drag) => Dragged?.Invoke(this, drag);
}

public class RemoteCatcherView : UIView
{
    readonly HashSet<UIPressType> taken = [];

    public bool Active { get; set; }
    public Func<RemoteButton, bool, bool>? Pressed { get; set; }
    public Action<RemoteDrag>? Dragged { get; set; }

    public RemoteCatcherView()
    {
        BackgroundColor = UIColor.Clear;
        AddGestureRecognizer(new UIPanGestureRecognizer(OnPan) { AllowedTouchTypes = [new NSNumber((long)UITouchType.Indirect)] });
    }

    public override bool CanBecomeFocused => Active;

    // while active the focus stays here: swipes and clicks are the page's, not the focus engine's
    public override bool ShouldUpdateFocus(UIFocusUpdateContext context) =>
        !(Active && context.PreviouslyFocusedView == this) && base.ShouldUpdateFocus(context);

    void OnPan(UIPanGestureRecognizer pan)
    {
        if (!Active || Bounds.Height <= 0 || Bounds.Width <= 0)
            return;
        var moved = pan.TranslationInView(this);
        var velocity = pan.VelocityInView(this);
        var state = pan.State switch
        {
            UIGestureRecognizerState.Began => RemoteDragState.Began,
            UIGestureRecognizerState.Ended => RemoteDragState.Ended,
            UIGestureRecognizerState.Cancelled or UIGestureRecognizerState.Failed => RemoteDragState.Cancelled,
            _ => RemoteDragState.Changed,
        };
        Dragged?.Invoke(new RemoteDrag(state, moved.X / Bounds.Width, moved.Y / Bounds.Height, velocity.X / Bounds.Width, velocity.Y / Bounds.Height));
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !Take(p)).ToArray();
        if (passed.Length > 0)
            base.PressesBegan(new NSSet<UIPress>(passed), evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !Release(p)).ToArray();
        if (passed.Length > 0)
            base.PressesEnded(new NSSet<UIPress>(passed), evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !Release(p)).ToArray();
        if (passed.Length > 0)
            base.PressesCancelled(new NSSet<UIPress>(passed), evt);
    }

    bool Take(UIPress press)
    {
        var button = TvRemote.ToButton(press.Type);
        var result = Active && button != null && Pressed?.Invoke(button.Value, true) == true;
        if (result)
            taken.Add(press.Type);
        return result;
    }

    // the release of a press this view took is its own too, whether or not it's still active
    bool Release(UIPress press)
    {
        if (!taken.Remove(press.Type))
            return false;
        if (TvRemote.ToButton(press.Type) is { } button)
            Pressed?.Invoke(button, false);
        return true;
    }
}

public class RemoteCatcherHandler() : TvOSViewHandler<RemoteCatcher, RemoteCatcherView>(Mapper)
{
    public static readonly IPropertyMapper<RemoteCatcher, RemoteCatcherHandler> Mapper = new PropertyMapper<RemoteCatcher, RemoteCatcherHandler>(ViewMapper)
    {
        [nameof(RemoteCatcher.IsActive)] = (h, v) => h.PlatformView.Active = v.IsActive,
    };

    protected override RemoteCatcherView CreatePlatformView() => new();

    // read the way that returns null once disconnected
    RemoteCatcher? Catcher => ((IViewHandler)this).VirtualView as RemoteCatcher;

    protected override void ConnectHandler(RemoteCatcherView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.Pressed = (b, down) => Catcher?.RaisePressed(b, down) == true;
        platformView.Dragged = drag => Catcher?.RaiseDragged(drag);
    }

    protected override void DisconnectHandler(RemoteCatcherView platformView)
    {
        platformView.Active = false;
        platformView.Pressed = null;
        platformView.Dragged = null;
        base.DisconnectHandler(platformView);
    }
}

static partial class TvControlsRegistration
{
    static partial void AddInputHandlers(IMauiHandlersCollection handlers) =>
        handlers.AddHandler<RemoteCatcher>(static _ => new RemoteCatcherHandler());
}
