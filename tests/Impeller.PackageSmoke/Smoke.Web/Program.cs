using ImpellerSmoke;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;

public class SmokeWebApp : WebImpellerApplication
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiAppImpellerWeb(_ => new SmokeApp()).Build();
}

public static class Program
{
	public static Task Main() => new SmokeWebApp().RunAsync();
}
