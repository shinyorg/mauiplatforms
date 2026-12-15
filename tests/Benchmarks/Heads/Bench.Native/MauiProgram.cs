using Microsoft.Maui.Hosting;

namespace Bench;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp() => BenchHost.Build(static builder => builder.UseMauiApp<BenchApp>());
}
