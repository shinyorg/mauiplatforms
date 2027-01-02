using System.Runtime.InteropServices;
using Microsoft.Maui.Platform.Impeller.Windows.Interop;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// Feeds Windows' accessibility settings to <see cref="ImpellerAccessibilitySettings"/>: Settings › Accessibility ›
/// Visual effects › Animation effects off (SPI_GETCLIENTAREAANIMATION) for reduce motion, a contrast theme
/// (SPI_GETHIGHCONTRAST) for increased contrast, Transparency effects off (the Personalize EnableTransparency value)
/// for reduced transparency, Text size (HKCU\Software\Microsoft\Accessibility TextScaleFactor, 100–225 %) for the text
/// scale, and a running screen reader (SPI_GETSCREENREADER, which Narrator, NVDA and JAWS set). Read at start and on
/// every WM_SETTINGCHANGE.
/// </summary>
static unsafe class WindowsAccessibilitySettings
{
	const uint SPI_GETHIGHCONTRAST = 0x0042;
	const uint SPI_GETSCREENREADER = 0x0046;
	const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
	const uint HCF_HIGHCONTRASTON = 0x00000001;

	[StructLayout(LayoutKind.Sequential)]
	struct HIGHCONTRASTW
	{
		public uint cbSize;
		public uint dwFlags;
		public nint lpszDefaultScheme;
	}

	public static void Read()
	{
		ImpellerAccessibilitySettings.Update(
			reduceMotion: SystemFlag(SPI_GETCLIENTAREAANIMATION) is false,
			increaseContrast: HighContrast(),
			reduceTransparency: RegistryDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") is 0,
			textScale: WindowsUnits.TextScale(RegistryDword(@"Software\Microsoft\Accessibility", "TextScaleFactor")),
			screenReader: SystemFlag(SPI_GETSCREENREADER) is true);
	}

	/// <summary>A BOOL system parameter, or null when the call fails (older Windows).</summary>
	static bool? SystemFlag(uint action)
	{
		var value = 0;
		return User32.SystemParametersInfoW(action, 0, &value, 0) != 0 ? value != 0 : null;
	}

	static bool HighContrast()
	{
		var contrast = new HIGHCONTRASTW { cbSize = (uint)sizeof(HIGHCONTRASTW) };
		return User32.SystemParametersInfoW(SPI_GETHIGHCONTRAST, contrast.cbSize, &contrast, 0) != 0
			&& (contrast.dwFlags & HCF_HIGHCONTRASTON) != 0;
	}

	static int? RegistryDword(string path, string name)
	{
		try
		{
			using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path);
			return key?.GetValue(name) is int value ? value : null;
		}
		catch (Exception)
		{
			return null;
		}
	}
}
