using Microsoft.Maui.Platform.Skia;

namespace Shiny.Maui.Controls.Skia.Handlers;

/// <summary>
/// A key press as <see cref="OfficeKeyRouter"/> reads it: the backend's DOM key name, the modifiers, and whether the
/// field it was pressed in held no text.
/// </summary>
/// <param name="Key">The DOM <c>KeyboardEvent.key</c> name ("a", "Backspace", "ArrowLeft"), which every Skia host reports.</param>
/// <param name="Modifiers">The modifiers held.</param>
/// <param name="IsEmpty">The text field held no text when the key was pressed.</param>
readonly record struct OfficeKey(string Key, SkiaKeyModifiers Modifiers, bool IsEmpty)
{
	public static OfficeKey From(SkiaKeyEventArgs e, bool isEmpty) => new(e.Key, e.Modifiers, isEmpty);

	public bool Control => Modifiers.HasFlag(SkiaKeyModifiers.Control);

	public bool Shift => Modifiers.HasFlag(SkiaKeyModifiers.Shift);

	public bool Alt => Modifiers.HasFlag(SkiaKeyModifiers.Alt);

	public bool Meta => Modifiers.HasFlag(SkiaKeyModifiers.Meta);

	/// <summary>
	/// The command key is held: ⌘ on a Mac, Ctrl elsewhere. Either is accepted, so a Ctrl shortcut also works from a PC
	/// keyboard plugged into a Mac (as the DOM backend's router does).
	/// </summary>
	/// <remarks>
	/// Ctrl together with Alt is not a command: that is how AltGr arrives on Windows, and on many layouts it types a
	/// character (<c>@</c>, <c>€</c>, <c>{</c>).
	/// </remarks>
	public bool Command => Meta || (Control && !Alt);
}
