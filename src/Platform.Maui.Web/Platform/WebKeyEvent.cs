namespace Microsoft.Maui.Platform.Web;

/// <summary>The modifier keys held during a key press.</summary>
[Flags]
public enum WebKeyModifiers
{
	None = 0,
	Control = 1,
	Shift = 2,
	Alt = 4,
	/// <summary>⌘ on a Mac, the Windows key elsewhere.</summary>
	Meta = 8,
}

/// <summary>
/// A key press as <see cref="WebElement.OnKeyDown"/> reports it.
/// </summary>
/// <param name="Key">The DOM <c>KeyboardEvent.key</c>: the character typed (<c>"b"</c>, <c>"B"</c>) or the key's name (<c>"Backspace"</c>, <c>"ArrowLeft"</c>).</param>
/// <param name="Code">The DOM <c>KeyboardEvent.code</c>: the physical key, whatever the layout (<c>"KeyB"</c>).</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="IsRepeat">The key is held down and this is an auto-repeat.</param>
/// <param name="IsEmpty">The element (an input, a text area or a content-editable) held no text when the key was pressed.</param>
public readonly record struct WebKeyEvent(string Key, string Code, WebKeyModifiers Modifiers, bool IsRepeat, bool IsEmpty)
{
	const int ModifierMask = 15, RepeatFlag = 16, EmptyFlag = 32;

	public bool Control => (this.Modifiers & WebKeyModifiers.Control) != 0;

	public bool Shift => (this.Modifiers & WebKeyModifiers.Shift) != 0;

	public bool Alt => (this.Modifiers & WebKeyModifiers.Alt) != 0;

	public bool Meta => (this.Modifiers & WebKeyModifiers.Meta) != 0;

	/// <summary>
	/// The platform's command key is held: ⌘ on a Mac, Ctrl elsewhere. Either is accepted, so a
	/// Ctrl shortcut also works from a PC keyboard plugged into a Mac.
	/// </summary>
	/// <remarks>
	/// Ctrl together with Alt is not a command: that is how AltGr arrives on Windows, and on many
	/// layouts it types a character (<c>@</c>, <c>€</c>, <c>{</c>).
	/// </remarks>
	public bool Command => this.Meta || (this.Control && !this.Alt);

	/// <summary>Unpacks the flags <c>listenKeyDown</c> in maui-web.js sends.</summary>
	public static WebKeyEvent FromFlags(string key, string code, int flags) => new(
		key,
		code,
		(WebKeyModifiers)(flags & ModifierMask),
		(flags & RepeatFlag) != 0,
		(flags & EmptyFlag) != 0);
}
