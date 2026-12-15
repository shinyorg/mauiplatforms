using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Web;

namespace Bench;

public class BenchWebApp : WebMgApplication
{
	protected override MauiApp CreateMauiApp()
	{
		BenchHost.ReadQuery(System.Runtime.InteropServices.JavaScript.JSHost.GlobalThis.GetPropertyAsJSObject("location")?.GetPropertyAsString("search"));
		return BenchHost.Build(static builder => builder.UseMauiAppMgWeb(_ => new BenchApp()));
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
