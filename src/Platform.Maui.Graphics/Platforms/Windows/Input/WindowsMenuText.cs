using System.Text;

namespace Microsoft.Maui.Platform.MauiGraphics.Windows;

/// <summary>Menu item labels for a native HMENU. Platform-neutral (unit-tested off Windows).</summary>
public static class WindowsMenuText
{
	/// <summary>
	/// A MAUI menu item's text and first keyboard accelerator as an HMENU label: '&amp;' doubled (a single one marks
	/// the mnemonic letter), then a tab and the shortcut ("Save\tCtrl+S"), which Windows right-aligns.
	/// </summary>
	public static string Label(string? text, IKeyboardAccelerator? accelerator)
	{
		var label = (text ?? string.Empty).Replace("&", "&&", StringComparison.Ordinal);
		return accelerator is { Key: { Length: > 0 } } ? label + "\t" + Shortcut(accelerator.Modifiers, accelerator.Key) : label;
	}

	/// <summary>A shortcut as Windows writes it: "Ctrl+Shift+S". ⌘ (Cmd) is Ctrl here, as the drawn menus treat it.</summary>
	public static string Shortcut(KeyboardAcceleratorModifiers modifiers, string key)
	{
		var text = new StringBuilder();
		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Ctrl) || modifiers.HasFlag(KeyboardAcceleratorModifiers.Cmd))
			text.Append("Ctrl+");
		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Alt))
			text.Append("Alt+");
		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Shift))
			text.Append("Shift+");
		if (modifiers.HasFlag(KeyboardAcceleratorModifiers.Windows))
			text.Append("Win+");
		text.Append(key.Length == 1 ? key.ToUpperInvariant() : key);
		return text.ToString();
	}
}
