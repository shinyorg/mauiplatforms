using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Platform.Skia;

namespace SampleGallery;

/// <summary>
/// The verification hooks the mobile heads (iOS, Android) share, driven by environment variables:
/// <list type="bullet">
/// <item>SKIA_SNAPSHOT=/path/to.png: the first window, as Skia drew it, to a PNG once it has settled.</item>
/// <item>SKIA_PAGE="Page title": opens that gallery page at launch.</item>
/// <item>SKIA_TOUR=/path/to/folder: opens every gallery page in turn, writes each to a PNG there and logs backend errors
/// after a "[tour] page" marker, then quits.</item>
/// </list>
/// A relative path is taken from the app's own data folder.
/// </summary>
public static class SkiaVerification
{
	/// <summary>Starts whatever the environment asks for. <paramref name="quit"/> ends the app after a tour.</summary>
	public static void Run(SkiaMauiApplication app, Action quit)
	{
		SkiaDiagnostics.UnhandledException += (_, e) => Console.Error.WriteLine($"[skia] {e.ExceptionObject}");
		var dispatcher = Dispatcher.GetForCurrentThread()!;
		if (Environment.GetEnvironmentVariable("SKIA_TOUR") is { Length: > 0 } tour)
		{
			Tour(app, Resolve(tour), dispatcher, quit);
			return;
		}
		if (Environment.GetEnvironmentVariable("SKIA_PAGE") is { Length: > 0 } page)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		if (Environment.GetEnvironmentVariable("SKIA_SNAPSHOT") is not { Length: > 0 } path)
			return;
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2.5), () =>
		{
			if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is not SkiaRoot root)
				return;
			var file = Resolve(path);
			Save(root, file);
			Console.WriteLine($"Snapshot written to {file}");
		});
	}

	static string Resolve(string path)
		=> Path.IsPathRooted(path) ? path : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), path);

	static void Save(SkiaRoot root, string file)
	{
		if (Path.GetDirectoryName(file) is { Length: > 0 } folder)
			Directory.CreateDirectory(folder);
		using var image = root.Snapshot();
		using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90);
		File.WriteAllBytes(file, data.ToArray());
	}

	static void Tour(SkiaMauiApplication app, string folder, IDispatcher dispatcher, Action quit)
	{
		Directory.CreateDirectory(folder);
		var titles = MainShell.Tabs.SelectMany(t => t.Items).Select(i => i.Title).Distinct().ToList();
		var index = 0;
		void Next()
		{
			if (index >= titles.Count || MainShell.Current is not { } shell)
			{
				Console.Error.WriteLine($"[tour] done: {titles.Count} pages");
				quit();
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
				if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is SkiaRoot root)
					Save(root, file);
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}
}
