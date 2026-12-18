using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web;
using Microsoft.Maui.Platform.Web.Handlers;

namespace Platform.Maui.Themes.Web;

/// <summary>
/// Styles each text and picker field in the theme its style carries (<see cref="ThemeField"/>): a data-maui-field
/// attribute names the frame (outline, rounded, underline, filled, none) and inline CSS variables carry its colors and
/// sizes, read by one stylesheet added to the page. The browser's own pop-ups (a select's list, the date and time
/// pickers) follow the theme's light or dark scheme and accent.
/// </summary>
static class WebFieldThemes
{
	const string Attribute = "data-maui-field";

	// --mf-* are this bridge's; Platform.Maui.Web's own rules for the fields stay underneath, for a field no theme styles.
	// Every rule starts with the fields' classes, so a frame's own rules outrank the shared one.
	const string Css = """
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field]:not(.maui-borderless) {
		    border: var(--mf-width) solid var(--mf-edge);
		    border-radius: var(--mf-radius);
		    background-color: var(--mf-fill);
		    padding: var(--mf-padding, 8px 10px);
		    min-height: var(--mf-height, auto);
		    box-sizing: border-box;
		    color-scheme: var(--mf-scheme);
		    accent-color: var(--mf-accent);
		    caret-color: var(--mf-accent);
		    transition: border-color 120ms, box-shadow 120ms;
		}
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="outline"]:not(.maui-borderless):hover { border-color: var(--mf-hover); }
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="outline"]:not(.maui-borderless):focus,
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="outline"]:not(.maui-borderless):focus-within {
		    border-color: var(--mf-active);
		    box-shadow: inset 0 0 0 1px var(--mf-active);
		}
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="rounded"]:not(.maui-borderless):focus,
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="filled"]:not(.maui-borderless):focus { box-shadow: 0 0 0 2px color-mix(in srgb, var(--mf-accent) 45%, transparent); }
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="underline"]:not(.maui-borderless) {
		    border-width: 0 0 var(--mf-width) 0;
		    border-radius: 0;
		}
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="underline"]:not(.maui-borderless):focus {
		    border-bottom-color: var(--mf-active);
		    box-shadow: inset 0 -1px 0 var(--mf-active);
		}
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="filled-underline"]:not(.maui-borderless) {
		    border-width: 0 0 var(--mf-width) 0;
		    border-radius: var(--mf-radius) var(--mf-radius) 0 0;
		}
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="filled-underline"]:not(.maui-borderless):hover { border-bottom-color: var(--mf-hover); }
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="filled-underline"]:not(.maui-borderless):focus {
		    border-bottom-color: var(--mf-active);
		    box-shadow: inset 0 -1px 0 var(--mf-active);
		}
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="none"]:not(.maui-borderless) { border-color: transparent; }
		:is(.maui-entry, .maui-editor, .maui-search-bar, .maui-picker, .maui-date-picker, .maui-time-picker)[data-maui-field="none"]:not(.maui-borderless):focus { box-shadow: none; }
		/* A SearchBar's magnifying glass, at the theme's distance from the start edge. */
		.maui-search-bar[data-maui-field][data-mf-icon]:not(.maui-borderless) {
		    background-image: var(--mf-icon);
		    background-repeat: no-repeat;
		    background-size: 16px 16px;
		    background-position: calc(var(--mf-icon-center) - 8px) center;
		}
		.maui-search-bar[data-maui-field][data-mf-icon]:not(.maui-borderless):dir(rtl) {
		    background-position: calc(100% - var(--mf-icon-center) + 8px) center;
		}
		/* A Picker draws its own chevron in the theme's colors, as the date and time pickers' icons follow color-scheme. */
		.maui-picker[data-maui-field]:not(.maui-borderless) {
		    appearance: none;
		    background-image: var(--mf-chevron);
		    background-repeat: no-repeat;
		    background-size: 12px 12px;
		    background-position: right 10px center;
		    padding-inline-end: 30px;
		}
		.maui-picker[data-maui-field]:not(.maui-borderless):dir(rtl) { background-position: left 10px center; }
		""";

	static bool s_started;
	static bool s_styleAdded;
	static readonly Dictionary<(MauiTheme Theme, bool Dark, ThemeFieldKind Kind), (string Kind, (string Name, string? Value)[] Variables)> s_styles = [];

	static readonly string[] s_variables =
		["--mf-width", "--mf-edge", "--mf-hover", "--mf-active", "--mf-radius", "--mf-fill", "--mf-padding", "--mf-height",
		 "--mf-scheme", "--mf-accent", "--mf-icon", "--mf-icon-center", "--mf-chevron"];

	public static void Start()
	{
		if (s_started)
			return;
		s_started = true;
		var key = ThemeField.ThemeProperty.PropertyName;
		EntryHandler.Mapper.AppendToMapping(key, static (h, v) => Apply(h.PlatformView, v));
		EditorHandler.Mapper.AppendToMapping(key, static (h, v) => Apply(h.PlatformView, v));
		SearchBarHandler.Mapper.AppendToMapping(key, static (h, v) => Apply(h.PlatformView, v));
		PickerHandler.Mapper.AppendToMapping(key, static (h, v) => Apply(h.PlatformView, v));
		DatePickerHandler.Mapper.AppendToMapping(key, static (h, v) => Apply(h.PlatformView, v));
		TimePickerHandler.Mapper.AppendToMapping(key, static (h, v) => Apply(h.PlatformView, v));
	}

	static void Apply(WebElement element, IView view)
	{
		if (view is not BindableObject bindable || ThemeField.GetTheme(bindable) is not { } theme)
		{
			Clear(element);
			return;
		}
		AddStyle();
		var kind = ThemeField.KindOf(view);
		var (frame, variables) = StyleOf(theme, kind);
		element.SetAttribute(Attribute, frame);
		element.SetAttribute("data-mf-icon", kind == ThemeFieldKind.SearchBar && variables.Any(v => v.Name == "--mf-icon" && v.Value is not null) ? "" : null);
		foreach (var (name, value) in variables)
			element.SetStyle(name, value);
	}

	static void Clear(WebElement element)
	{
		if (element.GetAttribute(Attribute) is null)
			return;
		element.SetAttribute(Attribute, null);
		element.SetAttribute("data-mf-icon", null);
		foreach (var name in s_variables)
			element.SetStyle(name, null);
	}

	static (string Kind, (string Name, string? Value)[] Variables) StyleOf(ThemeFieldTheme theme, ThemeFieldKind kind)
	{
		var key = (theme.Theme, theme.Dark, kind);
		if (s_styles.TryGetValue(key, out var built))
			return built;
		built = Build(ThemeFieldStyles.Resolve(theme, kind));
		s_styles[key] = built;
		return built;
	}

	internal static (string Kind, (string Name, string? Value)[] Variables) Build(ThemeFieldStyle style)
	{
		var kind = style.Kind switch
		{
			ThemeFieldFrameKind.None => "none",
			ThemeFieldFrameKind.Underline => "underline",
			ThemeFieldFrameKind.RoundedRect => "rounded",
			ThemeFieldFrameKind.Filled => "filled",
			ThemeFieldFrameKind.FilledUnderline => "filled-underline",
			_ => "outline",
		};
		var edge = style.Kind == ThemeFieldFrameKind.Filled && style.Width <= 0 ? Colors.Transparent : style.Edge;
		return (kind,
		[
			("--mf-width", Px(style.Width)),
			("--mf-edge", ToCss(edge)),
			("--mf-hover", ToCss(style.Kind == ThemeFieldFrameKind.Filled ? edge : style.HoverEdge)),
			("--mf-active", ToCss(style.ActiveEdge)),
			("--mf-radius", Px(style.CornerRadius)),
			("--mf-fill", style.Fill is { } fill ? ToCss(fill) : "transparent"),
			("--mf-padding", style.Padding is { } p ? $"{Px(p.Top)} {Px(p.Right)} {Px(p.Bottom)} {Px(p.Left)}" : null),
			("--mf-height", style.MinHeight > 0 ? Px(style.MinHeight) : null),
			("--mf-scheme", style.Dark ? "dark" : "light"),
			("--mf-accent", ToCss(style.Accent)),
			("--mf-icon", style.IconCenter > 0 ? SearchIcon(style.IconColor) : null),
			("--mf-icon-center", style.IconCenter > 0 ? Px(style.IconCenter) : null),
			("--mf-chevron", Chevron(style.IconColor)),
		]);
	}

	static string SearchIcon(Color color)
		=> SvgUrl($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16' fill='none' stroke='{Hex(color)}' stroke-opacity='{Num(color.Alpha)}' stroke-width='1.6' stroke-linecap='round'><circle cx='6.75' cy='6.75' r='4.75'/><path d='M10.25 10.25 14 14'/></svg>");

	static string Chevron(Color color)
		=> SvgUrl($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 12 12' fill='none' stroke='{Hex(color)}' stroke-opacity='{Num(color.Alpha)}' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'><path d='M2.5 4.5 6 8l3.5-3.5'/></svg>");

	static string SvgUrl(string svg) => $"url(\"data:image/svg+xml,{Uri.EscapeDataString(svg)}\")";

	static string Hex(Color color)
	{
		color.ToRgb(out var r, out var g, out var b);
		return $"#{r:X2}{g:X2}{b:X2}";
	}

	static string ToCss(Color color)
	{
		color.ToRgba(out var r, out var g, out var b, out var a);
		return string.Create(CultureInfo.InvariantCulture, $"rgb({r} {g} {b} / {a / 255.0:0.###})");
	}

	static string Px(double value) => Num(value) + "px";

	static string Num(double value) => Math.Round(value, 3).ToString(CultureInfo.InvariantCulture);

	// One stylesheet for every themed field, added the first time one is styled.
	static void AddStyle()
	{
		if (s_styleAdded)
			return;
		s_styleAdded = true;
		try
		{
			var head = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsJSObject("head");
			if (head is null)
				return;
			var style = new WebElement("style");
			style.SetAttribute("id", "maui-themes-fields");
			style.SetText(Css);
			new WebElement(head).Append(style);
		}
		catch (JSException)
		{
			// No document (a worker): nothing to style.
		}
	}

	/// <summary>Starts the bridge while the app is built.</summary>
	public sealed class Initializer : IMauiInitializeService
	{
		public void Initialize(IServiceProvider services) => Start();
	}
}
