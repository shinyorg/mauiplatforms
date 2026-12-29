using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Android;

using SampleGallery;

namespace SampleSkia.Android;

/// <summary>
/// The gallery on Android. The verification hooks (<see cref="SkiaVerification"/>) take their settings as intent
/// extras, e.g. <c>adb shell am start -n org.shiny.skia.sample/sampleskia.MainActivity -e SKIA_SNAPSHOT shot.png</c>;
/// relative paths are in the app's files folder (<c>adb exec-out run-as org.shiny.skia.sample cat files/shot.png</c>).
/// </summary>
[Activity(Label = "MAUI Skia", MainLauncher = true, Exported = true, Name = "sampleskia.MainActivity",
	Theme = "@style/Maui.SplashTheme", ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : SkiaActivity
{
	static readonly string[] HookNames = ["SKIA_SNAPSHOT", "SKIA_PAGE", "SKIA_TOUR", "SKIA_START_PAGE", "SKIA_A11Y_DUMP", "SKIA_AUTH", "SKIA_WINDOWS"];

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		foreach (var name in HookNames.Where(n => Intent?.GetStringExtra(n) is { Length: > 0 }))
			System.Environment.SetEnvironmentVariable(name, Intent!.GetStringExtra(name));
		base.OnCreate(savedInstanceState);
	}

	protected override void OnMauiStarted() => SkiaVerification.Run(SkiaApplication!, () => FinishAndRemoveTask());

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppSkiaAndroid(_ => new App())
			.ConfigureSampleSkia();
		return builder.Build();
	}
}

/// <summary>
/// Receives WebAuthenticator's callback (skiagallery://callback, SKIA_AUTH in GalleryAuth) and hands it to .NET
/// MAUI's sign-in, as in any MAUI app.
/// </summary>
[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "skiagallery")]
public class WebAuthenticationCallbackActivity : Microsoft.Maui.Authentication.WebAuthenticatorCallbackActivity
{
}
