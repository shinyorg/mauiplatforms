using Microsoft.Maui.Essentials.MauiGraphics.Linux;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Linux;

using SampleGallery;

namespace SampleGraphics.Linux;

public class SampleApp : LinuxMgApplication
{
	static Microsoft.Maui.Dispatching.IDispatcher UiDispatcher => Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;

	/// <summary>Writes the first window, as the backend draws it (off screen, with Cairo), to a PNG.</summary>
	void WriteSnapshot(string path)
	{
		if (Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.Maui.Platform.MauiGraphics.MgRoot root)
			return;
		if (root.Snapshot() is not { } bitmap)
			return;
		File.WriteAllBytes(path, bitmap.EncodePng());
		Console.WriteLine($"Snapshot written to {path}");
	}

	/// <summary>
	/// MG_TOUR=/path/to/folder: opens every gallery page in turn, writes each one to a PNG there, then quits. Errors the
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
		if (Environment.GetEnvironmentVariable("MG_TOUR") is { Length: > 0 } tour)
		{
			Tour(tour);
			return;
		}
		// MG_PAGE="Page title": opens that gallery page once the window is up.
		if (Environment.GetEnvironmentVariable("MG_PAGE") is { Length: > 0 } page)
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		// MG_SNAPSHOT=/path/to.png: writes the first window to a PNG once it has settled, for checking rendering.
		if (Environment.GetEnvironmentVariable("MG_SNAPSHOT") is { Length: > 0 } path)
		{
			var delay = Environment.GetEnvironmentVariable("MG_PAGE") is { Length: > 0 } ? 3 : 1.5;
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(delay), () => WriteSnapshot(path));
		}
		// MG_QUIT_AFTER=seconds: quits by itself (for unattended runs, e.g. in a container).
		if (double.TryParse(Environment.GetEnvironmentVariable("MG_QUIT_AFTER"), System.Globalization.CultureInfo.InvariantCulture, out var seconds))
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(seconds), () => GtkApplication.Quit());
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppMgLinux(_ => new App())
			.UseMgLinuxEssentials()
			.ConfigureSampleGraphics();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => LinuxMgApplication.Run<SampleApp>(args);
}
