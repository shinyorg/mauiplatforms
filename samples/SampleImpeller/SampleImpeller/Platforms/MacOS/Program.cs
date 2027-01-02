using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.MacOS;

using SampleGallery;

namespace SampleImpeller.MacOS;

/// <summary>
/// The MAUI Impeller gallery on macOS. Verification hooks (environment variables on the executable):
/// <list type="bullet">
/// <item>IMPELLER_PAGE="Page title": opens that gallery page at launch.</item>
/// <item>IMPELLER_WINDOW_SHOT=/path/to.png: captures the app's window a few seconds in.</item>
/// <item>IMPELLER_SNAPSHOT=/path/to.png: the first window, as Impeller drew it off screen, to a PNG.</item>
/// <item>IMPELLER_TOUR=/path/to/folder: opens every gallery page in turn, writes each one's snapshot to a PNG there and
/// logs backend errors to stderr after a "[tour] page" marker, then quits.</item>
/// </list>
/// </summary>
public class SampleApp : MacImpellerApplication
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

	/// <summary>The first window rendered off screen and read back, as a PNG.</summary>
	bool WriteSnapshot(string file)
	{
		if (Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.Maui.Platform.Impeller.ImpellerRoot root || root.Snapshot() is not { } bitmap)
			return false;
		File.WriteAllBytes(file, bitmap.EncodePng());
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
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.2), () =>
			{
				if (!WriteSnapshot(file))
					Console.Error.WriteLine($"[tour] {title}: snapshot failed");
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}

	protected override void OnStarted()
	{
		if (Environment.GetEnvironmentVariable("IMPELLER_TOUR") is { Length: > 0 } tour)
		{
			Tour(tour);
			return;
		}
		var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;
		if (Environment.GetEnvironmentVariable("IMPELLER_PAGE") is { Length: > 0 } page)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		if (Environment.GetEnvironmentVariable("IMPELLER_SNAPSHOT") is { Length: > 0 } snapshot)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), () => Console.WriteLine(WriteSnapshot(snapshot) ? $"Snapshot written to {snapshot}" : "Snapshot failed"));
		if (Environment.GetEnvironmentVariable("IMPELLER_WINDOW_SHOT") is { Length: > 0 } windowShot)
		{
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(4), async () =>
			{
				Console.Error.WriteLine(await CaptureWindow(windowShot) ? $"Window captured to {windowShot}" : "Window capture failed");
				if (Environment.GetEnvironmentVariable("IMPELLER_QUIT") == "1")
					AppKit.NSApplication.SharedApplication.Terminate(AppKit.NSApplication.SharedApplication);
			});
		}
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppImpellerMacOS(_ => new App())
			.UseDrawnEssentials()
			.ConfigureSampleImpeller();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => MacImpellerApplication.Run<SampleApp>(args);
}
