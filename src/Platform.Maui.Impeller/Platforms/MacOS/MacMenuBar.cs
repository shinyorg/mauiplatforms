using AppKit;

namespace Microsoft.Maui.Platform.Impeller.MacOS;

/// <summary>MAUI menus (MenuBarItem, MenuFlyoutItem, sub-items, separators) as AppKit menu items.</summary>
static class MacMenuBar
{
	public static IEnumerable<NSMenuItem> Items(IReadOnlyList<IMenuBarItem> bar) => bar.Select(top =>
	{
		var item = new NSMenuItem(top.Text ?? string.Empty) { Enabled = top.IsEnabled };
		item.Submenu = Menu(top.Text ?? string.Empty, top.OfType<IMenuElement>());
		return item;
	});

	static NSMenu Menu(string title, IEnumerable<IMenuElement> elements)
	{
		var menu = new NSMenu(title) { AutoEnablesItems = false };
		foreach (var element in elements)
			menu.AddItem(Item(element));
		return menu;
	}

	static NSMenuItem Item(IMenuElement element) => element switch
	{
		IMenuFlyoutSeparator => NSMenuItem.SeparatorItem,
		IMenuFlyoutSubItem sub => new NSMenuItem(sub.Text ?? string.Empty)
		{
			Enabled = sub.IsEnabled,
			Submenu = Menu(sub.Text ?? string.Empty, sub.OfType<IMenuElement>()),
		},
		IMenuFlyoutItem flyoutItem => Command(flyoutItem),
		_ => new NSMenuItem((element as IText)?.Text ?? string.Empty, (_, _) => element.Clicked()) { Enabled = element.IsEnabled },
	};

	static NSMenuItem Command(IMenuFlyoutItem flyoutItem)
	{
		var item = new NSMenuItem(flyoutItem.Text ?? string.Empty, (_, _) => flyoutItem.Clicked()) { Enabled = flyoutItem.IsEnabled };
		var accelerator = flyoutItem.KeyboardAccelerators?.FirstOrDefault();
		if (accelerator is { Key: { Length: > 0 } key })
		{
			var modifiers = accelerator.Modifiers;
			// Ctrl and ⌘ are one on the Mac, as ImpellerMenus treats them for the drawn bar.
			var mask = (NSEventModifierMask)0;
			if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Ctrl) || modifiers.HasFlag(KeyboardAcceleratorModifiers.Cmd))
				mask |= NSEventModifierMask.CommandKeyMask;
			if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Shift))
				mask |= NSEventModifierMask.ShiftKeyMask;
			if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Alt))
				mask |= NSEventModifierMask.AlternateKeyMask;
			item.KeyEquivalent = key.ToLowerInvariant();
			item.KeyEquivalentModifierMask = mask;
		}
		return item;
	}
}
