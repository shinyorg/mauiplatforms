using Microsoft.Maui.Essentials.Impeller.Windows;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Windows;

namespace SampleImpeller.Windows;

/// <summary>
/// The gallery on the Win32 host. Verification hooks (environment variables), as on the macOS head:
/// IMPELLER_SNAPSHOT=C:\path\to.png writes the first window to a PNG once it has settled; IMPELLER_PAGE="Page title" opens that
/// page at launch; IMPELLER_TOUR=C:\folder opens every page in turn, writes each to a PNG there, then quits.
/// MAUI_IMPELLER_RENDERER=d3d12|gl|raster picks the renderer.
/// </summary>
public class SampleApp : WindowsImpellerApplication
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
		if (Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.Maui.Platform.Impeller.ImpellerRoot root || root.Snapshot() is not { } bitmap)
		{
			Console.WriteLine("Snapshot failed");
			return;
		}
		File.WriteAllBytes(path, bitmap.EncodePng());
		Console.WriteLine($"Snapshot written to {path}");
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
		if (Environment.GetEnvironmentVariable("IMPELLER_SNAPSHOT") is { Length: > 0 } path)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), () => WriteSnapshot(path));
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppImpellerWindows(_ => new App())
			.UseImpellerWindowsEssentials()
			.ConfigureSampleImpeller();
		return builder.Build();
	}
}

public static class Program
{
	[STAThread]
	public static int Main(string[] args) => WindowsImpellerApplication.Run<SampleApp>(args);
}
