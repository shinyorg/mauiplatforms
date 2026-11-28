using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Web.Tests;

public class KeyboardAcceleratorTests
{
	const int Ctrl = 1, Shift = 2, Alt = 4, Meta = 8;

	static KeyboardAccelerator Accelerator(KeyboardAcceleratorModifiers modifiers, string key) => new() { Modifiers = modifiers, Key = key };

	[Theory]
	[InlineData("b", "KeyB", Ctrl | Shift, false, true)]
	[InlineData("B", "KeyB", Ctrl | Shift, false, true)]
	[InlineData("b", "KeyB", Ctrl, false, false)]          // Shift missing
	[InlineData("b", "KeyB", Ctrl | Shift | Alt, false, false)]
	[InlineData("b", "KeyB", Meta | Shift, true, true)]    // ⌘ answers for Ctrl on a Mac
	[InlineData("b", "KeyB", Ctrl | Shift, true, true)]    // and Control still works there
	[InlineData("b", "KeyB", Ctrl | Meta | Shift, true, false)]
	[InlineData("b", "KeyB", Meta | Shift, false, false)]  // but not elsewhere
	public void CtrlShiftB(string key, string code, int flags, bool mac, bool expected)
		=> Assert.Equal(expected, WebKeyboardAccelerators.Matches(
			Accelerator(KeyboardAcceleratorModifiers.Ctrl | KeyboardAcceleratorModifiers.Shift, "B"), key, code, flags, mac));

	[Fact]
	public void DigitsMatchTheirPhysicalKeyWhatShiftTypes()
		=> Assert.True(WebKeyboardAccelerators.Matches(
			Accelerator(KeyboardAcceleratorModifiers.Ctrl | KeyboardAcceleratorModifiers.Shift, "1"), "!", "Digit1", Ctrl | Shift, mac: false));

	[Theory]
	[InlineData("F5", "F5", "F5")]
	[InlineData("Delete", "Delete", "Delete")]
	[InlineData("Space", " ", "Space")]
	public void NamedKeys(string accelerator, string key, string code)
		=> Assert.True(WebKeyboardAccelerators.Matches(Accelerator(KeyboardAcceleratorModifiers.None, accelerator), key, code, 0, mac: false));

	[Theory]
	[InlineData(false, "Ctrl+Shift+B")]
	[InlineData(true, "⇧⌘B")]
	public void ShortcutsAreWrittenTheWayEachPlatformDoes(bool mac, string expected)
		=> Assert.Equal(expected, WebMenu.FormatShortcut(Accelerator(KeyboardAcceleratorModifiers.Ctrl | KeyboardAcceleratorModifiers.Shift, "b"), mac));
}
