using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;

namespace Bench;

public class BenchWebApp : WebImpellerApplication
{
	protected override MauiApp CreateMauiApp()
	{
		BenchHost.ReadQuery(System.Runtime.InteropServices.JavaScript.JSHost.GlobalThis.GetPropertyAsJSObject("location")?.GetPropertyAsString("search"));
		return BenchHost.Build(static builder => builder.UseMauiAppImpellerWeb(_ => new BenchApp()));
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
