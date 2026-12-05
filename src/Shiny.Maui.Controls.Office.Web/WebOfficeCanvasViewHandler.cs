using Microsoft.Maui.Platform.Web;
using Microsoft.Maui.Platform.Web.Skia.Handlers;
using Shiny.Controls.Office.Spreadsheet.View;

namespace Shiny.Maui.Controls.Office.Web;

/// <summary>
/// <see cref="WebSKCanvasViewHandler"/>, plus the keyboard for a <see cref="SpreadsheetView"/>'s grid.
/// </summary>
/// <remarks>
/// The grid is a canvas, which a browser never gives the keyboard to, so on the web typing on a selected
/// cell did nothing, and neither did the arrows, F2 or Delete. A canvas inside a spreadsheet is made
/// focusable, takes the focus when pressed, and sends its keys to <see cref="SpreadsheetView.HandleKey"/>:
/// a printable key opens the cell's editor with that character, as in Excel. Once the editor is open it
/// has the focus, so typing goes to it. Every other canvas behaves exactly as the base handler.
/// </remarks>
public class WebOfficeCanvasViewHandler : WebSKCanvasViewHandler
{
	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
		if (Sheet is null)
			return;

		platformView.SetAttribute("tabindex", "0");
		// The sheet draws its own selection; the browser's focus ring around the whole grid is noise.
		platformView.SetStyle("outline", "none");
		// The canvas takes the focus when pressed (the touch handling cancels the press's default action,
		// which is what would focus it), unless the press left a text field with the focus: the second
		// press of a double-click opens the cell editor, and taking the focus from it would close it again.
		Track(platformView.OnPointer("pointerdown", (_, _, _) => FocusUnlessEditing(platformView)));
		Track(platformView.OnKeyDown(e => Sheet is { } sheet && SheetKeys.Route(sheet, e)));
	}

	static void FocusUnlessEditing(WebElement canvas)
	{
		if (!WebElement.TextInputHasFocus)
			canvas.Focus();
	}

	SpreadsheetView? Sheet => VirtualView is Element element ? Ancestors(element).OfType<SpreadsheetView>().FirstOrDefault() : null;

	static IEnumerable<Element> Ancestors(Element element)
	{
		for (var parent = element.Parent; parent is not null; parent = parent.Parent)
			yield return parent;
	}
}

/// <summary>Browser key presses to <see cref="SpreadsheetView.HandleKey"/>, which takes browser key names.</summary>
static class SheetKeys
{
	public static bool Route(SpreadsheetView sheet, WebKeyEvent e)
		=> !IsModifierKey(e.Key) && sheet.HandleKey(e.Key, Modifiers(e));

	internal static SheetKeyModifiers Modifiers(WebKeyEvent e)
	{
		// Ctrl+Alt without ⌘ is AltGr typing a character (@, €): a keystroke, not a shortcut.
		var altGr = e.Control && e.Alt && !e.Meta;
		var modifiers = SheetKeyModifiers.None;
		if (e.Shift)
			modifiers |= SheetKeyModifiers.Shift;
		if (e.Control && !altGr)
			modifiers |= SheetKeyModifiers.Control;
		if (e.Alt && !altGr)
			modifiers |= SheetKeyModifiers.Alt;
		if (e.Meta)
			modifiers |= SheetKeyModifiers.Meta;
		return modifiers;
	}

	static bool IsModifierKey(string key) => key is "Shift" or "Control" or "Alt" or "Meta" or "AltGraph" or "CapsLock";
}
