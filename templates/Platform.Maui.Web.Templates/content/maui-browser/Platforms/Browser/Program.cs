using Microsoft.Maui.Platform.Web;

namespace MauiBrowserApp;

// Compiled for net11.0-browser only, like Platforms/Android for Android.
public class WebApp : WebMauiApplication
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
	public static Task Main() => new WebApp().RunAsync();
}
