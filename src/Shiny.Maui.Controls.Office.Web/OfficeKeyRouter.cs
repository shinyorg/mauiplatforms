using Microsoft.Maui.Platform.Web;

namespace Shiny.Maui.Controls.Office.Web;

/// <summary>
/// Turns a browser key press in an editor's hidden entry into the editor's own key and shortcut calls.
/// </summary>
/// <remarks>
/// Returns true only when the editor consumed the key, so anything it ignores keeps the browser's
/// default: Tab moves the focus on, F5 reloads, Ctrl+P prints.
/// </remarks>
static class OfficeKeyRouter
{
	public static bool Route(IOfficeKeyTarget target, WebKeyEvent e)
	{
		if (Navigation(e) is { } nav)
			return target.HandleKey(nav.Key, nav.Shift, nav.Control);

		if (target.Kind == OfficeEditorKind.Slide && SlideShortcutFor(e) is { } slide && target.HandleSlideShortcut(slide))
			return true;

		if (!e.Command)
			return target.Kind == OfficeEditorKind.Document && IsFunctionKey(e.Key) && target.HandleWordShortcut(e.Key, false, e.Shift, e.Alt);

		// Enter with any modifier already raised Completed (EntryHandler), so routing it as well would
		// act on it twice; Ctrl+Tab belongs to the browser.
		if (e.Key is "Enter" or "Tab")
			return false;

		// The browser's own paste puts the text in the entry, which the editors read as typing, and
		// needs no clipboard permission. The slide editor's paste is different: with no text being
		// edited it pastes a copied shape, and when there's none it declines and the browser pastes.
		if (IsPaste(e) && target.Kind != OfficeEditorKind.Slide)
			return false;

		if (target.Kind == OfficeEditorKind.Document && target.HandleWordShortcut(e.Key, true, e.Shift, e.Alt))
			return true;

		return ShortcutKey(e) is { } key && target.HandleKey(key, e.Shift, true);
	}

	/// <summary>The keys that move the caret or delete, which a text field would otherwise act on itself.</summary>
	/// <remarks>
	/// Backspace, Delete, Left and Right only count while the entry is empty: when it holds text (an
	/// input method mid-composition) they belong to it. The word modifier is Ctrl on a PC and Option on
	/// a Mac, where ⌘ with an arrow goes to the start or end of the line, or of the document.
	/// </remarks>
	internal static (EditorKey Key, bool Shift, bool Control)? Navigation(WebKeyEvent e)
	{
		var word = e.Control || e.Alt;
		return e.Key switch
		{
			"Backspace" when e.IsEmpty => (EditorKey.Backspace, e.Shift, word),
			"Delete" when e.IsEmpty => (EditorKey.Delete, e.Shift, word),
			"ArrowLeft" when e.IsEmpty && e.Meta => (EditorKey.Home, e.Shift, false),
			"ArrowRight" when e.IsEmpty && e.Meta => (EditorKey.End, e.Shift, false),
			"ArrowLeft" when e.IsEmpty => (EditorKey.Left, e.Shift, word),
			"ArrowRight" when e.IsEmpty => (EditorKey.Right, e.Shift, word),
			"ArrowUp" when e.Meta => (EditorKey.Home, e.Shift, true),
			"ArrowDown" when e.Meta => (EditorKey.End, e.Shift, true),
			"ArrowUp" => (EditorKey.Up, e.Shift, word),
			"ArrowDown" => (EditorKey.Down, e.Shift, word),
			"Home" => (EditorKey.Home, e.Shift, e.Command),
			"End" => (EditorKey.End, e.Shift, e.Command),
			"Tab" when !e.Command && !e.Alt => (EditorKey.Tab, e.Shift, false),
			"Escape" => (EditorKey.Escape, false, false),
			_ => null,
		};
	}

	/// <summary>Ctrl/⌘ shortcuts shared by the editors (see <see cref="EditorKey"/>).</summary>
	internal static EditorKey? ShortcutKey(WebKeyEvent e) => e.Key.ToLowerInvariant() switch
	{
		"a" => EditorKey.SelectAll,
		"b" => EditorKey.Bold,
		"i" => EditorKey.Italic,
		"u" => EditorKey.Underline,
		"z" => e.Shift ? EditorKey.Redo : EditorKey.Undo,
		"y" => EditorKey.Redo,
		"c" => EditorKey.Copy,
		"x" => EditorKey.Cut,
		"v" => EditorKey.Paste,
		"d" => EditorKey.Duplicate,
		"m" => EditorKey.NewSlide,
		// Shift turns ] into } on most layouts; the editor reads Shift as "all the way".
		"]" or "}" => EditorKey.BringForward,
		"[" or "{" => EditorKey.SendBackward,
		_ => null,
	};

	/// <summary>PowerPoint's shortcuts beyond the shared set (see <see cref="SlideShortcut"/>).</summary>
	internal static SlideShortcut? SlideShortcutFor(WebKeyEvent e)
	{
		if (e.Key == "F5" && !e.Command && !e.Alt)
			return e.Shift ? SlideShortcut.SlideShowFromCurrent : SlideShortcut.SlideShowFromBeginning;

		if (!e.Command)
			return null;

		return e.Key.ToLowerInvariant() switch
		{
			"l" => SlideShortcut.AlignLeft,
			"e" => SlideShortcut.AlignCenter,
			"r" => SlideShortcut.AlignRight,
			"j" => SlideShortcut.Justify,
			"g" => e.Shift ? SlideShortcut.Ungroup : SlideShortcut.Group,
			"k" => SlideShortcut.InsertLink,
			"h" => SlideShortcut.Replace,
			" " => SlideShortcut.ClearFormatting,
			">" or "." when e.Shift => SlideShortcut.GrowFont,
			"<" or "," when e.Shift => SlideShortcut.ShrinkFont,
			"+" => SlideShortcut.Superscript,
			"=" => e.Shift ? SlideShortcut.Superscript : SlideShortcut.Subscript,
			_ => null,
		};
	}

	static bool IsPaste(WebKeyEvent e) => e.Key is "v" or "V";

	static bool IsFunctionKey(string key)
		=> key.Length is 2 or 3 && key[0] == 'F' && key.Skip(1).All(char.IsAsciiDigit);
}
