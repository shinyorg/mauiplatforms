using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.MacOS;

namespace SampleSkia.MacOS;

public class SampleApp : MacSkiaApplication
{
	/// <summary>SKIA_SNAPSHOT=/path/to.png: writes the first window to a PNG once it has settled, for checking rendering.</summary>
	protected override void OnStarted()
	{
		if (Environment.GetEnvironmentVariable("SKIA_SNAPSHOT") is not { Length: > 0 } path)
			return;
		Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!.DispatchDelayed(TimeSpan.FromSeconds(1.5), () =>
		{
			if (Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.Maui.Platform.Skia.SkiaRoot root)
				return;
			using var image = root.Snapshot();
			using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
			System.IO.File.WriteAllBytes(path, data.ToArray());
			Console.WriteLine($"Snapshot written to {path}");
		});
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppSkiaMacOS(_ => new App())
			.ConfigureSampleSkia();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => MacSkiaApplication.Run<SampleApp>(args);
}
