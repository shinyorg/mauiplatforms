using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

public enum ImpellerPointerDevice
{
	Mouse,
	Touch,
	Pen,
}

[Flags]
public enum ImpellerPointerButtons
{
	None = 0,
	Primary = 1,
	Secondary = 2,
	Middle = 4,
}

[Flags]
public enum ImpellerKeyModifiers
{
	None = 0,
	Shift = 1,
	Control = 2,
	Alt = 4,
	/// <summary>⌘ on Apple platforms, the Windows key elsewhere.</summary>
	Meta = 8,
}

/// <summary>A pointer event, in the coordinates of the node it is delivered to.</summary>
public sealed class ImpellerPointerEventArgs : EventArgs
{
	public ImpellerPointerEventArgs(long pointerId, Point windowPosition, ImpellerPointerDevice device, ImpellerPointerButtons buttons, ImpellerKeyModifiers modifiers)
	{
		PointerId = pointerId;
		WindowPosition = windowPosition;
		Device = device;
		Buttons = buttons;
		Modifiers = modifiers;
	}

	public long PointerId { get; }

	/// <summary>Position in window coordinates.</summary>
	public Point WindowPosition { get; }

	/// <summary>Position in the receiving node's coordinates.</summary>
	public Point Position { get; internal set; }

	public ImpellerPointerDevice Device { get; }

	/// <summary>Buttons held (on press, the button that went down).</summary>
	public ImpellerPointerButtons Buttons { get; }

	public ImpellerKeyModifiers Modifiers { get; }

	/// <summary>Consecutive presses at about the same place (2 for a double click).</summary>
	public int ClickCount { get; internal set; } = 1;

	/// <summary>Wheel or trackpad scroll, in device-independent units; positive Y scrolls the content up (reveals what is below).</summary>
	public Vector2 WheelDelta { get; init; }

	/// <summary>
	/// The wheel event came from a device that scrolls by pixels (a trackpad, a precision touchpad, a touch screen's
	/// scroll), not by a mouse wheel's notches: it may overscroll.
	/// </summary>
	public bool WheelPrecise { get; init; }

	/// <summary>Where a precise scroll is in its gesture, when the host knows (macOS reports it).</summary>
	public ImpellerWheelPhase WheelPhase { get; init; }

	public bool Handled { get; set; }

	/// <summary>Position of the same event in another node's coordinates.</summary>
	public Point GetPosition(ImpellerView view) => view.FromRoot(WindowPosition);
}

/// <summary>The phase of a precise (trackpad) scroll gesture.</summary>
public enum ImpellerWheelPhase
{
	/// <summary>Unknown: the host doesn't report phases (an overscroll springs back once the deltas stop).</summary>
	None,
	/// <summary>The fingers are on the trackpad and scrolling (or just touched it).</summary>
	Changed,
	/// <summary>The fingers lifted, or the system's momentum ended.</summary>
	Ended,
	/// <summary>The system's momentum after the fingers lifted.</summary>
	Momentum,
}

public readonly record struct Vector2(double X, double Y)
{
	public static readonly Vector2 Zero = new(0, 0);
}

/// <summary>A key event. <see cref="Key"/> uses the web's KeyboardEvent.key names ("a", "Enter", "ArrowLeft", "Backspace").</summary>
public sealed class ImpellerKeyEventArgs : EventArgs
{
	public ImpellerKeyEventArgs(string key, ImpellerKeyModifiers modifiers, bool isRepeat = false)
	{
		Key = key;
		Modifiers = modifiers;
		IsRepeat = isRepeat;
	}

	public string Key { get; }

	public ImpellerKeyModifiers Modifiers { get; }

	public bool IsRepeat { get; }

	/// <summary>
	/// The physical key, in DOM <c>KeyboardEvent.code</c> naming ("KeyA", "Digit1", "ArrowLeft", "Space"), when the host
	/// knows it; null otherwise. Shortcut engines that match keys by position use it.
	/// </summary>
	public string? Code { get; init; }

	public bool Handled { get; set; }

	public bool Shift => Modifiers.HasFlag(ImpellerKeyModifiers.Shift);

	/// <summary>The platform's command modifier: ⌘ on Apple platforms, Ctrl elsewhere.</summary>
	public bool Command => Modifiers.HasFlag(OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || ImpellerPlatform.IsApple ? ImpellerKeyModifiers.Meta : ImpellerKeyModifiers.Control);

	/// <summary>Word-wise caret movement: ⌥ on Apple platforms, Ctrl elsewhere.</summary>
	public bool WordModifier => Modifiers.HasFlag(OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || ImpellerPlatform.IsApple ? ImpellerKeyModifiers.Alt : ImpellerKeyModifiers.Control);
}

/// <summary>Facts about the platform the host reports (the browser says whether it runs on an Apple device).</summary>
public static class ImpellerPlatform
{
	/// <summary>Set by a host whose shortcuts follow Apple conventions though the OS check can't tell (a browser on macOS).</summary>
	public static bool IsApple { get; set; }
}
