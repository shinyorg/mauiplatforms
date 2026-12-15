using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.iOS;

namespace Bench;

public class BenchIosApp : IosSkiaApplication
{
	protected override MauiApp CreateMauiApp() =>
		BenchHost.Build(static builder => builder.UseMauiAppSkiaIos(_ => new BenchApp()));
}

public static class Program
{
	public static void Main(string[] args)
	{
		BenchHost.Started();
		IosSkiaApplication.Run<BenchIosApp>(args);
	}
}
