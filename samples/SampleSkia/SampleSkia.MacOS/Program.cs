using Microsoft.Maui.Essentials.Skia.MacOS;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.MacOS;

using SampleGallery;

namespace SampleSkia.MacOS;

public class SampleApp : MacSkiaApplication
{
	/// <summary>SKIA_SNAPSHOT=/path/to.png: writes the first window to a PNG once it has settled, for checking rendering.</summary>
	/// <summary>
	/// SKIA_TOUR=/path/to/folder: opens every gallery page in turn, writes each one to a PNG there, then quits. Errors the
	/// backend reports go to stderr after a "[tour] page" marker, so a run is a quick check of the whole gallery.
	/// </summary>
	void Tour(string folder)
	{
		Directory.CreateDirectory(folder);
		var titles = MainShell.Tabs.SelectMany(t => t.Items).Select(i => i.Title).Distinct().ToList();
		var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;
		var index = 0;
		void Next()
		{
			if (index >= titles.Count || MainShell.Current is not { } shell)
			{
				Console.Error.WriteLine($"[tour] done: {titles.Count} pages");
				if (Microsoft.Maui.Platform.Skia.SkiaRenderDebug.VerifyDamage)
					Console.Error.WriteLine($"[tour] damage verify: {Microsoft.Maui.Platform.Skia.SkiaRenderDebug.VerifyFailures} of {Microsoft.Maui.Platform.Skia.SkiaRenderDebug.VerifyFrames} partial frames differed");
				AppKit.NSApplication.SharedApplication.Terminate(AppKit.NSApplication.SharedApplication);
				return;
			}
			var title = titles[index];
			var file = Path.Combine(folder, $"{index:000}-{new string(title.Where(char.IsLetterOrDigit).ToArray())}.png");
			index++;
			Console.Error.WriteLine($"[tour] {title}");
			try
			{
				shell.Navigate(title);
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine($"[tour] {title} failed to open: {ex}");
			}
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.2), () =>
			{
				if (Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.Maui.Platform.Skia.SkiaRoot root)
				{
					using var image = root.Snapshot();
					using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 80);
					File.WriteAllBytes(file, data.ToArray());
					// SKIA_TOUR_SWEEP=<step>: hover a grid over the page and scroll it (with SKIA_DEBUG_DAMAGE=verify, a damage check).
					if (double.TryParse(Environment.GetEnvironmentVariable("SKIA_TOUR_SWEEP"), out var step) && step > 0)
					{
						SkiaDamageBench.Sweep(root, dispatcher, step, Next);
						return;
					}
				}
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}

	protected override void OnStarted()
	{
		if (Environment.GetEnvironmentVariable("SKIA_TOUR") is { Length: > 0 } tour)
		{
			Tour(tour);
			return;
		}
		// SKIA_PAGE="Page title": opens that gallery page once the window is up.
		if (Environment.GetEnvironmentVariable("SKIA_PAGE") is { Length: > 0 } page)
			Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		// SKIA_BENCH=idle|caret|hover: measures dirty-region repaint on the page (see SkiaDamageBench), then quits.
		if (Environment.GetEnvironmentVariable("SKIA_BENCH") is { Length: > 0 } bench)
		{
			var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(3), () =>
			{
				if (Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.Maui.Platform.Skia.SkiaRoot root)
					SkiaDamageBench.Run(root, dispatcher, bench, TimeSpan.FromSeconds(6), () => AppKit.NSApplication.SharedApplication.Terminate(AppKit.NSApplication.SharedApplication));
			});
		}
		// SKIA_WINDOW_SHOT=/path/to.png: captures the app's own window, native views (web views) included, a few seconds in.
		// Only this window is captured, never the rest of the screen.
		if (Environment.GetEnvironmentVariable("SKIA_WINDOW_SHOT") is { Length: > 0 } windowShot)
			Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!.DispatchDelayed(TimeSpan.FromSeconds(4), async () =>
			{
				var window = AppKit.NSApplication.SharedApplication.MainWindow ?? AppKit.NSApplication.SharedApplication.DangerousWindows.ToArray().FirstOrDefault(w => w.IsVisible);
				var screenshots = IPlatformApplication.Current?.Services.GetService(typeof(Microsoft.Maui.Media.IScreenshot)) as Microsoft.Maui.Essentials.Skia.MacOS.ScreenshotImplementation;
				if (window is null || screenshots is null || await screenshots.CaptureAsync(window) is not { } shot)
				{
					Console.Error.WriteLine("Window capture failed");
					return;
				}
				await using var stream = await shot.OpenReadAsync(Microsoft.Maui.Media.ScreenshotFormat.Png);
				await using var file = File.Create(windowShot);
				await stream.CopyToAsync(file);
				Console.Error.WriteLine($"Window captured to {windowShot}");
			});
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
			.UseSkiaMacOSEssentials()
			.ConfigureSampleSkia();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => MacSkiaApplication.Run<SampleApp>(args);
}
