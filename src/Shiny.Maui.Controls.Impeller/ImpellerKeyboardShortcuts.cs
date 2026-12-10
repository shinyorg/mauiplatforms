using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Impeller;
using Shiny.Controls.Keyboard;

namespace Shiny.Maui.Controls.Impeller;

/// <summary>
/// The Impeller backend's key source for Shiny keyboard shortcuts. The package supplies one per native platform and none
/// for a drawn backend, so shortcuts declared with <c>KeyboardShortcuts.Shortcuts</c> never fired. Every window's key
/// presses and releases go to the same shortcut engine, before the focused control sees them (as the native sources
/// do), through <see cref="ImpellerRoot.PreviewKeyDown"/>.
/// </summary>
static class ImpellerKeyboardShortcuts
{
	const string ManagerType = "Shiny.Maui.Controls.KeyboardShortcutManager, Shiny.Maui.Controls";
	static bool s_installed;

	public static void Install()
	{
		if (s_installed)
			return;
		s_installed = true;
		// Windows attach through the manager as on every platform; the keys come from the roots themselves.
		SetPlatformAttach(null, static (_, _) => NoDetach.Instance);
		ImpellerRoot.PreviewKeyDown += (sender, e) => e.Handled |= OnKey(sender, e, keyUp: false);
		ImpellerRoot.PreviewKeyUp += (sender, e) => e.Handled |= OnKey(sender, e, keyUp: true);
	}

	static bool OnKey(object? sender, ImpellerKeyEventArgs e, bool keyUp)
	{
		if (sender is not ImpellerRoot root || e.Key is "Control" or "Shift" or "Alt" or "Meta" or "AltGraph")
			return false;

		var modifiers = KeyModifiers.None;
		if (e.Modifiers.HasFlag(ImpellerKeyModifiers.Control))
			modifiers |= KeyModifiers.Control;
		if (e.Modifiers.HasFlag(ImpellerKeyModifiers.Shift))
			modifiers |= KeyModifiers.Shift;
		if (e.Modifiers.HasFlag(ImpellerKeyModifiers.Alt))
			modifiers |= KeyModifiers.Alt;
		if (e.Modifiers.HasFlag(ImpellerKeyModifiers.Meta))
			modifiers |= KeyModifiers.Meta;

		var stroke = new KeyStroke
		{
			Code = e.Code ?? CodeFor(e.Key),
			// The key name is the typed character for printable keys, a name ("Enter") otherwise.
			Character = IsCharacter(e.Key) ? e.Key : null,
			Modifiers = modifiers,
			IsRepeat = e.IsRepeat,
			IsKeyUp = keyUp,
			IsTextInputFocused = root.IsTextInputFocused,
		};
		return Process(null, stroke, root.VirtualWindow as Window);
	}

	static bool IsCharacter(string key)
		=> key.Length == 1 || (key.Length == 2 && char.IsSurrogatePair(key[0], key[1]));

	/// <summary>
	/// The physical key (KeyboardEvent.code naming) for hosts that only report the key: letters, digits, the space bar and
	/// US-layout punctuation by character; named keys (ArrowLeft, Enter, F5) share their code's name.
	/// </summary>
	static string? CodeFor(string key) => key switch
	{
		{ Length: 1 } when char.IsAsciiLetter(key[0]) => "Key" + char.ToUpperInvariant(key[0]),
		{ Length: 1 } when char.IsAsciiDigit(key[0]) => "Digit" + key,
		" " => "Space",
		"," or "<" => "Comma",
		"." or ">" => "Period",
		"/" or "?" => "Slash",
		";" or ":" => "Semicolon",
		"'" or "\"" => "Quote",
		"[" or "{" => "BracketLeft",
		"]" or "}" => "BracketRight",
		"\\" or "|" => "Backslash",
		"-" or "_" => "Minus",
		"=" or "+" => "Equal",
		"`" or "~" => "Backquote",
		{ Length: > 1 } => key,
		_ => null,
	};

	sealed class NoDetach : IDisposable
	{
		public static readonly NoDetach Instance = new();

		public void Dispose()
		{
		}
	}

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "set_PlatformAttach")]
	static extern void SetPlatformAttach([UnsafeAccessorType(ManagerType)] object? manager, Func<Window, object, IDisposable?>? value);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "Process")]
	static extern bool Process([UnsafeAccessorType(ManagerType)] object? manager, KeyStroke stroke, Window? window);
}
