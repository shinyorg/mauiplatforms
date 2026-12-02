using Microsoft.Maui.Platform.Web;

namespace MauiWebApp;

public class WebApp : WebMauiApplication
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
	public static Task Main() => new WebApp().RunAsync();
}
