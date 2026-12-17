using System.Runtime.InteropServices.JavaScript;
using System.Text;
using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes.Browser;

/// <summary>
/// Writes the applied theme into Platform.Maui.Web's CSS variables (--maui-bg, --maui-accent, ...) as inline styles on
/// the html element, where they outrank the backend's stylesheet and an app's own :root rules: the parts the backend
/// draws itself (navigation bar, flyout, tab bar, dialogs, spinners) and the page behind a drawn backend's canvas take
/// the theme too. Removing the theme removes them again.
/// </summary>
static class WebThemeVariables
{
	const string Prefix = "--maui-";

	public static void Write(MauiTheme? theme, bool dark)
	{
		try
		{
			var style = JSHost.GlobalThis.GetPropertyAsJSObject("document")?
				.GetPropertyAsJSObject("documentElement")?
				.GetPropertyAsJSObject("style");
			if (style is null)
				return;

			var kept = (style.GetPropertyAsString("cssText") ?? "")
				.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Where(declaration => !declaration.StartsWith(Prefix, StringComparison.Ordinal));
			var css = new StringBuilder(string.Join("; ", kept));
			if (theme is not null)
				Append(css, theme, theme.Variant(dark).Palette);
			style.SetProperty("cssText", css.ToString());
		}
		catch (JSException)
		{
			// No document (a worker): nothing to theme.
		}
	}

	static void Append(StringBuilder css, MauiTheme theme, ThemePalette p)
	{
		void Var(string name, Color color)
		{
			if (css.Length > 0)
				css.Append("; ");
			css.Append(Prefix).Append(name).Append(": ").Append(Css(color));
		}

		Var("bg", p.Background);
		Var("page-bg", p.Background);
		Var("fg", p.OnSurface);
		Var("muted", p.OnSurfaceVariant);
		Var("placeholder", p.OnSurfaceVariant);
		Var("surface", p.SurfaceContainer);
		Var("border", p.Outline);
		Var("accent", p.Primary);
		Var("accent-fg", p.OnPrimary);
		Var("backdrop", p.Scrim);
		Var("navbar-bg", p.EffectiveNavigationBar);
		Var("navbar-fg", p.EffectiveOnNavigationBar);
		Var("flyout-bg", p.Surface);
		Var("tabbar-bg", p.EffectiveTabBar);
		Var("tabbar-fg", p.EffectiveTabBarUnselected);
		Var("tab-selected", p.EffectiveTabBarSelected);
		Var("switch-on", p.EffectiveSwitchOn);
		Var("switch-off", p.SurfaceVariant);
		if (p.SwitchThumb is { } thumb)
			Var("switch-thumb", thumb);
		Var("slider-min", p.Primary);
		Var("progress", p.Primary);
		Var("progress-track", p.SurfaceVariant);
		Var("check", p.Primary);
		Var("spinner", p.EffectiveActivityIndicator);

		var family = theme.Typography.FontFamily;
		css.Append("; ").Append(Prefix).Append("font: ")
			.Append(family.Length > 0 ? $"\"{family}\", " : "")
			.Append("system-ui, -apple-system, \"Segoe UI\", Roboto, Ubuntu, sans-serif");
	}

	static string Css(Color color)
	{
		color.ToRgba(out var r, out var g, out var b, out var a);
		return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"rgb({r} {g} {b} / {a / 255.0:0.###})");
	}
}
