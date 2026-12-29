using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web;
using Microsoft.Maui.Platform.Web.Hosting;

namespace Bench;

public class BenchWebApp : WebMauiApplication
{
	protected override MauiApp CreateMauiApp()
	{
		BenchHost.ReadQuery(System.Runtime.InteropServices.JavaScript.JSHost.GlobalThis.GetPropertyAsJSObject("location")?.GetPropertyAsString("search"));
		return BenchHost.Build(static builder => builder.UseMauiAppWeb(_ => new BenchApp()));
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
