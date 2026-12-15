using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.MacOS;

namespace Bench;

public class BenchMacApp : MacSkiaApplication
{
	protected override MauiApp CreateMauiApp() =>
		BenchHost.Build(static builder => builder.UseMauiAppSkiaMacOS(_ => new BenchApp()));
}

public static class Program
{
	public static void Main(string[] args)
	{
		BenchHost.Started();
		MacSkiaApplication.Run<BenchMacApp>(args);
	}
}
