using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Web;

namespace Bench;

public class BenchWebApp : WebSkiaApplication
{
	protected override MauiApp CreateMauiApp()
	{
		BenchHost.ReadQuery(System.Runtime.InteropServices.JavaScript.JSHost.GlobalThis.GetPropertyAsJSObject("location")?.GetPropertyAsString("search"));
		return BenchHost.Build(static builder => builder.UseMauiAppSkiaWeb(_ => new BenchApp()));
	}
}

public static class Program
{
	public static async Task Main()
	{
		BenchHost.Started();
		await new BenchWebApp().RunAsync();
	}
}
