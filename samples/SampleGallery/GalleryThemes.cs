using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using Platform.Maui.Themes;

namespace SampleGallery;

/// <summary>
/// Which look the gallery wears: its own (violet, Bricolage and Instrument Sans) or one of Platform.Maui.Themes'
/// themes, picked in the menu's footer or on the Themes page and kept in Preferences. A picked theme takes over the
/// implicit styles (the gallery's step aside) and the gallery's color tokens and fonts take the theme's (<see cref="Theme.Resolve"/>).
/// </summary>
public static class GalleryThemes
{
	const string PreferenceKey = "gallery-theme";

	static Application? s_app;
	static ResourceDictionary? s_galleryStyles;

	static IReadOnlyList<MauiTheme?>? s_choices;

	/// <summary>The choices, in order: null is the gallery's own look, then the built-in and registered themes.</summary>
	public static IReadOnlyList<MauiTheme?> Choices => s_choices ??= [null, .. MauiThemes.All];

	public static string NameOf(MauiTheme? theme) => theme?.Name ?? "Gallery";

	/// <summary>Raised after a theme is picked.</summary>
	public static event EventHandler? Changed;

	/// <summary>Called from the App constructor: the gallery's styles, then the theme picked last time.</summary>
	public static void Initialize(Application app)
	{
		s_app = app;
		s_galleryStyles = Theme.CreateResources();
		Select(Find(ReadPreference()), save: false);
	}

	public static void Select(MauiTheme? theme) => Select(theme, save: true);

	static void Select(MauiTheme? theme, bool save)
	{
		if (s_app is not { } app || s_galleryStyles is not { } galleryStyles)
			return;

		MauiThemes.Apply(theme, app);
		var merged = app.Resources.MergedDictionaries;
		if (theme is null && !merged.Contains(galleryStyles))
			merged.Add(galleryStyles);
		else if (theme is not null)
			merged.Remove(galleryStyles);
		Theme.Apply(app.Resources, app.RequestedTheme);

		if (save)
			WritePreference(theme?.Id ?? "");
		Changed?.Invoke(null, EventArgs.Empty);
	}

	static MauiTheme? Find(string id) => MauiThemes.Find(id);

	// The gallery runs where Preferences may be missing (a backend without Essentials): it then starts in its own look.
	static string ReadPreference()
	{
		try
		{
			return Preferences.Default.Get(PreferenceKey, "");
		}
		catch (Exception ex) when (ex is NotImplementedException or NotSupportedException or InvalidOperationException)
		{
			return "";
		}
	}

	static void WritePreference(string id)
	{
		try
		{
			Preferences.Default.Set(PreferenceKey, id);
		}
		catch (Exception ex) when (ex is NotImplementedException or NotSupportedException or InvalidOperationException)
		{
			Console.WriteLine($"[gallery] The theme choice isn't saved: {ex.Message}");
		}
	}
}
