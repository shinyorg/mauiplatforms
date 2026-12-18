using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;

namespace Platform.Maui.Themes.Web;

public static class WebThemesHostBuilderExtensions
{
	/// <summary>
	/// Platform.Maui.Themes on Platform.Maui.Web: everything UseMauiThemes does, and text and picker fields drawn in their
	/// theme's frame (outlined, underlined, filled or a rounded rect) with its focus accent and light or dark pop-ups,
	/// app-wide or where a theme styles part of the app. Use it in place of UseMauiThemes.
	/// </summary>
	public static MauiAppBuilder UseWebThemes(this MauiAppBuilder builder)
	{
		builder.UseMauiThemes();
		builder.Services.AddSingleton<IMauiInitializeService>(static _ => new WebFieldThemes.Initializer());
		return builder;
	}
}
