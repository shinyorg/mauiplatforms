using Shiny.Maui.Controls.Office;
using Shiny.Maui.Controls.Office.Web;

namespace Microsoft.Maui.Platform.Web.Tests;

public class OfficeKeyRouterTests
{
	const int Ctrl = 1, Shift = 2, Alt = 4, Meta = 8, Repeat = 16, Empty = 32;

	static WebKeyEvent Key(string key, int flags = Empty, string code = "") => WebKeyEvent.FromFlags(key, code, flags);

	sealed class FakeEditor(OfficeEditorKind kind, bool consumes = true) : IOfficeKeyTarget
	{
		public List<string> Calls { get; } = [];

		public OfficeEditorKind Kind => kind;

		public bool HandleKey(EditorKey key, bool shift, bool control)
		{
			Calls.Add($"key {key} shift={shift} control={control}");
			return consumes;
		}

		public bool HandleWordShortcut(string key, bool command, bool shift, bool alt)
		{
			Calls.Add($"word {key} command={command} shift={shift} alt={alt}");
			return consumes;
		}

		public bool HandleSlideShortcut(SlideShortcut shortcut)
		{
			Calls.Add($"slide {shortcut}");
			return consumes;
		}
	}

	[Fact]
	public void FlagsUnpack()
	{
		var e = WebKeyEvent.FromFlags("b", "KeyB", Ctrl | Shift | Alt | Meta | Repeat | Empty);
		Assert.Equal(WebKeyModifiers.Control | WebKeyModifiers.Shift | WebKeyModifiers.Alt | WebKeyModifiers.Meta, e.Modifiers);
		Assert.True(e.IsRepeat);
		Assert.True(e.IsEmpty);
	}

	[Theory]
	[InlineData(Ctrl, true)]
	[InlineData(Meta, true)]
	[InlineData(Ctrl | Alt, false)]   // AltGr on Windows types a character
	[InlineData(Meta | Alt, true)]
	[InlineData(Alt, false)]
	[InlineData(0, false)]
	public void Command(int flags, bool expected)
		=> Assert.Equal(expected, Key("b", flags).Command);

	[Theory]
	[InlineData("Backspace", Empty, "key Backspace shift=False control=False")]
	[InlineData("Delete", Empty, "key Delete shift=False control=False")]
	[InlineData("ArrowLeft", Empty | Shift, "key Left shift=True control=False")]
	[InlineData("ArrowRight", Empty | Ctrl, "key Right shift=False control=True")]
	[InlineData("ArrowRight", Empty | Alt, "key Right shift=False control=True")]     // Option+arrow on a Mac
	[InlineData("ArrowLeft", Empty | Meta, "key Home shift=False control=False")]    // ⌘← is line start
	[InlineData("ArrowDown", Meta | Shift, "key End shift=True control=True")]       // ⇧⌘↓ selects to the end
	[InlineData("ArrowUp", 0, "key Up shift=False control=False")]
	[InlineData("Home", Ctrl, "key Home shift=False control=True")]
	[InlineData("Tab", Shift, "key Tab shift=True control=False")]
	[InlineData("Escape", 0, "key Escape shift=False control=False")]
	public void NavigationKeys(string key, int flags, string expected)
	{
		var editor = new FakeEditor(OfficeEditorKind.Notebook);
		Assert.True(OfficeKeyRouter.Route(editor, Key(key, flags)));
		Assert.Equal([expected], editor.Calls);
	}

	[Theory]
	[InlineData("Backspace")]
	[InlineData("Delete")]
	[InlineData("ArrowLeft")]
	[InlineData("ArrowRight")]
	public void KeysTheEntryCanActOnAreLeftToItWhenItHoldsText(string key)
	{
		var editor = new FakeEditor(OfficeEditorKind.Document);
		Assert.False(OfficeKeyRouter.Route(editor, Key(key, 0)));
		Assert.Empty(editor.Calls);
	}

	[Theory]
	[InlineData("a", 0)]
	[InlineData("Enter", Empty)]     // EntryHandler raises Completed
	[InlineData("@", Ctrl | Alt)]    // AltGr
	[InlineData("Tab", Ctrl)]        // the browser's tab switching
	[InlineData("Enter", Ctrl)]      // Completed already fired
	public void TypingAndEnterAreNotRouted(string key, int flags)
	{
		var editor = new FakeEditor(OfficeEditorKind.Document);
		Assert.False(OfficeKeyRouter.Route(editor, Key(key, flags)));
		Assert.Empty(editor.Calls);
	}

	[Fact]
	public void KeysTheEditorDeclinesKeepTheBrowserDefault()
	{
		var editor = new FakeEditor(OfficeEditorKind.Document, consumes: false);
		Assert.False(OfficeKeyRouter.Route(editor, Key("Tab", Empty)));
	}

	[Fact]
	public void DocumentShortcutsGoThroughWordsTable()
	{
		var editor = new FakeEditor(OfficeEditorKind.Document);
		Assert.True(OfficeKeyRouter.Route(editor, Key("B", Meta | Shift)));
		Assert.Equal(["word B command=True shift=True alt=False"], editor.Calls);
	}

	[Fact]
	public void DocumentFunctionKeysGoThroughWordsTable()
	{
		var editor = new FakeEditor(OfficeEditorKind.Document);
		Assert.True(OfficeKeyRouter.Route(editor, Key("F7", Empty)));
		Assert.Equal(["word F7 command=False shift=False alt=False"], editor.Calls);
	}

	[Fact]
	public void DocumentFallsBackToTheSharedShortcuts()
	{
		var editor = new FakeEditor(OfficeEditorKind.Document, consumes: false);
		OfficeKeyRouter.Route(editor, Key("a", Ctrl));
		Assert.Equal(["word a command=True shift=False alt=False", "key SelectAll shift=False control=True"], editor.Calls);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void PasteIsLeftToTheBrowser(bool document)
	{
		var editor = new FakeEditor(document ? OfficeEditorKind.Document : OfficeEditorKind.Notebook);
		Assert.False(OfficeKeyRouter.Route(editor, Key("v", Ctrl)));
		Assert.False(OfficeKeyRouter.Route(editor, Key("V", Meta | Shift)));
		Assert.Empty(editor.Calls);
	}

	[Fact]
	public void SlidePasteIsOfferedToTheEditorFirst()
	{
		var editor = new FakeEditor(OfficeEditorKind.Slide);
		Assert.True(OfficeKeyRouter.Route(editor, Key("v", Meta)));
		Assert.Equal(["key Paste shift=False control=True"], editor.Calls);
	}

	[Theory]
	[InlineData("z", Ctrl, "key Undo shift=False control=True")]
	[InlineData("Z", Meta | Shift, "key Redo shift=True control=True")]
	[InlineData("y", Ctrl, "key Redo shift=False control=True")]
	[InlineData("}", Meta | Shift, "key BringForward shift=True control=True")]
	[InlineData("m", Ctrl, "key NewSlide shift=False control=True")]
	public void SharedShortcuts(string key, int flags, string expected)
	{
		var editor = new FakeEditor(OfficeEditorKind.Notebook);
		Assert.True(OfficeKeyRouter.Route(editor, Key(key, flags)));
		Assert.Equal([expected], editor.Calls);
	}

	[Theory]
	[InlineData("F5", 0, SlideShortcut.SlideShowFromBeginning)]
	[InlineData("F5", Shift, SlideShortcut.SlideShowFromCurrent)]
	[InlineData("e", Ctrl, SlideShortcut.AlignCenter)]
	[InlineData("G", Meta | Shift, SlideShortcut.Ungroup)]
	[InlineData(">", Ctrl | Shift, SlideShortcut.GrowFont)]
	[InlineData("+", Ctrl | Shift, SlideShortcut.Superscript)]
	[InlineData("=", Ctrl, SlideShortcut.Subscript)]
	[InlineData(" ", Ctrl, SlideShortcut.ClearFormatting)]
	public void SlideShortcuts(string key, int flags, SlideShortcut expected)
	{
		var editor = new FakeEditor(OfficeEditorKind.Slide);
		Assert.True(OfficeKeyRouter.Route(editor, Key(key, flags)));
		Assert.Equal([$"slide {expected}"], editor.Calls);
	}

	[Fact]
	public void SlideShortcutsAreOnlyForTheSlideEditor()
	{
		var editor = new FakeEditor(OfficeEditorKind.Notebook);
		Assert.False(OfficeKeyRouter.Route(editor, Key("F5", Empty)));
		Assert.Empty(editor.Calls);
	}
}

public class SheetKeysTests
{
	const int Ctrl = 1, Shift = 2, Alt = 4, Meta = 8;

	[Theory]
	[InlineData(0, Shiny.Controls.Office.Spreadsheet.View.SheetKeyModifiers.None)]
	[InlineData(Ctrl | Shift, Shiny.Controls.Office.Spreadsheet.View.SheetKeyModifiers.Control | Shiny.Controls.Office.Spreadsheet.View.SheetKeyModifiers.Shift)]
	[InlineData(Meta, Shiny.Controls.Office.Spreadsheet.View.SheetKeyModifiers.Meta)]
	[InlineData(Alt, Shiny.Controls.Office.Spreadsheet.View.SheetKeyModifiers.Alt)]
	[InlineData(Ctrl | Alt, Shiny.Controls.Office.Spreadsheet.View.SheetKeyModifiers.None)]   // AltGr types a character
	public void Modifiers(int flags, Shiny.Controls.Office.Spreadsheet.View.SheetKeyModifiers expected)
		=> Assert.Equal(expected, SheetKeys.Modifiers(WebKeyEvent.FromFlags("x", "KeyX", flags)));
}
