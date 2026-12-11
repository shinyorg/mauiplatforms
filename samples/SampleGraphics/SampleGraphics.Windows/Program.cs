using Microsoft.Maui.Essentials.MauiGraphics.Windows;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Windows;

using SampleGallery;

namespace SampleGraphics.Windows;

/// <summary>
/// The gallery on the Win32 host. Verification hooks (environment variables), as on the macOS head:
/// MG_SNAPSHOT=C:\path\to.png writes the first window to a PNG once it has settled; MG_PAGE="Page title" opens that
/// page at launch; MG_TOUR=C:\folder opens every page in turn, writes each to a PNG there, then quits. MG_ESSENTIALS=C:\path\report.txt calls
/// every MAUI Essentials facade that needs no user interaction (EssentialsCheck), writes the results there, then quits.
/// MAUI_MG_RENDERER=d3d12|gl|raster picks the renderer.
/// </summary>
public class SampleApp : WindowsMgApplication
{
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
				Environment.Exit(0);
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
				WriteSnapshot(file);
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}

	void WriteSnapshot(string path)
	{
		if (Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.Maui.Platform.MauiGraphics.MgRoot root)
			return;
		if (root.Snapshot() is not { } bitmap)
			return;
		File.WriteAllBytes(path, bitmap.EncodePng());
		Console.WriteLine($"Snapshot written to {path}");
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
		if (Environment.GetEnvironmentVariable("MG_SNAPSHOT") is { Length: > 0 } path)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), () => WriteSnapshot(path));
		if (Environment.GetEnvironmentVariable("MG_ESSENTIALS") is { Length: > 0 } report)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(3), async () =>
			{
				await EssentialsCheck.RunAsync(report);
				Environment.Exit(0);
			});
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppMgWindows(_ => new App())
			.UseMgWindowsEssentials()
			.ConfigureSampleGraphics();
		return builder.Build();
	}
}

public static class Program
{
	[STAThread]
	public static int Main(string[] args) => WindowsMgApplication.Run<SampleApp>(args);
}
