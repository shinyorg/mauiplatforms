#if BROWSER
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Platform.Web.Hosting;
#endif

using Platform.Maui.Themes;

namespace SampleSingle;

// Shared by every target framework. The browser is just another platform: #if BROWSER, like #if ANDROID or #if IOS.
public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
#if BROWSER
		builder
			.UseMauiAppWeb(_ => new App())
			.UseWebEssentials();
		// The splash screen (Resources/Splash/splash.svg, the MauiSplashScreen) shows while .NET loads and hides once
		// the first window is up. Here it also waits for a pretend startup task.
		Microsoft.Maui.Platform.Web.WebSplashScreen.KeepVisibleUntil(Task.Delay(1500));
#else
		builder.UseMauiApp<App>();
#endif
		// Platform.Maui.Themes' fonts (Inter, Roboto); App applies the theme.
		builder.UseMauiThemes();
		builder.ConfigureFonts(fonts =>
		{
			fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
		});
		return builder.Build();
	}
}
