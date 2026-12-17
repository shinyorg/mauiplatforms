using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Platform.Maui.Themes.Drawn;

namespace Platform.Maui.Themes.Skia;

public static class SkiaThemesHostBuilderExtensions
{
	/// <summary>
	/// Platform.Maui.Themes on the Skia backend: loads the themes' fonts into it and keeps its drawn controls on the
	/// applied theme (<see cref="MauiThemes.Apply"/>), shapes included. Use it in place of UseMauiThemes.
	/// </summary>
	public static MauiAppBuilder UseSkiaThemes(this MauiAppBuilder builder)
	{
		builder.UseMauiThemes(registerFonts: false);
		builder.Services.AddSingleton<IMauiInitializeService>(static _ => new DrawnThemeBridge.Initializer());
		return builder;
	}
}
