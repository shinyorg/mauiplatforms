using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Shiny.Controls.Keyboard;
using Shiny.Maui.Controls.Web.Interop;

namespace Shiny.Maui.Controls.Web;

/// <summary>
/// The browser key source for Shiny keyboard shortcuts. The package supplies one per native platform
/// (Windows, Android, iOS, and AppKit/GTK/Catalyst through the Desktop add-on) and none for a browser,
/// so shortcuts declared with <c>KeyboardShortcuts.Shortcuts</c> never fired. This feeds the document's
/// key presses and releases to the same shortcut engine.
/// </summary>
static class WebKeyboardShortcuts
{
	const string ManagerType = "Shiny.Maui.Controls.KeyboardShortcutManager, Shiny.Maui.Controls";
	const int Ctrl = 1, Shift = 2, Alt = 4, Meta = 8, Repeat = 16, TextInput = 32, AltGraph = 64, KeyUp = 128;

	static readonly List<WeakReference<Window>> windows = new();
	static bool listening;

	public static void Install() => SetPlatformAttach(null, Attach);

	static IDisposable? Attach(Window window, object platformView)
	{
		lock (windows)
			windows.Add(new WeakReference<Window>(window));
		_ = StartAsync();
		return new Detach(window);
	}

	static async Task StartAsync()
	{
		if (listening)
			return;
		listening = true;
		await ControlsJs.EnsureLoadedAsync();
		ControlsJs.ListenKeys(OnKey);
	}

	/// <summary>The window most recently attached that is still open: a browser page has one keyboard.</summary>
	static Window? CurrentWindow()
	{
		lock (windows)
		{
			windows.RemoveAll(w => !w.TryGetTarget(out _));
			return windows.Count > 0 && windows[^1].TryGetTarget(out var window) ? window : null;
		}
	}

	static bool OnKey(string key, string code, int flags)
	{
		if (key is "Control" or "Shift" or "Alt" or "Meta" or "AltGraph")
			return false;

		var modifiers = KeyModifiers.None;
		if ((flags & Ctrl) != 0) modifiers |= KeyModifiers.Control;
		if ((flags & Shift) != 0) modifiers |= KeyModifiers.Shift;
		if ((flags & Alt) != 0) modifiers |= KeyModifiers.Alt;
		if ((flags & Meta) != 0) modifiers |= KeyModifiers.Meta;

		var stroke = new KeyStroke
		{
			Code = String.IsNullOrEmpty(code) ? null : code,
			// KeyboardEvent.key is the typed character for printable keys, a name ("Enter") otherwise.
			Character = IsCharacter(key) ? key : null,
			Modifiers = modifiers,
			IsRepeat = (flags & Repeat) != 0,
			IsKeyUp = (flags & KeyUp) != 0,
			IsTextInputFocused = (flags & TextInput) != 0,
			IsAltGraph = (flags & AltGraph) != 0,
		};
		return Process(null, stroke, CurrentWindow());
	}

	static bool IsCharacter(string key)
		=> key.Length == 1 || (key.Length == 2 && Char.IsSurrogatePair(key[0], key[1]));

	sealed class Detach(Window window) : IDisposable
	{
		public void Dispose()
		{
			lock (windows)
				windows.RemoveAll(w => !w.TryGetTarget(out var target) || target == window);
		}
	}

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "set_PlatformAttach")]
	static extern void SetPlatformAttach([UnsafeAccessorType(ManagerType)] object? manager, Func<Window, object, IDisposable?>? value);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "Process")]
	static extern bool Process([UnsafeAccessorType(ManagerType)] object? manager, KeyStroke stroke, Window? window);
}
