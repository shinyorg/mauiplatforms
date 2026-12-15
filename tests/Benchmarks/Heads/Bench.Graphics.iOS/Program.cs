using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.iOS;

namespace Bench;

public class BenchIosApp : IosMgApplication
{
	protected override MauiApp CreateMauiApp() =>
		BenchHost.Build(static builder => builder.UseMauiAppMgIos(_ => new BenchApp()));
}

public static class Program
{
	public static void Main(string[] args)
	{
		BenchHost.Started();
		IosMgApplication.Run<BenchIosApp>(args);
	}
}
