using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Runs a menu item when its <c>KeyboardAccelerators</c> shortcut is pressed: the active window's menu bar is searched
/// on every key press, so menus that change with the page (<c>Page.MenuBarItems</c>), disabled items and shortcuts set
/// at run time all behave as they do on Windows and Mac.
/// </summary>
/// <remarks>
/// On a Mac, a shortcut with <c>Ctrl</c> (the usual cross-platform choice) is pressed with ⌘, and menus show it that
/// way. Shortcuts the browser keeps for itself (new window, close tab, switch tab) never reach the page.
/// </remarks>
internal static class WebKeyboardAccelerators
{
	const int CtrlFlag = 1, ShiftFlag = 2, AltFlag = 4, MetaFlag = 8, EditableFlag = 16;

	static bool s_started;
	static bool? s_isMac;

	internal static bool IsMac => s_isMac ??= OperatingSystem.IsBrowser() && Dom.IsMac();

	public static void Start()
	{
		if (s_started || !OperatingSystem.IsBrowser())
			return;
		s_started = true;
		Dom.ListenShortcuts(OnKeyDown);
	}

	static bool OnKeyDown(string key, string code, int flags)
	{
		WebSynchronizationContext.Install();
		// Plain keys belong to the text field being typed in.
		var commandKey = (flags & (CtrlFlag | AltFlag | MetaFlag)) != 0;
		if (!commandKey && (flags & EditableFlag) != 0)
			return false;
		if (WebMauiApplication.Current.ActiveWindow is not IMenuBarElement { MenuBar: { } menuBar })
			return false;

		foreach (var menu in menuBar)
		{
			if (menu.IsEnabled && Find(menu, key, code, flags) is { } item)
			{
				WebMenu.Close();
				item.Clicked();
				return true;
			}
		}
		return false;
	}

	static IMenuFlyoutItem? Find(IEnumerable<IMenuElement> items, string key, string code, int flags)
	{
		foreach (var element in items)
		{
			if (!element.IsEnabled)
				continue;
			if (element is IMenuFlyoutSubItem submenu)
			{
				if (Find(submenu, key, code, flags) is { } nested)
					return nested;
			}
			else if (element is IMenuFlyoutItem item && item.KeyboardAccelerators?.Any(a => Matches(a, key, code, flags, IsMac)) == true)
			{
				return item;
			}
		}
		return null;
	}

	internal static bool Matches(IKeyboardAccelerator accelerator, string key, string code, int flags, bool mac)
	{
		var modifiers = accelerator.Modifiers;
		var wantCtrl = modifiers.HasFlag(KeyboardAcceleratorModifiers.Ctrl);
		var wantMeta = modifiers.HasFlag(KeyboardAcceleratorModifiers.Cmd) || modifiers.HasFlag(KeyboardAcceleratorModifiers.Windows);
		var ctrl = (flags & CtrlFlag) != 0;
		var meta = (flags & MetaFlag) != 0;

		if (mac && wantCtrl && !wantMeta)
		{
			// ⌘ on a Mac, where Windows uses Ctrl; Control itself still works.
			if (ctrl == meta)
				return false;
		}
		else if (ctrl != wantCtrl || meta != wantMeta)
		{
			return false;
		}

		if (((flags & ShiftFlag) != 0) != modifiers.HasFlag(KeyboardAcceleratorModifiers.Shift)
			|| ((flags & AltFlag) != 0) != modifiers.HasFlag(KeyboardAcceleratorModifiers.Alt))
			return false;

		return KeyMatches(accelerator.Key, key, code);
	}

	// key is what the key types (it changes with Shift and Alt), code the physical key: compare letters and digits by
	// their physical key, so Shift+1 and ⌥B still match "1" and "B".
	static bool KeyMatches(string? wanted, string key, string code)
	{
		if (string.IsNullOrEmpty(wanted))
			return false;
		if (wanted.Length == 1 && char.IsAsciiLetter(wanted[0]))
			return code == "Key" + char.ToUpperInvariant(wanted[0]);
		if (wanted.Length == 1 && char.IsAsciiDigit(wanted[0]))
			return code == "Digit" + wanted || code == "Numpad" + wanted;
		if (string.Equals(wanted, "Space", StringComparison.OrdinalIgnoreCase))
			return key == " ";
		return string.Equals(wanted, key, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(wanted, code, StringComparison.OrdinalIgnoreCase);
	}
}
