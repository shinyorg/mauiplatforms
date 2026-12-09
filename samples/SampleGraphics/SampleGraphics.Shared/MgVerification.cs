using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Platform.MauiGraphics;

namespace SampleGraphics;

/// <summary>
/// The verification hooks the heads (web, iOS, Android) share, driven by environment variables:
/// <list type="bullet">
/// <item>MG_SNAPSHOT=/path/to.png: the first window, as Mg drew it, to a PNG once it has settled.</item>
/// <item>MG_PAGE="Page title": opens that gallery page at launch.</item>
/// <item>MG_TOUR=/path/to/folder: opens every gallery page in turn, writes each to a PNG there and logs backend errors
/// after a "[tour] page" marker, then quits.</item>
/// </list>
/// A relative path is taken from the app's own data folder.
/// </summary>
public static class MgVerification
{
	/// <summary>Starts whatever the environment asks for. <paramref name="quit"/> ends the app after a tour.</summary>
	public static void Run(MgMauiApplication app, Action quit)
	{
		MgDiagnostics.UnhandledException += (_, e) => Console.Error.WriteLine($"[mg] {e.ExceptionObject}");
		var dispatcher = Dispatcher.GetForCurrentThread()!;
		if (Environment.GetEnvironmentVariable("MG_TOUR") is { Length: > 0 } tour)
		{
			Tour(app, Resolve(tour), dispatcher, quit);
			return;
		}
		if (Environment.GetEnvironmentVariable("MG_PAGE") is { Length: > 0 } page)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		if (Environment.GetEnvironmentVariable("MG_SNAPSHOT") is not { Length: > 0 } path)
			return;
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2.5), () =>
		{
			if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is not MgRoot root)
				return;
			var file = Resolve(path);
			Save(root, file);
			Console.WriteLine($"Snapshot written to {file}");
		});
	}

	static string Resolve(string path)
		=> Path.IsPathRooted(path) ? path : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), path);

	static void Save(MgRoot root, string file)
	{
		if (Path.GetDirectoryName(file) is { Length: > 0 } folder)
			Directory.CreateDirectory(folder);
		if (root.Snapshot() is { } bitmap)
			File.WriteAllBytes(file, bitmap.EncodePng());
	}

	static void Tour(MgMauiApplication app, string folder, IDispatcher dispatcher, Action quit)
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
				if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is MgRoot root)
					Save(root, file);
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}
}
