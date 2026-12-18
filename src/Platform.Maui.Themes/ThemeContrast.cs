using Microsoft.Maui.Graphics;
using static Platform.Maui.Themes.ThemeColors;

namespace Platform.Maui.Themes;

/// <summary>One pair of a theme's colors below the WCAG contrast it needs.</summary>
public sealed record ThemeContrastIssue(string Variant, string Foreground, string Background, double Ratio, double Required)
{
	public override string ToString()
		=> $"{Variant}: {Foreground} on {Background} is {Ratio:0.##}:1, needs {Required}:1";
}

/// <summary>
/// Checks a theme's text and edges against their backgrounds (WCAG 2.2): 4.5:1 for text, 3:1 for accents and control
/// edges. Run it in a unit test of a theme of your own: <c>Assert.Empty(ThemeContrast.Check(theme, MauiThemes.Fluent))</c>.
/// Material 3, Fluent 2 and High Contrast meet all of these. Cupertino, macOS and Adwaita keep their platforms' own
/// colors, some of which don't (white on Apple's systemBlue is 4.02:1, its hairline edges are faint by design), so
/// check a theme built on one of them against it, which reports only what the theme itself made worse.
/// </summary>
public static class ThemeContrast
{
	/// <summary>
	/// The pairs of <paramref name="theme"/> that fall short, leaving out those that fall short as far in
	/// <paramref name="comparedTo"/>, the theme it was built on.
	/// </summary>
	public static IReadOnlyList<ThemeContrastIssue> Check(MauiTheme theme, MauiTheme comparedTo)
	{
		var known = Check(comparedTo);
		return [.. Check(theme).Where(issue => !known.Any(k =>
			k.Variant == issue.Variant && k.Foreground == issue.Foreground && k.Background == issue.Background && k.Ratio <= issue.Ratio + 0.05))];
	}

	/// <summary>Every pair of <paramref name="theme"/>'s colors below the contrast it needs, light and dark.</summary>
	public static IReadOnlyList<ThemeContrastIssue> Check(MauiTheme theme)
	{
		var issues = new List<ThemeContrastIssue>();
		Check(issues, "light", theme.Light.Palette);
		Check(issues, "dark", theme.Dark.Palette);
		return issues;
	}

	static void Check(List<ThemeContrastIssue> issues, string variant, ThemePalette p)
	{
		void Need(string foreground, Color fg, string background, Color bg, double required)
		{
			var ratio = Contrast(fg, bg);
			if (ratio < required - 0.005)
				issues.Add(new ThemeContrastIssue(variant, foreground, background, Math.Round(ratio, 2), required));
		}

		Need(nameof(p.OnSurface), p.OnSurface, nameof(p.Background), p.Background, 4.5);
		Need(nameof(p.OnSurface), p.OnSurface, nameof(p.Surface), p.Surface, 4.5);
		Need(nameof(p.OnSurface), p.OnSurface, nameof(p.SurfaceContainer), p.SurfaceContainer, 4.5);
		Need(nameof(p.OnSurfaceVariant), p.OnSurfaceVariant, nameof(p.Surface), p.Surface, 4.5);
		Need(nameof(p.OnPrimary), p.OnPrimary, nameof(p.Primary), p.Primary, 4.5);
		Need(nameof(p.OnPrimaryContainer), p.OnPrimaryContainer, nameof(p.PrimaryContainer), p.PrimaryContainer, 4.5);
		Need(nameof(p.OnSecondary), p.OnSecondary, nameof(p.Secondary), p.Secondary, 4.5);
		Need(nameof(p.OnError), p.OnError, nameof(p.Error), p.Error, 4.5);
		Need(nameof(p.Primary), p.Primary, nameof(p.Background), p.Background, 3);
		Need(nameof(p.Outline), p.Outline, nameof(p.Surface), p.Surface, 3);
	}
}
