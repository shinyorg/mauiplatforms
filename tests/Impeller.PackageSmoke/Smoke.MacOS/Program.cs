using ImpellerSmoke;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.MacOS;

public class SmokeMacApp : MacImpellerApplication
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiAppImpellerMacOS(_ => new SmokeApp()).Build();
}

public static class Program
{
	public static void Main(string[] args) => MacImpellerApplication.Run<SmokeMacApp>(args);
}
