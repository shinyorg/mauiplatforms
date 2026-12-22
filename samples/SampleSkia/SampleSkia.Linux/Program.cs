using Microsoft.Maui.Essentials.Skia.Linux;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Linux;

using SampleGallery;

namespace SampleSkia.Linux;

public class SampleApp : LinuxSkiaApplication
{
	static Microsoft.Maui.Dispatching.IDispatcher UiDispatcher => Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;

	/// <summary>Writes the first window, as Skia draws it (on the CPU), to a PNG.</summary>
	void WriteSnapshot(string path)
	{
		if (Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.Maui.Platform.Skia.SkiaRoot root)
			return;
		using var image = root.Snapshot();
		using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
		File.WriteAllBytes(path, data.ToArray());
		Console.WriteLine($"Snapshot written to {path}");
	}

	/// <summary>
	/// SKIA_TOUR=/path/to/folder: opens every gallery page in turn, writes each one to a PNG there, then quits. Errors the
	/// backend reports go to stderr after a "[tour] page" marker, so a run is a quick check of the whole gallery.
	/// </summary>
	void Tour(string folder)
	{
		Directory.CreateDirectory(folder);
		var titles = MainShell.Tabs.SelectMany(t => t.Items).Select(i => i.Title).Distinct().ToList();
		var index = 0;
		void Next()
		{
			if (index >= titles.Count || MainShell.Current is not { } shell)
			{
				Console.Error.WriteLine($"[tour] done: {titles.Count} pages");
				GtkApplication.Quit();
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
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.2), () =>
			{
				WriteSnapshot(file);
				Next();
			});
		}
		UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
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
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		// SKIA_BENCH=idle|caret|hover: measures dirty-region repaint on the page (see SkiaDamageBench), then quits.
		if (Environment.GetEnvironmentVariable("SKIA_BENCH") is { Length: > 0 } bench)
		{
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(3), () =>
			{
				if (Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.Maui.Platform.Skia.SkiaRoot root)
					SkiaDamageBench.Run(root, UiDispatcher, bench, TimeSpan.FromSeconds(6), () => GtkApplication.Quit());
			});
		}
		// SKIA_SNAPSHOT=/path/to.png: writes the first window to a PNG once it has settled, for checking rendering.
		if (Environment.GetEnvironmentVariable("SKIA_SNAPSHOT") is { Length: > 0 } path)
		{
			var delay = Environment.GetEnvironmentVariable("SKIA_PAGE") is { Length: > 0 } ? 3 : 1.5;
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(delay), () => WriteSnapshot(path));
		}
		// SKIA_QUIT_AFTER=seconds: quits by itself (for unattended runs, e.g. in a container).
		if (double.TryParse(Environment.GetEnvironmentVariable("SKIA_QUIT_AFTER"), System.Globalization.CultureInfo.InvariantCulture, out var seconds))
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(seconds), () => GtkApplication.Quit());
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppSkiaLinux(_ => new App())
			.UseSkiaLinuxEssentials()
			.ConfigureSampleSkia();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => LinuxSkiaApplication.Run<SampleApp>(args);
}
