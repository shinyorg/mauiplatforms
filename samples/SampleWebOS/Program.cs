using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Platform.Web;
using Microsoft.Maui.Platform.Web.Hosting;

namespace SampleWebOS;

public class SampleWebOSApp : WebMauiApplication
{
	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppWeb(_ => new App())
			.ConfigureFonts(fonts => fonts.AddFont("InstrumentSans.ttf", Theme.Font))
			.UseWebEssentials();
		return builder.Build();
	}
}

public static class Program
{
	public static Task Main() => new SampleWebOSApp().RunAsync();
}
