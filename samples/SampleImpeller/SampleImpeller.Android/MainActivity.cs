using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Android;

using SampleGallery;

namespace SampleImpeller.Android;

/// <summary>
/// The MAUI Impeller gallery on Android. Verification hooks come as intent extras:
/// <list type="bullet">
/// <item>IMPELLER_PAGE="Page title": opens that gallery page at launch.</item>
/// <item>IMPELLER_SNAPSHOT=shot.png: the window as Impeller drew it off screen, in the app's files folder
/// (<c>adb exec-out run-as org.shiny.impeller.sample cat files/shot.png</c>).</item>
/// <item>IMPELLER_TOUR=tour: opens every gallery page in turn and writes each one's snapshot to that folder (in the
/// files folder), logging "[tour] page" markers, then quits.</item>
/// <item>IMPELLER_START_PAGE=conformance: the accessibility conformance fixture alone (see App).</item>
/// <item>IMPELLER_A11Y_DUMP=a11y.json: the window's accessibility tree, rewritten on each change, in the files folder
/// (<c>adb exec-out run-as org.shiny.impeller.sample cat files/a11y.json</c>), for comparing with
/// tests/a11y/conformance.expected.json.</item>
/// <item>IMPELLER_LAYER_AA=0: draws without the antialiasing layer (stair-stepped path edges), to compare.</item>
/// <item>IMPELLER_AUTH=https://provider/authorize: a WebAuthenticator sign-in (GalleryAuth.StartFromEnvironment).</item>
/// </list>
/// e.g. <c>adb shell am start -n org.shiny.impeller.sample/sampleimpeller.MainActivity -e IMPELLER_PAGE Controls</c>.
/// </summary>
[Activity(Label = "MAUI Impeller", MainLauncher = true, Exported = true, Name = "sampleimpeller.MainActivity",
	Theme = "@style/Maui.SplashTheme", ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : ImpellerActivity
{
	/// <summary>The hooks the shared app and the core read as environment variables (an intent extra can't set one).</summary>
	static readonly string[] EnvironmentHooks = ["IMPELLER_START_PAGE", "IMPELLER_A11Y_DUMP", "IMPELLER_LAYER_AA", "IMPELLER_AUTH"];

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		foreach (var name in EnvironmentHooks.Where(n => Intent?.GetStringExtra(n) is { Length: > 0 }))
		{
			var value = Intent!.GetStringExtra(name)!;
			var resolved = name == "IMPELLER_A11Y_DUMP" && !Path.IsPathRooted(value) ? Path.Combine(FilesDir!.AbsolutePath, value) : value;
			System.Environment.SetEnvironmentVariable(name, resolved);
		}
		base.OnCreate(savedInstanceState);
	}

	protected override void OnMauiStarted()
	{
		var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;
		if (Intent?.GetStringExtra("IMPELLER_TOUR") is { Length: > 0 } tour)
		{
			Tour(dispatcher, Path.Combine(FilesDir!.AbsolutePath, tour));
			return;
		}
		if (Intent?.GetStringExtra("IMPELLER_PAGE") is { Length: > 0 } page)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		if (Intent?.GetStringExtra("IMPELLER_SNAPSHOT") is { Length: > 0 } snapshot)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2.5), () => WriteSnapshot(snapshot));
	}

	void Tour(Microsoft.Maui.Dispatching.IDispatcher dispatcher, string folder)
	{
		Directory.CreateDirectory(folder);
		var titles = MainShell.Tabs.SelectMany(t => t.Items).Select(i => i.Title).Distinct().ToList();
		var index = 0;
		void Next()
		{
			if (index >= titles.Count || MainShell.Current is not { } shell)
			{
				Console.WriteLine($"[tour] done: {titles.Count} pages");
				FinishAndRemoveTask();
				return;
			}
			var title = titles[index];
			var file = Path.Combine(folder, $"{index:000}-{new string(title.Where(char.IsLetterOrDigit).ToArray())}.png");
			index++;
			Console.WriteLine($"[tour] {title}");
			try
			{
				shell.Navigate(title);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[tour] {title} failed to open: {ex}");
			}
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), () =>
			{
				WriteSnapshot(file);
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}

	void WriteSnapshot(string file)
	{
		var path = Path.IsPathRooted(file) ? file : Path.Combine(FilesDir!.AbsolutePath, file);
		var root = ImpellerApplication?.Windows.FirstOrDefault()?.Handler?.PlatformView as ImpellerRoot;
		var bitmap = root?.Snapshot();
		if (bitmap is null)
		{
			Console.WriteLine("[sample] Snapshot failed");
			return;
		}
		File.WriteAllBytes(path, bitmap.EncodePng());
		Console.WriteLine($"[sample] Snapshot written to {path}");
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppImpellerAndroid(_ => new App())
			.ConfigureSampleImpeller();
		return builder.Build();
	}
}

/// <summary>
/// Receives WebAuthenticator's callback (impellergallery://callback, IMPELLER_AUTH in GalleryAuth) and hands it to .NET MAUI's
/// sign-in, as in any MAUI app.
/// </summary>
[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "impellergallery")]
public class WebAuthenticationCallbackActivity : Microsoft.Maui.Authentication.WebAuthenticatorCallbackActivity
{
}
