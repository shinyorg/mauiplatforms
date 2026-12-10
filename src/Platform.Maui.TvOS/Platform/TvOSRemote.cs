using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>A press of a Siri Remote (or game controller) button that no view took.</summary>
public sealed class TvOSRemotePressEventArgs(UIPressType type, bool isDown) : EventArgs
{
    public UIPressType Type { get; } = type;

    /// <summary>True when the button went down, false when it came back up.</summary>
    public bool IsDown { get; } = isDown;

    /// <summary>Set to true to keep the press from the rest of the app (and, for Menu, from the system).</summary>
    public bool Handled { get; set; }
}

/// <summary>
/// The presses that reach the window's root view controller: the ones the focused view and its
/// ancestors didn't handle, such as Play/Pause on a focused button. Pressing Menu at the root
/// otherwise sends the app to the background.
/// </summary>
public static class TvOSRemote
{
    public static event EventHandler<TvOSRemotePressEventArgs>? Pressed;

    static readonly HashSet<UIPressType> Taken = [];

    internal static bool RaiseBegan(UIPressType type)
    {
        var args = new TvOSRemotePressEventArgs(type, true);
        Pressed?.Invoke(null, args);
        if (args.Handled)
            Taken.Add(type);
        return args.Handled;
    }

    internal static bool RaiseEnded(UIPressType type)
    {
        var args = new TvOSRemotePressEventArgs(type, false);
        Pressed?.Invoke(null, args);
        return Taken.Remove(type) || args.Handled;
    }
}
