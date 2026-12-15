using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.MacOS;

namespace Bench;

public class BenchMacApp : MacImpellerApplication
{
	protected override MauiApp CreateMauiApp() =>
		BenchHost.Build(static builder => builder.UseMauiAppImpellerMacOS(_ => new BenchApp()));
}

public static class Program
{
	public static void Main(string[] args)
	{
		BenchHost.Started();
		MacImpellerApplication.Run<BenchMacApp>(args);
	}
}
