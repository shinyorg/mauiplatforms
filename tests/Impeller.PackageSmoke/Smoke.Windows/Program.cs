using ImpellerSmoke;
using Microsoft.Maui.Essentials.Impeller.Windows;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Windows;

public class SmokeWindowsApp : WindowsImpellerApplication
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiAppImpellerWindows(_ => new SmokeApp()).UseImpellerWindowsEssentials().Build();
}

public static class Program
{
	[STAThread]
	public static int Main(string[] args) => WindowsImpellerApplication.Run<SmokeWindowsApp>(args);
}
