using Microsoft.Maui.Platform.TvOS;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>A Siri Remote (or game controller) button.</summary>
public enum RemoteButton
{
    Up,
    Down,
    Left,
    Right,
    Select,
    PlayPause,
    /// <summary>Menu / Back.</summary>
    Menu,
    PageUp,
    PageDown,
}

/// <summary>A remote button that went down or came back up, offered to the app; set <see cref="Handled"/> to take it.</summary>
public sealed class RemoteButtonEventArgs(RemoteButton button, bool isDown) : EventArgs
{
    public RemoteButton Button { get; } = button;
    public bool IsDown { get; } = isDown;
    public bool Handled { get; set; }
}

/// <summary>
/// App-wide remote buttons: the presses no focused view took (Play/Pause anywhere, Menu at the root). Taking
/// Menu at the root keeps the app from going to the Home screen - give people a way out.
/// </summary>
public static class TvRemote
{
    static EventHandler<RemoteButtonEventArgs>? pressed;
    static bool hooked;

    public static event EventHandler<RemoteButtonEventArgs>? Pressed
    {
        add
        {
            if (!hooked)
            {
                hooked = true;
                TvOSRemote.Pressed += OnPlatformPressed;
            }
            pressed += value;
        }
        remove => pressed -= value;
    }

    static void OnPlatformPressed(object? sender, TvOSRemotePressEventArgs e)
    {
        if (ToButton(e.Type) is not { } button || pressed == null)
            return;
        var args = new RemoteButtonEventArgs(button, e.IsDown);
        pressed.Invoke(null, args);
        e.Handled = args.Handled;
    }

    internal static RemoteButton? ToButton(UIPressType type) => type switch
    {
        UIPressType.UpArrow => RemoteButton.Up,
        UIPressType.DownArrow => RemoteButton.Down,
        UIPressType.LeftArrow => RemoteButton.Left,
        UIPressType.RightArrow => RemoteButton.Right,
        UIPressType.Select => RemoteButton.Select,
        UIPressType.PlayPause => RemoteButton.PlayPause,
        UIPressType.Menu => RemoteButton.Menu,
        UIPressType.PageUp => RemoteButton.PageUp,
        UIPressType.PageDown => RemoteButton.PageDown,
        _ => null,
    };
}
