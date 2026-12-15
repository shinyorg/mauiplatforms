using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.iOS;

namespace Bench;

public class BenchIosApp : IosImpellerApplication
{
	protected override MauiApp CreateMauiApp() =>
		BenchHost.Build(static builder => builder.UseMauiAppImpellerIos(_ => new BenchApp()));
}

public static class Program
{
	public static void Main(string[] args)
	{
		BenchHost.Started();
		IosImpellerApplication.Run<BenchIosApp>(args);
	}
}
