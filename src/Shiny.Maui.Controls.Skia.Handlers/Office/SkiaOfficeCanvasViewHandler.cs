using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.SkiaSharpViews;
using Shiny.Controls.Office.Spreadsheet.View;
using Shiny.Maui.Controls.Office;

namespace Shiny.Maui.Controls.Skia.Handlers;

/// <summary>
/// The backend's <see cref="SKCanvasViewHandler"/>, plus the keyboard for a <see cref="SpreadsheetView"/>'s grid. The
/// port of the DOM web backend's <c>WebOfficeCanvasViewHandler</c>.
/// </summary>
/// <remarks>
/// The grid is an SKCanvasView, which never takes the keyboard, so typing on a selected cell did nothing, and neither
/// did the arrows, F2 or Delete. A canvas inside a spreadsheet is focusable, so a press focuses it (the window's
/// click-to-focus) and so does the sheet's own <c>canvas.Focus()</c> when a cell edit ends; its keys go to
/// <see cref="SpreadsheetView.HandleKey"/>: a printable key opens the cell's editor with that character, as in Excel.
/// Once the editor is open it has the focus, so typing goes to it, and a press on the grid commits the edit as the
/// editor loses the focus. Every other canvas behaves exactly as the base handler.
/// </remarks>
public class SkiaOfficeCanvasViewHandler : SKCanvasViewHandler
{
	protected override void ConnectHandler(SkiaCanvasViewNode platformView)
	{
		base.ConnectHandler(platformView);
		platformView.IsFocusable = Sheet is not null;
		platformView.KeyDown += OnKeyDown;
	}

	protected override void DisconnectHandler(SkiaCanvasViewNode platformView)
	{
		platformView.KeyDown -= OnKeyDown;
		platformView.IsFocusable = false;
		base.DisconnectHandler(platformView);
	}

	void OnKeyDown(object? sender, SkiaKeyEventArgs e)
	{
		if (!e.Handled && Sheet is { } sheet)
			e.Handled = SheetKeys.Route(sheet, e);
	}

	SpreadsheetView? Sheet => CurrentView is Element element ? Ancestors(element).OfType<SpreadsheetView>().FirstOrDefault() : null;

	static IEnumerable<Element> Ancestors(Element element)
	{
		for (var parent = element.Parent; parent is not null; parent = parent.Parent)
			yield return parent;
	}
}

/// <summary>Key presses to <see cref="SpreadsheetView.HandleKey"/>, which takes DOM key names (as every Skia host reports them).</summary>
static class SheetKeys
{
	public static bool Route(SpreadsheetView sheet, SkiaKeyEventArgs e)
		=> !IsModifierKey(e.Key) && sheet.HandleKey(e.Key, Modifiers(e.Modifiers));

	internal static SheetKeyModifiers Modifiers(SkiaKeyModifiers held)
	{
		var control = held.HasFlag(SkiaKeyModifiers.Control);
		var alt = held.HasFlag(SkiaKeyModifiers.Alt);
		var meta = held.HasFlag(SkiaKeyModifiers.Meta);
		// Ctrl+Alt without ⌘ is AltGr typing a character (@, €): a keystroke, not a shortcut.
		var altGr = control && alt && !meta;
		var modifiers = SheetKeyModifiers.None;
		if (held.HasFlag(SkiaKeyModifiers.Shift))
			modifiers |= SheetKeyModifiers.Shift;
		if (control && !altGr)
			modifiers |= SheetKeyModifiers.Control;
		if (alt && !altGr)
			modifiers |= SheetKeyModifiers.Alt;
		if (meta)
			modifiers |= SheetKeyModifiers.Meta;
		return modifiers;
	}

	static bool IsModifierKey(string key) => key is "Shift" or "Control" or "Alt" or "Meta" or "AltGraph" or "CapsLock";
}
