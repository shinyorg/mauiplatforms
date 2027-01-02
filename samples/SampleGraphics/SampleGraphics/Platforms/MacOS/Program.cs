using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.MacOS;

using SampleGallery;

namespace SampleGraphics.MacOS;

/// <summary>
/// The MAUI Graphics gallery on macOS. Verification hooks (environment variables on the executable):
/// <list type="bullet">
/// <item>MG_PAGE="Page title": opens that gallery page at launch.</item>
/// <item>MG_WINDOW_SHOT=/path/to.png: captures the app's window a few seconds in.</item>
/// <item>MG_TOUR=/path/to/folder: opens every gallery page in turn, captures the window of each to a PNG there and
/// logs backend errors to stderr after a "[tour] page" marker, then quits.</item>
/// <item>MG_SNAPSHOT=/path/to.png: renders the window off screen (a CoreGraphics bitmap context) a few seconds in.</item>
/// </list>
/// </summary>
public class SampleApp : MacMgApplication
{
	static readonly Microsoft.Maui.Essentials.Drawn.MacOS.ScreenshotImplementation Screenshots = new();

	static async Task<bool> CaptureWindow(string file)
	{
		var app = AppKit.NSApplication.SharedApplication;
		var window = app.MainWindow ?? app.DangerousWindows.ToArray().FirstOrDefault(w => w.IsVisible);
		if (window is null || await Screenshots.CaptureAsync(window) is not { } shot)
			return false;
		await using var stream = await shot.OpenReadAsync(Microsoft.Maui.Media.ScreenshotFormat.Png);
		await using var output = File.Create(file);
		await stream.CopyToAsync(output);
		return true;
	}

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
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.2), async () =>
			{
				if (!await CaptureWindow(file))
					Console.Error.WriteLine($"[tour] {title}: window capture failed");
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}

	protected override void OnStarted()
	{
		if (Environment.GetEnvironmentVariable("MG_TOUR") is { Length: > 0 } tour)
		{
			Tour(tour);
			return;
		}
		var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;
		if (Environment.GetEnvironmentVariable("MG_PAGE") is { Length: > 0 } page)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		if (Environment.GetEnvironmentVariable("MG_SNAPSHOT") is { Length: > 0 } snapshot)
		{
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(4), () =>
			{
				var root = Windows.Select(w => w.Handler?.PlatformView).OfType<Microsoft.Maui.Platform.MauiGraphics.MgRoot>().FirstOrDefault();
				if (root?.Snapshot() is { } bitmap)
				{
					File.WriteAllBytes(snapshot, bitmap.EncodePng());
					Console.Error.WriteLine($"Snapshot saved to {snapshot}");
				}
				else
				{
					Console.Error.WriteLine("Snapshot failed");
				}
				if (Environment.GetEnvironmentVariable("MG_QUIT") == "1")
					AppKit.NSApplication.SharedApplication.Terminate(AppKit.NSApplication.SharedApplication);
			});
		}
		if (Environment.GetEnvironmentVariable("MG_WINDOW_SHOT") is { Length: > 0 } windowShot)
		{
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(4), async () =>
			{
				Console.Error.WriteLine(await CaptureWindow(windowShot) ? $"Window captured to {windowShot}" : "Window capture failed");
				if (Environment.GetEnvironmentVariable("MG_QUIT") == "1")
					AppKit.NSApplication.SharedApplication.Terminate(AppKit.NSApplication.SharedApplication);
			});
		}
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppMgMacOS(_ => new App())
			.UseDrawnEssentials()
			.ConfigureSampleGraphics();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => MacMgApplication.Run<SampleApp>(args);
}
