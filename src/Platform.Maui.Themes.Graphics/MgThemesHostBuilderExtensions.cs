using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Platform.Maui.Themes.Drawn;

namespace Platform.Maui.Themes.Graphics;

public static class MgThemesHostBuilderExtensions
{
	/// <summary>
	/// Platform.Maui.Themes on the Microsoft.Maui.Graphics backend: loads the themes' fonts into it and keeps its drawn controls on the
	/// applied theme (<see cref="MauiThemes.Apply"/>), shapes included. Use it in place of UseMauiThemes.
	/// </summary>
	public static MauiAppBuilder UseGraphicsThemes(this MauiAppBuilder builder)
	{
		builder.UseMauiThemes(registerFonts: false);
		builder.Services.AddSingleton<IMauiInitializeService>(static _ => new DrawnThemeBridge.Initializer());
		return builder;
	}
}
