using ImpellerSmoke;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.iOS;

public class SmokeIosApp : IosImpellerApplication
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiAppImpellerIos(_ => new SmokeApp()).Build();
}

public static class Program
{
	public static void Main(string[] args) => IosImpellerApplication.Run<SmokeIosApp>(args);
}
