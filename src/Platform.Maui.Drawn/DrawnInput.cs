using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>What produced a pointer event.</summary>
public enum DrawnPointerDevice
{
	Mouse,
	Touch,
	Pen,
}

/// <summary>The pointer buttons held during an event.</summary>
[Flags]
public enum DrawnPointerButtons
{
	None = 0,
	Primary = 1,
	Secondary = 2,
	Middle = 4,
}

/// <summary>The modifier keys held during an event.</summary>
[Flags]
public enum DrawnKeyModifiers
{
	None = 0,
	Shift = 1,
	Control = 2,
	Alt = 4,
	/// <summary>⌘ on Apple platforms, the Windows key elsewhere.</summary>
	Meta = 8,
}

/// <summary>The mouse cursor shown over a control.</summary>
public enum DrawnCursor
{
	Default,
	Arrow,
	Hand,
	IBeam,
	Move,
	ResizeHorizontal,
	ResizeVertical,
	NotAllowed,
}

/// <summary>A pointer event, in the control's own coordinates (device-independent units, origin top left).</summary>
public sealed class DrawnPointerEventArgs : EventArgs
{
	public DrawnPointerEventArgs(long pointerId, Point position, DrawnPointerDevice device, DrawnPointerButtons buttons, DrawnKeyModifiers modifiers)
	{
		PointerId = pointerId;
		Position = position;
		Device = device;
		Buttons = buttons;
		Modifiers = modifiers;
	}

	/// <summary>Tells one finger (or the mouse) from another for as long as it is down.</summary>
	public long PointerId { get; }

	/// <summary>Where the pointer is, relative to the control.</summary>
	public Point Position { get; }

	public DrawnPointerDevice Device { get; }

	public DrawnPointerButtons Buttons { get; }

	public DrawnKeyModifiers Modifiers { get; }

	/// <summary>1 for a single press, 2 for a double click or tap, and so on.</summary>
	public int ClickCount { get; init; } = 1;

	/// <summary>The scroll amount of a wheel event, in device-independent units (positive: content moves up / left).</summary>
	public Point WheelDelta { get; init; }

	/// <summary>True when the wheel delta comes from a trackpad or another precise device, not a notched wheel.</summary>
	public bool WheelPrecise { get; init; }

	/// <summary>Set to stop the event reaching the backend's own handling (gesture recognizers, scroll views around).</summary>
	public bool Handled { get; set; }
}

/// <summary>A key press or release while the control has the keyboard focus.</summary>
public sealed class DrawnKeyEventArgs : EventArgs
{
	public DrawnKeyEventArgs(string key, DrawnKeyModifiers modifiers, bool isRepeat = false)
	{
		Key = key;
		Modifiers = modifiers;
		IsRepeat = isRepeat;
	}

	/// <summary>The typed character for printable keys, the key's name otherwise ("Enter", "ArrowLeft", "F5").</summary>
	public string Key { get; }

	public DrawnKeyModifiers Modifiers { get; }

	public bool IsRepeat { get; }

	/// <summary>The physical key, in the web's KeyboardEvent.code naming ("KeyA", "Digit1"), when the host reports it.</summary>
	public string? Code { get; init; }

	public bool Handled { get; set; }

	public bool Shift => Modifiers.HasFlag(DrawnKeyModifiers.Shift);

	/// <summary>The platform's command modifier: ⌘ on Apple platforms, Ctrl elsewhere.</summary>
	public bool Command => Modifiers.HasFlag(DrawnPlatform.IsApple ? DrawnKeyModifiers.Meta : DrawnKeyModifiers.Control);
}

/// <summary>A key a window received before its focused control (keyboard shortcuts, accelerators).</summary>
public sealed class DrawnPreviewKeyEventArgs : EventArgs
{
	public DrawnPreviewKeyEventArgs(DrawnKeyEventArgs key, bool isKeyUp, IWindow? window, bool isTextInputFocused)
	{
		Key = key;
		IsKeyUp = isKeyUp;
		Window = window;
		IsTextInputFocused = isTextInputFocused;
	}

	public DrawnKeyEventArgs Key { get; }

	public bool IsKeyUp { get; }

	/// <summary>The window the key went to.</summary>
	public IWindow? Window { get; }

	/// <summary>True when a text field has the focus (a shortcut without a modifier should then leave the key alone).</summary>
	public bool IsTextInputFocused { get; }

	/// <summary>Set to keep the key from the focused control.</summary>
	public bool Handled
	{
		get => Key.Handled;
		set => Key.Handled = value;
	}
}
