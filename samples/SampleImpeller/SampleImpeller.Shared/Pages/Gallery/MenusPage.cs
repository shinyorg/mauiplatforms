using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace SampleImpeller.Pages;

/// <summary>Page.MenuBarItems in the window's menu bar, KeyboardAccelerators, and FlyoutBase.ContextFlyout.</summary>
public class MenusPage : SpecimenPage
{
	readonly Label _text = new() { Text = "The quick brown fox jumps over the lazy dog.", FontSize = 20 };
	readonly Label _readout;
	readonly Label _contextReadout;

	public MenusPage() : base("Menus & Shortcuts",
		"A page's MenuBarItems join the menu bar along the top of the window while the page is shown, as on Windows. "
		+ "Their KeyboardAccelerators run them from the keyboard (on a Mac, Ctrl shortcuts are pressed with ⌘), and "
		+ "FlyoutBase.ContextFlyout opens a menu on right-click or a long press.")
	{
		var bold = Item("Bold", () => Toggle(FontAttributes.Bold), KeyboardAcceleratorModifiers.Ctrl | KeyboardAcceleratorModifiers.Shift, "B");
		var italic = Item("Italic", () => Toggle(FontAttributes.Italic), KeyboardAcceleratorModifiers.Ctrl | KeyboardAcceleratorModifiers.Shift, "I");
		var size = new MenuFlyoutSubItem { Text = "Text Size" };
		foreach (var points in new[] { 16, 20, 28 })
			size.Add(Item($"{points} pt", () => { _text.FontSize = points; Report($"FontSize = {points}"); }));

		var format = new MenuBarItem { Text = "Format" };
		format.Add(bold);
		format.Add(italic);
		format.Add(new MenuFlyoutSeparator());
		format.Add(size);
		format.Add(new MenuFlyoutSeparator());
		format.Add(Item("Reset", () => { _text.FontAttributes = FontAttributes.None; _text.FontSize = 20; Report("Reset"); }));
		MenuBarItems.Add(format);

		_readout = Specimen("A page menu",
			"Open Format in the menu bar, or press Ctrl+Shift+B and Ctrl+Shift+I (⇧⌘B and ⇧⌘I on a Mac).",
			_text, "Choose a menu item");

		var tile = new Border
		{
			Padding = new Thickness(18, 14),
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			HorizontalOptions = LayoutOptions.Start,
			Content = new Label { Text = "📄  Quarterly report.pdf", FontSize = 16 },
		};
		Theme.Bind(tile, Border.StrokeProperty, Theme.Muted);
		var menu = new MenuFlyout();
		menu.Add(Item("Open", () => ReportContext("Open")));
		menu.Add(Item("Rename", () => ReportContext("Rename")));
		var share = new MenuFlyoutSubItem { Text = "Share" };
		share.Add(Item("Email", () => ReportContext("Share > Email")));
		share.Add(Item("Copy link", () => ReportContext("Share > Copy link")));
		menu.Add(share);
		menu.Add(new MenuFlyoutSeparator());
		menu.Add(Item("Delete", () => ReportContext("Delete")));
		FlyoutBase.SetContextFlyout(tile, menu);
		_contextReadout = Specimen("A context menu", "Right-click the file, or press and hold it on a touch screen.", tile, "Right-click the file");
	}

	static MenuFlyoutItem Item(string text, Action clicked, KeyboardAcceleratorModifiers modifiers = KeyboardAcceleratorModifiers.None, string? key = null)
	{
		var item = new MenuFlyoutItem { Text = text };
		item.Clicked += (_, _) => clicked();
		if (key is not null)
			item.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = modifiers, Key = key });
		return item;
	}

	void Toggle(FontAttributes attribute)
	{
		_text.FontAttributes ^= attribute;
		Report($"FontAttributes = {_text.FontAttributes}");
	}

	void Report(string text) => _readout.Text = text;

	void ReportContext(string text) => _contextReadout.Text = $"Chose {text}";
}
