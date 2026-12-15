using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.MacOS;

namespace Bench;

public class BenchMacApp : MacMgApplication
{
	protected override MauiApp CreateMauiApp() =>
		BenchHost.Build(static builder => builder.UseMauiAppMgMacOS(_ => new BenchApp()));
}

public static class Program
{
	public static void Main(string[] args)
	{
		BenchHost.Started();
		MacMgApplication.Run<BenchMacApp>(args);
	}
}
