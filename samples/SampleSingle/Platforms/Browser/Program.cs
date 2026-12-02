using Microsoft.Maui.Platform.Web;

namespace SampleSingle;

// Platforms/Browser is compiled for net11.0-browser only, like Platforms/MacCatalyst for Mac Catalyst.
public class SampleSingleWebApp : WebMauiApplication
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
	public static Task Main() => new SampleSingleWebApp().RunAsync();
}
