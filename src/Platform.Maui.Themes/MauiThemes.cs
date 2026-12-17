using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Platform.Maui.Themes.Definitions;

namespace Platform.Maui.Themes;

/// <summary>
/// The built-in themes, and the one applied to the app. <see cref="Apply"/> puts a theme's styles into the
/// application's merged resources and keeps its colors on the app's light or dark theme (UserAppTheme or the system's);
/// applying another theme swaps them, and null takes them away. Styles an app sets itself (on a view, a page or
/// directly in Application.Resources) win over the theme's.
/// </summary>
public static class MauiThemes
{
	static MauiTheme? s_cupertino, s_material, s_fluent, s_adwaita, s_macos, s_highContrast;

	/// <summary>Apple's iOS look: system blue, grouped backgrounds, a green UISwitch, San Francisco.</summary>
	public static MauiTheme Cupertino => s_cupertino ??= CupertinoTheme.Create();
	/// <summary>Google's Material 3 (Material You) baseline: tonal purple, pill buttons, outlined fields, Roboto.</summary>
	public static MauiTheme Material => s_material ??= MaterialTheme.Create();
	/// <summary>Microsoft's Fluent 2 as Windows 11 draws it: the Windows accent, 4 px corners, compact controls, Segoe UI.</summary>
	public static MauiTheme Fluent => s_fluent ??= FluentTheme.Create();
	/// <summary>GNOME's libadwaita: GNOME blue, rounded flat controls, cards with hairlines.</summary>
	public static MauiTheme Adwaita => s_adwaita ??= AdwaitaTheme.Create();
	/// <summary>macOS (AppKit): the desktop Apple look, smaller controls, an accent-blue switch.</summary>
	public static MauiTheme MacOS => s_macos ??= MacOSTheme.Create();
	/// <summary>An accessibility theme: black and white, strong edges, larger text, yellow accents in the dark.</summary>
	public static MauiTheme HighContrast => s_highContrast ??= HighContrastTheme.Create();

	/// <summary>Every built-in theme, for a theme picker.</summary>
	public static IReadOnlyList<MauiTheme> All => [Cupertino, Material, Fluent, Adwaita, MacOS, HighContrast];

	/// <summary>The built-in theme with this <see cref="MauiTheme.Id"/>, or null.</summary>
	public static MauiTheme? Find(string? id)
		=> string.IsNullOrEmpty(id) ? null : All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

	/// <summary>The applied theme, or null.</summary>
	public static MauiTheme? Current { get; private set; }

	/// <summary>True while the app shows its dark theme.</summary>
	public static bool IsDark { get; private set; }

	/// <summary>The variant in use: <see cref="Current"/>'s light or dark one, or null.</summary>
	public static ThemeVariant? CurrentVariant => Current?.Variant(IsDark);

	/// <summary>Raised after a theme is applied or removed, and when the app switches between light and dark.</summary>
	public static event EventHandler? Changed;

	static Application? s_application;
	static ResourceDictionary? s_resources;
	static ResourceDictionary? s_reset;

	/// <summary>
	/// Applies <paramref name="theme"/> to the app (<see cref="Application.Current"/> unless given), or removes the
	/// applied one when null. Call it on the UI thread: in the App constructor for the starting theme, and from a
	/// picker to switch.
	/// </summary>
	/// <remarks>
	/// MAUI tells views nothing when a merged dictionary is removed, so views on screen would keep a removed theme's
	/// styles. Removing a theme therefore leaves a dictionary under the same style keys holding what the app itself
	/// resolves for each (its own style, else an empty one), and every view drops the theme's setters. It goes when a
	/// theme is applied again.
	/// </remarks>
	public static void Apply(MauiTheme? theme, Application? application = null)
	{
		var app = application ?? Application.Current
			?? throw new InvalidOperationException("MauiThemes.Apply needs the application: call it from the App constructor or later.");
		Attach(app);
		var merged = app.Resources.MergedDictionaries;

		var previous = s_resources;
		Current = theme;
		IsDark = app.RequestedTheme == AppTheme.Dark;
		s_resources = theme is null ? null : ThemeStyles.Create(theme, IsDark);

		// Everything out before anything in: with two style dictionaries merged at once MAUI restyles every Border once
		// per key of the new one, each time rebuilding the merged resources for its stroke, and a switch never ended.
		if (previous is not null)
			merged.Remove(previous);
		if (s_reset is not null)
			merged.Remove(s_reset);
		s_reset = theme is null && previous is not null ? ThemeStyles.CreateReset(previous, app.Resources) : null;
		if (s_resources is not null)
			merged.Add(s_resources);
		if (s_reset is not null)
			merged.Add(s_reset);
		Publish();
	}

	static void Attach(Application app)
	{
		if (ReferenceEquals(s_application, app))
			return;
		if (s_application is not null)
			s_application.RequestedThemeChanged -= OnRequestedThemeChanged;
		s_application = app;
		app.RequestedThemeChanged += OnRequestedThemeChanged;
	}

	static void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e)
	{
		var dark = e.RequestedTheme == AppTheme.Dark;
		if (dark == IsDark)
			return;
		IsDark = dark;
		if (Current is not null && s_resources is not null)
			ThemeStyles.WriteColors(s_resources, Current.Variant(dark).Palette);
		Publish();
	}

	static void Publish()
	{
#if BROWSER
		Browser.WebThemeVariables.Write(Current, IsDark);
#endif
		Changed?.Invoke(null, EventArgs.Empty);
	}
}
