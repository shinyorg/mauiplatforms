using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes.Definitions;

/// <summary>Where the app runs, for the themes whose font is the platform's own there and Inter elsewhere.</summary>
static class ThemePlatform
{
	/// <summary>An Apple platform, whose system font is San Francisco (not redistributable).</summary>
	public static bool IsApple => OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS() || OperatingSystem.IsTvOS();

	/// <summary>Windows, whose system font is Segoe UI Variable (not redistributable).</summary>
	public static bool IsWindows => OperatingSystem.IsWindows();

	/// <summary>The platform's font where <paramref name="native"/>, else Inter.</summary>
	public static ThemeTypography SystemOrInter(bool native) => native ? ThemeTypography.System : ThemeTypography.Inter;

	public static Color Hex(string hex) => Color.FromArgb(hex);
}
