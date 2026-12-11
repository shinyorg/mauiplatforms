using Foundation;
using GameController;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Game controller buttons. tvOS already moves the focus with the D-pad / left stick and uses A (select) and B (back);
/// these are the rest.
/// </summary>
public enum TvGamepadButton
{
    X,
    Y,
    LeftShoulder,
    RightShoulder,
    LeftTrigger,
    RightTrigger,
    LeftThumbstick,
    RightThumbstick,

    /// <summary>The Options button (≡ on the left, "Share/View" style).</summary>
    Options,

    /// <summary>The Menu button. tvOS also treats it as Back on some controllers.</summary>
    Menu,

    /// <summary>The Siri Remote's Play/Pause (a micro gamepad's X button).</summary>
    PlayPause,
}

/// <summary>A connected game controller (or the Siri Remote, a micro gamepad).</summary>
public sealed class TvGamepadController
{
    internal TvGamepadController(GCController native)
    {
        Native = native;
    }

    /// <summary>The GameController object, for anything this wrapper doesn't cover.</summary>
    public GCController Native { get; }

    public string Name => Native.VendorName ?? (IsExtended ? "Game controller" : "Remote");

    /// <summary>The product category, e.g. "DualSense", "Xbox One", "Siri Remote (2nd Generation)".</summary>
    public string Category => Native.ProductCategory;

    /// <summary>A full game controller (shoulders, triggers, two sticks), rather than a micro gamepad like the Siri Remote.</summary>
    public bool IsExtended => Native.ExtendedGamepad != null;

    /// <summary>The player number lit on the controller, or -1 when unset.</summary>
    public int PlayerIndex => (int)Native.PlayerIndex;

    /// <summary>Battery level 0..1, or null when the controller doesn't report it.</summary>
    public float? BatteryLevel => Native.Battery?.BatteryLevel;

    public override string ToString() => $"{Name} ({Category})";
}

/// <summary>A gamepad button went down or up.</summary>
public sealed class TvGamepadButtonEventArgs(TvGamepadController controller, TvGamepadButton button, bool isPressed, float value) : EventArgs
{
    public TvGamepadController Controller { get; } = controller;
    public TvGamepadButton Button { get; } = button;

    /// <summary>True on the way down, false on the way up.</summary>
    public bool IsPressed { get; } = isPressed;

    /// <summary>Analog value 0..1 (triggers report partial presses).</summary>
    public float Value { get; } = value;
}

/// <summary>
/// Game controllers on Apple TV (GameController framework): which are connected, and the buttons the focus engine
/// doesn't use. Events arrive on the main thread.
/// </summary>
public interface ITvGamepad
{
    IReadOnlyList<TvGamepadController> Controllers { get; }

    event EventHandler<TvGamepadController>? ControllerConnected;
    event EventHandler<TvGamepadController>? ControllerDisconnected;

    /// <summary>Every button change (down and up).</summary>
    event EventHandler<TvGamepadButtonEventArgs>? ButtonChanged;

    /// <summary>Whether the button is held down on any controller.</summary>
    bool IsPressed(TvGamepadButton button);
}

/// <summary>The default <see cref="ITvGamepad"/>.</summary>
public class TvGamepadService : ITvGamepad
{
    readonly List<TvGamepadController> controllers = [];
    readonly HashSet<(nint, TvGamepadButton)> pressed = [];
    bool started;
    NSObject? connectObserver;
    NSObject? disconnectObserver;

    public IReadOnlyList<TvGamepadController> Controllers
    {
        get
        {
            EnsureStarted();
            return controllers.ToList();
        }
    }

    EventHandler<TvGamepadButtonEventArgs>? buttonChanged;
    EventHandler<TvGamepadController>? connected;
    EventHandler<TvGamepadController>? disconnected;

    public event EventHandler<TvGamepadButtonEventArgs>? ButtonChanged
    {
        add { EnsureStarted(); buttonChanged += value; }
        remove => buttonChanged -= value;
    }

    public event EventHandler<TvGamepadController>? ControllerConnected
    {
        add { EnsureStarted(); connected += value; }
        remove => connected -= value;
    }

    public event EventHandler<TvGamepadController>? ControllerDisconnected
    {
        add { EnsureStarted(); disconnected += value; }
        remove => disconnected -= value;
    }

    public bool IsPressed(TvGamepadButton button) => pressed.Any(p => p.Item2 == button);

    // GameController is touched only once something asks: apps that never use a gamepad pay nothing
    void EnsureStarted()
    {
        if (started)
            return;
        started = true;

        connectObserver = GCController.Notifications.ObserveDidConnect((_, e) =>
        {
            if (e.Notification.Object is GCController native)
                Add(native, raise: true);
        });
        disconnectObserver = GCController.Notifications.ObserveDidDisconnect((_, e) =>
        {
            if (e.Notification.Object is GCController native)
                Remove(native);
        });

        foreach (var native in GCController.Controllers)
            Add(native, raise: false);
    }

    void Add(GCController native, bool raise)
    {
        if (controllers.Any(c => c.Native.Handle == native.Handle))
            return;

        var controller = new TvGamepadController(native);
        controllers.Add(controller);
        Wire(controller);
        if (raise)
            connected?.Invoke(this, controller);
    }

    void Remove(GCController native)
    {
        var controller = controllers.FirstOrDefault(c => c.Native.Handle == native.Handle);
        if (controller == null)
            return;
        controllers.Remove(controller);
        pressed.RemoveWhere(p => p.Item1 == native.Handle);
        disconnected?.Invoke(this, controller);
    }

    void Wire(TvGamepadController controller)
    {
        if (controller.Native.ExtendedGamepad is { } pad)
        {
            Watch(controller, pad.ButtonX, TvGamepadButton.X);
            Watch(controller, pad.ButtonY, TvGamepadButton.Y);
            Watch(controller, pad.LeftShoulder, TvGamepadButton.LeftShoulder);
            Watch(controller, pad.RightShoulder, TvGamepadButton.RightShoulder);
            Watch(controller, pad.LeftTrigger, TvGamepadButton.LeftTrigger);
            Watch(controller, pad.RightTrigger, TvGamepadButton.RightTrigger);
            Watch(controller, pad.LeftThumbstickButton, TvGamepadButton.LeftThumbstick);
            Watch(controller, pad.RightThumbstickButton, TvGamepadButton.RightThumbstick);
            Watch(controller, pad.ButtonOptions, TvGamepadButton.Options);
            Watch(controller, pad.ButtonMenu, TvGamepadButton.Menu);
        }
        else if (controller.Native.MicroGamepad is { } micro)
        {
            Watch(controller, micro.ButtonX, TvGamepadButton.PlayPause);
        }
    }

    void Watch(TvGamepadController controller, GCControllerButtonInput? input, TvGamepadButton button)
    {
        if (input == null)
            return;

        // PressedChangedHandler fires on the way down and up only (not for every analog step), on the main queue
        input.PressedChangedHandler = (_, value, isPressed) =>
        {
            var key = (controller.Native.Handle.Handle, button);
            if (isPressed)
                pressed.Add(key);
            else
                pressed.Remove(key);
            buttonChanged?.Invoke(this, new TvGamepadButtonEventArgs(controller, button, isPressed, value));
        };
    }

    /// <summary>
    /// Adds a controller the system didn't connect: a software one from <c>GCController.GetExtendedGamepadController()</c>
    /// (whose buttons a test drives by setting <c>Value</c>), or one a host discovered itself. Its buttons raise
    /// <see cref="ButtonChanged"/> like a connected controller's, and <see cref="ControllerConnected"/> is raised.
    /// </summary>
    public TvGamepadController AddController(GCController native)
    {
        ArgumentNullException.ThrowIfNull(native);
        EnsureStarted();
        Add(native, raise: true);
        return controllers.First(c => c.Native.Handle == native.Handle);
    }

    /// <summary>Removes a controller added with <see cref="AddController"/> (raises <see cref="ControllerDisconnected"/>).</summary>
    public void RemoveController(GCController native)
    {
        ArgumentNullException.ThrowIfNull(native);
        var controller = controllers.FirstOrDefault(c => c.Native.Handle == native.Handle);
        if (controller != null)
            Unwire(controller);
        Remove(native);
    }

    /// <summary>Stops listening (the service is a singleton, so this is only for tests and hosts that rebuild the app).</summary>
    public void Stop()
    {
        connectObserver?.Dispose();
        disconnectObserver?.Dispose();
        connectObserver = null;
        disconnectObserver = null;
        foreach (var controller in controllers)
            Unwire(controller);
        controllers.Clear();
        pressed.Clear();
        started = false;
    }

    static void Unwire(TvGamepadController controller)
    {
        var pad = controller.Native.ExtendedGamepad;
        var buttons = pad == null
            ? new[] { controller.Native.MicroGamepad?.ButtonX }
            : new[] { pad.ButtonX, pad.ButtonY, pad.LeftShoulder, pad.RightShoulder, pad.LeftTrigger, pad.RightTrigger, pad.LeftThumbstickButton, pad.RightThumbstickButton, pad.ButtonOptions, pad.ButtonMenu };
        foreach (var button in buttons.Where(b => b != null))
            button!.PressedChangedHandler = null;
    }

    /// <summary>The app's gamepad service (or a shared one before the app is built).</summary>
    public static ITvGamepad Current =>
        IPlatformApplication.Current?.Services.GetService(typeof(ITvGamepad)) as ITvGamepad ?? Fallback;

    static readonly TvGamepadService Fallback = new();
}

static partial class TvControlsRegistration
{
    static partial void AddGamepadServices(IServiceCollection services, TvControlsOptions options) =>
        services.TryAddSingleton<ITvGamepad>(_ => new TvGamepadService());
}
