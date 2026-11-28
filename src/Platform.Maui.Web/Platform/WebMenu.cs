using System.Text;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Pop-up menus for the menu bar (<see cref="WebMenuBar"/>) and context menus (<c>FlyoutBase.ContextFlyout</c>): a
/// panel of MenuFlyoutItems, MenuFlyoutSubItems (opening to the side) and MenuFlyoutSeparators, built from the live
/// .NET MAUI menu when it opens, so Text, IsEnabled, icons and shortcuts are always current. A click outside, Escape,
/// or choosing an item closes it.
/// </summary>
internal static class WebMenu
{
	sealed record Panel(WebElement Element, List<IDisposable> Subscriptions);

	static readonly List<Panel> s_panels = new();
	static Action? s_onClose;

	public static bool IsOpen => s_panels.Count > 0;

	/// <summary>Opens a menu at a point in the viewport, closing any menu already open.</summary>
	public static void Show(IEnumerable<IMenuElement> items, double x, double y, IFontManager? fonts, Action? onClose = null)
	{
		Close();
		s_onClose = onClose;
		Open(items, x, y, flipX: null, level: 0, fonts);
		Dom.MenuWatch(Close);
	}

	public static void Close()
	{
		if (s_panels.Count == 0 && s_onClose is null)
			return;
		CloseFrom(0);
		Dom.MenuUnwatch();
		var onClose = s_onClose;
		s_onClose = null;
		onClose?.Invoke();
	}

	static void CloseFrom(int level)
	{
		while (s_panels.Count > level)
		{
			var panel = s_panels[^1];
			s_panels.RemoveAt(s_panels.Count - 1);
			foreach (var subscription in panel.Subscriptions)
				subscription.Dispose();
			panel.Element.Detach();
		}
	}

	static void Open(IEnumerable<IMenuElement> items, double x, double y, double? flipX, int level, IFontManager? fonts)
	{
		CloseFrom(level);
		var element = new WebElement("div", "maui-menu");
		element.SetAttribute("role", "menu");
		var panel = new Panel(element, new List<IDisposable>());
		foreach (var item in items)
			element.Append(Row(item, level, panel, fonts));
		new WebElement(Dom.GetBody()).Append(element);
		s_panels.Add(panel);
		Dom.PlaceMenu(element.Js, x, y, flipX ?? -1);
	}

	static WebElement Row(IMenuElement item, int level, Panel panel, IFontManager? fonts)
	{
		if (item is IMenuFlyoutSeparator)
		{
			var separator = new WebElement("div", "maui-menu-separator");
			separator.SetAttribute("role", "separator");
			return separator;
		}

		var row = new WebElement("button", "maui-menu-item");
		row.SetAttribute("type", "button");
		row.SetAttribute("role", "menuitem");
		row.SetProperty("disabled", !item.IsEnabled);

		var icon = new WebElement("img", "maui-menu-icon");
		icon.SetAttribute("alt", "");
		row.Append(icon);
		if (item.Source is { } source)
			_ = LoadIconAsync(icon, source, fonts);

		var text = new WebElement("span", "maui-menu-text");
		text.SetText(item.Text);
		row.Append(text);

		var submenu = item as IMenuFlyoutSubItem;
		var shortcut = new WebElement("span", "maui-menu-shortcut");
		if (submenu is not null)
		{
			shortcut.SetText("›");
			row.SetAttribute("aria-haspopup", "menu");
		}
		else if (item is IMenuFlyoutItem { KeyboardAccelerators: [var accelerator, ..] })
		{
			shortcut.SetText(FormatShortcut(accelerator));
		}
		row.Append(shortcut);

		void OpenSubmenu()
		{
			var r = Dom.ElementRect(row.Js);
			Open(submenu!, r[0] + r[2] - 4, r[1] - 5, flipX: r[0] + 4, level + 1, fonts);
		}

		panel.Subscriptions.Add(row.On("pointerenter", () =>
		{
			if (!item.IsEnabled)
				return;
			if (submenu is not null)
				OpenSubmenu();
			else
				CloseFrom(level + 1);
		}));
		panel.Subscriptions.Add(row.On("click", () =>
		{
			if (!item.IsEnabled)
				return;
			if (submenu is not null)
			{
				OpenSubmenu();
				return;
			}
			Close();
			item.Clicked();
		}));
		return row;
	}

	static async Task LoadIconAsync(WebElement icon, IImageSource source, IFontManager? fonts)
	{
		var url = await WebImageSource.ResolveAsync(source, fonts);
		if (url is not null)
		{
			icon.SetAttribute("src", url);
			icon.AddClass("loaded");
		}
	}

	/// <summary>
	/// A shortcut as the platform writes it: "Ctrl+Shift+B" on Windows and Linux, "⇧⌘B" on a Mac, where a Ctrl
	/// shortcut is pressed with ⌘ (see <see cref="WebKeyboardAccelerators"/>).
	/// </summary>
	internal static string FormatShortcut(IKeyboardAccelerator accelerator) => FormatShortcut(accelerator, WebKeyboardAccelerators.IsMac);

	internal static string FormatShortcut(IKeyboardAccelerator accelerator, bool mac)
	{
		var modifiers = accelerator.Modifiers;
		var key = accelerator.Key ?? string.Empty;
		key = key.Length == 1 ? key.ToUpperInvariant() : key;
		var text = new StringBuilder();
		if (mac)
		{
			var command = modifiers.HasFlag(KeyboardAcceleratorModifiers.Cmd) || modifiers.HasFlag(KeyboardAcceleratorModifiers.Windows);
			var control = modifiers.HasFlag(KeyboardAcceleratorModifiers.Ctrl);
			if (control && command)
				text.Append('⌃');
			if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Alt))
				text.Append('⌥');
			if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Shift))
				text.Append('⇧');
			if (control || command)
				text.Append('⌘');
			return text.Append(key).ToString();
		}

		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Ctrl))
			text.Append("Ctrl+");
		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Alt))
			text.Append("Alt+");
		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Shift))
			text.Append("Shift+");
		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Cmd) || modifiers.HasFlag(KeyboardAcceleratorModifiers.Windows))
			text.Append("Win+");
		return text.Append(key).ToString();
	}
}
