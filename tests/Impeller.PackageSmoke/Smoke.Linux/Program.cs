using ImpellerSmoke;
using Microsoft.Maui.Essentials.Impeller.Linux;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Linux;

public class SmokeLinuxApp : LinuxImpellerApplication
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiAppImpellerLinux(_ => new SmokeApp()).UseImpellerLinuxEssentials().Build();
}

public static class Program
{
	public static void Main(string[] args) => LinuxImpellerApplication.Run<SmokeLinuxApp>(args);
}
