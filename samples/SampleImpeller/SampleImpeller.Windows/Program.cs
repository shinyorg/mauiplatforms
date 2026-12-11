using Microsoft.Maui.Essentials.Impeller.Windows;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Windows;

using SampleGallery;

namespace SampleImpeller.Windows;

/// <summary>
/// The gallery on the Win32 host. Verification hooks (environment variables), as on the Linux head:
/// IMPELLER_SNAPSHOT=C:\path\to.png writes the first window, drawn off screen, to a PNG once it has settled;
/// IMPELLER_PAGE="Page title" opens that page at launch; IMPELLER_TOUR=C:\folder opens every page in turn, writes each
/// to a PNG there, then quits; IMPELLER_ESSENTIALS=C:\path\report.txt calls
/// every MAUI Essentials facade that needs no user interaction (EssentialsCheck), writes the results there, then quits. IMPELLER_QUIT_AFTER=seconds quits by itself. MAUI_IMPELLER_ANGLE=warp makes ANGLE use
/// WARP (Direct3D's CPU rasterizer) instead of the GPU.
/// </summary>
public class SampleApp : WindowsImpellerApplication
{
	static Microsoft.Maui.Dispatching.IDispatcher UiDispatcher => Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;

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
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.2), () =>
			{
				WriteSnapshot(file);
				Next();
			});
		}
		UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}

	/// <summary>Writes the first window, as Impeller drew it off screen, to a PNG.</summary>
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
		if (Environment.GetEnvironmentVariable("IMPELLER_PAGE") is { Length: > 0 } page)
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		if (Environment.GetEnvironmentVariable("IMPELLER_SNAPSHOT") is { Length: > 0 } path)
		{
			var delay = Environment.GetEnvironmentVariable("IMPELLER_PAGE") is { Length: > 0 } ? 3 : 1.5;
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(delay), () => WriteSnapshot(path));
		}
		if (Environment.GetEnvironmentVariable("IMPELLER_ESSENTIALS") is { Length: > 0 } report)
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(3), async () =>
			{
				await EssentialsCheck.RunAsync(report);
				Environment.Exit(0);
			});
		if (double.TryParse(Environment.GetEnvironmentVariable("IMPELLER_QUIT_AFTER"), System.Globalization.CultureInfo.InvariantCulture, out var seconds))
			UiDispatcher.DispatchDelayed(TimeSpan.FromSeconds(seconds), () => Environment.Exit(0));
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
