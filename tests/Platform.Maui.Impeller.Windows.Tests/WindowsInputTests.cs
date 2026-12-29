using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Windows;

namespace Platform.Maui.Impeller.Windows.Tests;

public class WindowsKeysTests
{
	[Theory]
	[InlineData(0x0D, "Enter")]
	[InlineData(0x08, "Backspace")]
	[InlineData(0x09, "Tab")]
	[InlineData(0x1B, "Escape")]
	[InlineData(0x20, " ")]
	[InlineData(0x25, "ArrowLeft")]
	[InlineData(0x26, "ArrowUp")]
	[InlineData(0x27, "ArrowRight")]
	[InlineData(0x28, "ArrowDown")]
	[InlineData(0x21, "PageUp")]
	[InlineData(0x22, "PageDown")]
	[InlineData(0x24, "Home")]
	[InlineData(0x23, "End")]
	[InlineData(0x2E, "Delete")]
	[InlineData(0x2D, "Insert")]
	[InlineData(0x70, "F1")]
	[InlineData(0x7B, "F12")]
	[InlineData(0x87, "F24")]
	[InlineData(0x10, "Shift")]
	[InlineData(0xA1, "Shift")]
	[InlineData(0xA2, "Control")]
	[InlineData(0xA5, "Alt")]
	[InlineData(0x5B, "Meta")]
	[InlineData(0x5D, "ContextMenu")]
	public void NamedKeys(int virtualKey, string expected) => Assert.Equal(expected, WindowsKeys.NamedKey(virtualKey));

	[Theory]
	[InlineData(0x41)] // A
	[InlineData(0x31)] // 1
	[InlineData(0xBA)] // OEM_1 (; on US layouts)
	[InlineData(0x60)] // Numpad 0 (types a digit)
	public void CharacterKeysHaveNoFixedName(int virtualKey) => Assert.Null(WindowsKeys.NamedKey(virtualKey));

	[Fact]
	public void CharacterKeyIsNamedByWhatItTypes()
	{
		Assert.Equal("a", WindowsKeys.KeyName(0x41, "a"));
		Assert.Equal("A", WindowsKeys.KeyName(0x41, "A"));
		Assert.Equal("é", WindowsKeys.KeyName(0x32, "é"));
	}

	[Fact]
	public void NamedKeyWinsOverTypedText() => Assert.Equal("Enter", WindowsKeys.KeyName(0x0D, "\r"));

	[Fact]
	public void DeadKeysAndControlCharacters()
	{
		Assert.Equal("Dead", WindowsKeys.KeyName(0xDE, null, isDeadKey: true));
		Assert.Equal("", WindowsKeys.KeyName(0x41, "\u0001"));
		Assert.Equal("", WindowsKeys.KeyName(0x41, null));
	}

	[Theory]
	[InlineData(0x1E, false, "KeyA")]
	[InlineData(0x2C, false, "KeyZ")]
	[InlineData(0x10, false, "KeyQ")]
	[InlineData(0x02, false, "Digit1")]
	[InlineData(0x0A, false, "Digit9")]
	[InlineData(0x0B, false, "Digit0")]
	[InlineData(0x39, false, "Space")]
	[InlineData(0x1C, false, "Enter")]
	[InlineData(0x1C, true, "NumpadEnter")]
	[InlineData(0x1D, false, "ControlLeft")]
	[InlineData(0x1D, true, "ControlRight")]
	[InlineData(0x38, true, "AltRight")]
	[InlineData(0x48, false, "Numpad8")]
	[InlineData(0x48, true, "ArrowUp")]
	[InlineData(0x4B, true, "ArrowLeft")]
	[InlineData(0x53, true, "Delete")]
	[InlineData(0x53, false, "NumpadDecimal")]
	[InlineData(0x3B, false, "F1")]
	[InlineData(0x44, false, "F10")]
	[InlineData(0x57, false, "F11")]
	[InlineData(0x58, false, "F12")]
	[InlineData(0x64, false, "F13")]
	[InlineData(0x6E, false, "F23")]
	[InlineData(0x45, false, "Pause")]
	[InlineData(0x45, true, "NumLock")]
	[InlineData(0x5B, true, "MetaLeft")]
	[InlineData(0x56, false, "IntlBackslash")]
	public void ScanCodesToPhysicalKeyCodes(int scanCode, bool extended, string expected)
		=> Assert.Equal(expected, WindowsKeys.Code(scanCode, extended));

	[Fact]
	public void UnknownScanCodeHasNoCode() => Assert.Null(WindowsKeys.Code(0x7F, true));

	[Fact]
	public void KeyMessageLParam()
	{
		// 'A' pressed: repeat count 1, scan code 0x1E.
		Assert.Equal((0x1E, false), WindowsKeys.ScanCode(0x001E0001));
		// Right arrow: scan code 0x4D, extended.
		Assert.Equal((0x4D, true), WindowsKeys.ScanCode(0x014D0001));
		Assert.False(WindowsKeys.IsRepeat(0x001E0001));
		Assert.True(WindowsKeys.IsRepeat(0x401E0001));
	}

	[Fact]
	public void CharMessagesAssembleSurrogatePairs()
	{
		var pending = '\0';
		Assert.Equal("a", WindowsKeys.AppendChar(ref pending, 'a'));
		// U+1F600 arrives as two WM_CHARs.
		Assert.Null(WindowsKeys.AppendChar(ref pending, '\uD83D'));
		Assert.Equal("\U0001F600", WindowsKeys.AppendChar(ref pending, '\uDE00'));
		Assert.Equal('\0', pending);
	}

	[Fact]
	public void CharMessagesSkipControlCharactersAndLoneSurrogates()
	{
		var pending = '\0';
		Assert.Null(WindowsKeys.AppendChar(ref pending, '\r'));
		Assert.Null(WindowsKeys.AppendChar(ref pending, '\b'));
		Assert.Null(WindowsKeys.AppendChar(ref pending, '\uDE00'));
	}

	[Theory]
	[InlineData(0x10, true)]
	[InlineData(0xA3, true)]
	[InlineData(0x5C, true)]
	[InlineData(0x41, false)]
	[InlineData(0x0D, false)]
	public void Modifiers(int virtualKey, bool expected) => Assert.Equal(expected, WindowsKeys.IsModifier(virtualKey));
}

public class WindowsUnitsTests
{
	[Theory]
	[InlineData(96u, 1.0)]
	[InlineData(120u, 1.25)]
	[InlineData(144u, 1.5)]
	[InlineData(192u, 2.0)]
	[InlineData(0u, 1.0)]
	public void DpiToScale(uint dpi, double expected) => Assert.Equal(expected, WindowsUnits.Scale(dpi));

	[Theory]
	[InlineData(null, 1.0)]
	[InlineData(100, 1.0)]
	[InlineData(150, 1.5)]
	[InlineData(225, 2.25)]
	[InlineData(0, 1.0)]
	[InlineData(400, 1.0)]
	public void TextScaleFactorToScale(int? factor, double expected) => Assert.Equal(expected, WindowsUnits.TextScale(factor));

	[Theory]
	[InlineData(100, 1.5, 150)]
	[InlineData(1024, 1.25, 1280)]
	[InlineData(0.5, 1.0, 1)]
	[InlineData(-10, 1.0, 0)]
	public void UnitsToPixels(double dips, double scale, int expected) => Assert.Equal(expected, WindowsUnits.ToPixels(dips, scale));

	[Fact]
	public void PixelsToUnits()
	{
		Assert.Equal(new Microsoft.Maui.Graphics.Point(100, 50), WindowsUnits.ToDips(150, 75, 1.5));
		Assert.Equal(new Microsoft.Maui.Graphics.Size(800, 600), WindowsUnits.SizeToDips(1600, 1200, 2));
	}

	[Fact]
	public void WheelNotchScrollsLikeABrowser()
	{
		// Forward (away from the user) is a positive delta and scrolls up: the scene's Y is negative.
		Assert.Equal(new Vector2(0, -100), WindowsUnits.WheelDelta(120, horizontal: false, linesPerNotch: 3, pageSize: 500));
		Assert.Equal(new Vector2(0, 200), WindowsUnits.WheelDelta(-240, horizontal: false, linesPerNotch: 3, pageSize: 500));
	}

	[Fact]
	public void HorizontalWheelKeepsItsSign() => Assert.Equal(new Vector2(100, 0), WindowsUnits.WheelDelta(120, horizontal: true, linesPerNotch: 3, pageSize: 500));

	[Fact]
	public void PrecisionTouchpadsSendFractionsOfANotch()
	{
		var delta = WindowsUnits.WheelDelta(30, horizontal: false, linesPerNotch: 3, pageSize: 500);
		Assert.Equal(0, delta.X);
		Assert.Equal(-25, delta.Y, 6);
	}

	[Fact]
	public void PageScrollSetting() => Assert.Equal(new Vector2(0, -500), WindowsUnits.WheelDelta(120, horizontal: false, linesPerNotch: -1, pageSize: 500));
}

public class WindowsMenuTextTests
{
	[Fact]
	public void LabelWithAccelerator()
	{
		var accelerator = new KeyboardAccelerator { Modifiers = KeyboardAcceleratorModifiers.Ctrl, Key = "S" };
		Assert.Equal("Save\tCtrl+S", WindowsMenuText.Label("Save", accelerator));
	}

	[Fact]
	public void AmpersandsAreLiteral() => Assert.Equal("Fish && Chips", WindowsMenuText.Label("Fish & Chips", null));

	[Fact]
	public void NullTextIsEmpty() => Assert.Equal("", WindowsMenuText.Label(null, null));

	[Theory]
	[InlineData(KeyboardAcceleratorModifiers.Ctrl | KeyboardAcceleratorModifiers.Shift, "s", "Ctrl+Shift+S")]
	[InlineData(KeyboardAcceleratorModifiers.Cmd, "n", "Ctrl+N")]
	[InlineData(KeyboardAcceleratorModifiers.Alt, "F4", "Alt+F4")]
	[InlineData(KeyboardAcceleratorModifiers.None, "F5", "F5")]
	public void Shortcuts(KeyboardAcceleratorModifiers modifiers, string key, string expected)
		=> Assert.Equal(expected, WindowsMenuText.Shortcut(modifiers, key));
}
