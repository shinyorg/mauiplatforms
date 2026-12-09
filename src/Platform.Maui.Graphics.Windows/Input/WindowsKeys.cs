namespace Microsoft.Maui.Platform.MauiGraphics.Windows;

/// <summary>
/// Windows key codes in the names the scene uses (the web's KeyboardEvent.key and .code). Platform-neutral: plain
/// numbers in, strings out, so it is unit-tested off Windows.
/// </summary>
public static class WindowsKeys
{
	/// <summary>
	/// The KeyboardEvent.key name of a key that doesn't type a character (Enter, ArrowLeft, F5, Shift, ...), or null for
	/// a character key, whose name is the character the keyboard layout gives it.
	/// </summary>
	public static string? NamedKey(int virtualKey) => virtualKey switch
	{
		0x08 => "Backspace",
		0x09 => "Tab",
		0x0C => "Clear",
		0x0D => "Enter",
		0x10 or 0xA0 or 0xA1 => "Shift",
		0x11 or 0xA2 or 0xA3 => "Control",
		0x12 or 0xA4 or 0xA5 => "Alt",
		0x13 => "Pause",
		0x14 => "CapsLock",
		0x15 => "KanaMode",
		0x19 => "KanjiMode",
		0x1B => "Escape",
		0x1C => "Convert",
		0x1D => "NonConvert",
		0x20 => " ",
		0x21 => "PageUp",
		0x22 => "PageDown",
		0x23 => "End",
		0x24 => "Home",
		0x25 => "ArrowLeft",
		0x26 => "ArrowUp",
		0x27 => "ArrowRight",
		0x28 => "ArrowDown",
		0x2C => "PrintScreen",
		0x2D => "Insert",
		0x2E => "Delete",
		0x2F => "Help",
		0x5B or 0x5C => "Meta",
		0x5D => "ContextMenu",
		0x5F => "Standby",
		>= 0x70 and <= 0x87 => "F" + (virtualKey - 0x70 + 1),
		0x90 => "NumLock",
		0x91 => "ScrollLock",
		0xA6 => "BrowserBack",
		0xA7 => "BrowserForward",
		0xA8 => "BrowserRefresh",
		0xA9 => "BrowserStop",
		0xAA => "BrowserSearch",
		0xAB => "BrowserFavorites",
		0xAC => "BrowserHome",
		0xAD => "AudioVolumeMute",
		0xAE => "AudioVolumeDown",
		0xAF => "AudioVolumeUp",
		0xB0 => "MediaTrackNext",
		0xB1 => "MediaTrackPrevious",
		0xB2 => "MediaStop",
		0xB3 => "MediaPlayPause",
		0xB4 => "LaunchMail",
		0xB5 => "LaunchMediaPlayer",
		0xB6 => "LaunchApplication1",
		0xB7 => "LaunchApplication2",
		0xE5 => "Process",
		_ => null,
	};

	/// <summary>Whether the virtual key is a modifier (Shift, Ctrl, Alt, Windows), which never types.</summary>
	public static bool IsModifier(int virtualKey) => virtualKey is 0x10 or 0x11 or 0x12 or (>= 0xA0 and <= 0xA5) or 0x5B or 0x5C;

	/// <summary>
	/// The key's name: <see cref="NamedKey"/>, else the text the layout types for it (<paramref name="typed"/>, from
	/// ToUnicodeEx with Ctrl and Alt released, so Ctrl+A is "a" as on the web), "Dead" for a dead key, or "" when the
	/// key has no name (the host doesn't dispatch it).
	/// </summary>
	public static string KeyName(int virtualKey, string? typed, bool isDeadKey = false)
	{
		if (NamedKey(virtualKey) is { } named)
			return named;
		if (isDeadKey)
			return "Dead";
		// Control characters (ToUnicodeEx gives them for Enter or Escape with some layouts) aren't key names.
		return typed is { Length: > 0 } text && !char.IsControl(text[0]) ? text : "";
	}

	/// <summary>
	/// The KeyboardEvent.code (the physical key, whatever the layout) for a scan code as WM_KEYDOWN reports it: lParam
	/// bits 16-23, with bit 24 saying it is an extended (E0-prefixed) key. Null for keys without a code.
	/// </summary>
	public static string? Code(int scanCode, bool extended) => extended ? ExtendedCode(scanCode) : BaseCode(scanCode);

	/// <summary>The scan code and extended flag packed in a key message's lParam.</summary>
	public static (int ScanCode, bool Extended) ScanCode(long lParam) => ((int)((lParam >> 16) & 0xFF), ((lParam >> 24) & 1) != 0);

	/// <summary>Whether a WM_KEYDOWN is an auto-repeat (lParam bit 30: the key was already down).</summary>
	public static bool IsRepeat(long lParam) => ((lParam >> 30) & 1) != 0;

	static string? BaseCode(int scan) => scan switch
	{
		0x01 => "Escape",
		>= 0x02 and <= 0x0A => "Digit" + (scan - 0x01),
		0x0B => "Digit0",
		0x0C => "Minus",
		0x0D => "Equal",
		0x0E => "Backspace",
		0x0F => "Tab",
		0x10 => "KeyQ",
		0x11 => "KeyW",
		0x12 => "KeyE",
		0x13 => "KeyR",
		0x14 => "KeyT",
		0x15 => "KeyY",
		0x16 => "KeyU",
		0x17 => "KeyI",
		0x18 => "KeyO",
		0x19 => "KeyP",
		0x1A => "BracketLeft",
		0x1B => "BracketRight",
		0x1C => "Enter",
		0x1D => "ControlLeft",
		0x1E => "KeyA",
		0x1F => "KeyS",
		0x20 => "KeyD",
		0x21 => "KeyF",
		0x22 => "KeyG",
		0x23 => "KeyH",
		0x24 => "KeyJ",
		0x25 => "KeyK",
		0x26 => "KeyL",
		0x27 => "Semicolon",
		0x28 => "Quote",
		0x29 => "Backquote",
		0x2A => "ShiftLeft",
		0x2B => "Backslash",
		0x2C => "KeyZ",
		0x2D => "KeyX",
		0x2E => "KeyC",
		0x2F => "KeyV",
		0x30 => "KeyB",
		0x31 => "KeyN",
		0x32 => "KeyM",
		0x33 => "Comma",
		0x34 => "Period",
		0x35 => "Slash",
		0x36 => "ShiftRight",
		0x37 => "NumpadMultiply",
		0x38 => "AltLeft",
		0x39 => "Space",
		0x3A => "CapsLock",
		>= 0x3B and <= 0x44 => "F" + (scan - 0x3B + 1),
		// Pause arrives as a non-extended 0x45 in WM_KEYDOWN; NumLock is the extended one.
		0x45 => "Pause",
		0x46 => "ScrollLock",
		0x47 => "Numpad7",
		0x48 => "Numpad8",
		0x49 => "Numpad9",
		0x4A => "NumpadSubtract",
		0x4B => "Numpad4",
		0x4C => "Numpad5",
		0x4D => "Numpad6",
		0x4E => "NumpadAdd",
		0x4F => "Numpad1",
		0x50 => "Numpad2",
		0x51 => "Numpad3",
		0x52 => "Numpad0",
		0x53 => "NumpadDecimal",
		0x56 => "IntlBackslash",
		0x57 => "F11",
		0x58 => "F12",
		0x59 => "NumpadEqual",
		>= 0x64 and <= 0x6E => "F" + (scan - 0x64 + 13),
		0x70 => "KanaMode",
		0x73 => "IntlRo",
		0x76 => "F24",
		0x79 => "Convert",
		0x7B => "NonConvert",
		0x7D => "IntlYen",
		0x7E => "NumpadComma",
		_ => null,
	};

	static string? ExtendedCode(int scan) => scan switch
	{
		0x10 => "MediaTrackPrevious",
		0x19 => "MediaTrackNext",
		0x1C => "NumpadEnter",
		0x1D => "ControlRight",
		0x20 => "AudioVolumeMute",
		0x22 => "MediaPlayPause",
		0x24 => "MediaStop",
		0x2E => "AudioVolumeDown",
		0x30 => "AudioVolumeUp",
		0x35 => "NumpadDivide",
		0x37 => "PrintScreen",
		0x38 => "AltRight",
		0x45 => "NumLock",
		0x46 => "Pause",
		0x47 => "Home",
		0x48 => "ArrowUp",
		0x49 => "PageUp",
		0x4B => "ArrowLeft",
		0x4D => "ArrowRight",
		0x4F => "End",
		0x50 => "ArrowDown",
		0x51 => "PageDown",
		0x52 => "Insert",
		0x53 => "Delete",
		0x5B => "MetaLeft",
		0x5C => "MetaRight",
		0x5D => "ContextMenu",
		_ => null,
	};

	/// <summary>
	/// Text a WM_CHAR delivers, assembled from UTF-16 code units: characters outside the BMP arrive as two messages
	/// (high then low surrogate). Returns the text to insert, or null while waiting for the low surrogate or for a
	/// control character (Enter, Backspace, Tab and Escape are handled as keys).
	/// </summary>
	public static string? AppendChar(ref char pendingHighSurrogate, char c)
	{
		if (char.IsHighSurrogate(c))
		{
			pendingHighSurrogate = c;
			return null;
		}
		if (char.IsLowSurrogate(c))
		{
			var high = pendingHighSurrogate;
			pendingHighSurrogate = '\0';
			return high != '\0' ? new string([high, c]) : null;
		}
		pendingHighSurrogate = '\0';
		return char.IsControl(c) ? null : c.ToString();
	}
}
