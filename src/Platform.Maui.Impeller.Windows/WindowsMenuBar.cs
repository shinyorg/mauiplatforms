using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Windows.Interop;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// A window's MenuBarItems as its native menu bar (an HMENU): sub-menus, separators, disabled items and each item's
/// first keyboard accelerator shown right-aligned ("Save\tCtrl+S"). Choosing an item arrives as WM_COMMAND; the
/// accelerators themselves are matched against key presses the scene didn't handle, with the drawn menus' rules
/// (<see cref="ImpellerMenus.FindAccelerator"/>), rather than through a Win32 accelerator table.
/// </summary>
sealed class WindowsMenuBar(nint hwnd)
{
	readonly Dictionary<int, IMenuElement> _commands = new();
	IReadOnlyList<IMenuBarItem> _items = [];
	nint _menu;
	int _nextId = 1;

	/// <summary>Whether the window shows a menu bar (it is part of the window frame, outside the client area).</summary>
	public bool HasMenu => _menu != 0;

	public nint Handle => _menu;

	public void Set(IReadOnlyList<IMenuBarItem> items)
	{
		_items = items;
		var previous = _menu;
		_commands.Clear();
		_nextId = 1;
		_menu = items.Count == 0 ? 0 : Build(items);
		User32.SetMenu(hwnd, _menu);
		User32.DrawMenuBar(hwnd);
		if (previous != 0)
			User32.DestroyMenu(previous);
	}

	nint Build(IReadOnlyList<IMenuBarItem> items)
	{
		var bar = User32.CreateMenu();
		foreach (var top in items)
			User32.AppendMenuW(bar, WinApi.MF_POPUP | Disabled(top.IsEnabled), (nuint)Popup(top.OfType<IMenuElement>()), WindowsMenuText.Label(top.Text, null));
		return bar;
	}

	nint Popup(IEnumerable<IMenuElement> elements)
	{
		var menu = User32.CreatePopupMenu();
		foreach (var element in elements)
			Append(menu, element);
		return menu;
	}

	void Append(nint menu, IMenuElement element)
	{
		switch (element)
		{
			case IMenuFlyoutSeparator:
				User32.AppendMenuW(menu, WinApi.MF_SEPARATOR, 0, null);
				break;
			case IMenuFlyoutSubItem sub:
				User32.AppendMenuW(menu, WinApi.MF_POPUP | Disabled(sub.IsEnabled), (nuint)Popup(sub.OfType<IMenuElement>()), WindowsMenuText.Label(sub.Text, null));
				break;
			case IMenuFlyoutItem item:
				User32.AppendMenuW(menu, WinApi.MF_STRING | Disabled(item.IsEnabled), (nuint)Register(item), WindowsMenuText.Label(item.Text, item.KeyboardAccelerators?.FirstOrDefault()));
				break;
			default:
				User32.AppendMenuW(menu, WinApi.MF_STRING | Disabled(element.IsEnabled), (nuint)Register(element), WindowsMenuText.Label((element as IText)?.Text, null));
				break;
		}
	}

	static uint Disabled(bool enabled) => enabled ? 0 : WinApi.MF_GRAYED;

	int Register(IMenuElement element)
	{
		var id = _nextId++;
		_commands[id] = element;
		return id;
	}

	/// <summary>WM_COMMAND from the menu (the id is wParam's low word).</summary>
	public bool OnCommand(int id)
	{
		if (!_commands.TryGetValue(id, out var element))
			return false;
		element.Clicked();
		return true;
	}

	/// <summary>Runs the menu item whose accelerator this key press matches, if any.</summary>
	public bool TryAccelerator(string key, ImpellerKeyModifiers modifiers, string? code)
	{
		if (_items.Count == 0)
			return false;
		var args = new ImpellerKeyEventArgs(key, modifiers) { Code = code };
		var item = ImpellerMenus.FindAccelerator(_items.SelectMany(i => i.OfType<IMenuElement>()), args);
		if (item is null)
			return false;
		item.Clicked();
		return true;
	}

	/// <summary>The window is gone: Windows destroyed the menu attached to it.</summary>
	public void Detach()
	{
		_menu = 0;
		_commands.Clear();
	}

	/// <summary>Takes the menu off the window (fullscreen) or puts it back.</summary>
	public void SetVisible(bool visible)
	{
		User32.SetMenu(hwnd, visible ? _menu : 0);
		User32.DrawMenuBar(hwnd);
	}
}
