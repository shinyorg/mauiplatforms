using Microsoft.Maui.Graphics;
using Platform.Maui.Themes;

namespace SampleGallery;

/// <summary>
/// A theme of the gallery's own, made with MauiThemes.Create from a few choices and registered, so the Themes page and
/// the menu's picker offer it next to the built-in ones (docs/themes, "Your own theme").
/// </summary>
public static class SampleThemes
{
	public static MauiTheme Ocean { get; } = MauiThemes.Create(new ThemeOptions
	{
		Id = "ocean",
		Name = "Ocean",
		Description = "A theme of our own: Material 3 in teal, a teal tint in the surfaces, rounder corners.",
		BasedOn = MauiThemes.Material,
		Primary = Color.FromArgb("#00696D"),
		Secondary = Color.FromArgb("#4A6365"),
		SurfaceTint = 0.05,
		CornerRadius = 14,
	});

	/// <summary>Lists the gallery's themes in MauiThemes.All; before the app starts.</summary>
	public static void Register() => MauiThemes.Register(Ocean);
}
