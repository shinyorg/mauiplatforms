using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Android;

using SampleGallery;

namespace SampleGraphics.Android;

/// <summary>
/// The gallery on Android. The verification hooks (<see cref="MgVerification"/>) take their settings as intent
/// extras, e.g. <c>adb shell am start -n org.shiny.mauigraphics.sample/samplegraphics.MainActivity -e MG_SNAPSHOT shot.png</c>;
/// relative paths are in the app's files folder (<c>adb exec-out run-as org.shiny.mauigraphics.sample cat files/shot.png</c>).
/// </summary>
[Activity(Label = "MAUI Graphics", MainLauncher = true, Exported = true, Name = "samplegraphics.MainActivity",
	Theme = "@style/Maui.SplashTheme", ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : MgActivity
{
	static readonly string[] HookNames = ["MG_SNAPSHOT", "MG_PAGE", "MG_TOUR", "MG_START_PAGE", "MG_A11Y_DUMP", "MG_AUTH"];

	// The renderer's debug switches (see MgRenderDebug and MgFrameStats), read once when the backend starts.
	static readonly string[] RenderSwitches = ["MG_FRAME_STATS", "MG_DAMAGE", "MG_DEBUG_DAMAGE", "MG_RENDER_NODES", "MG_PICTURE_CACHE"];

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		foreach (var name in HookNames.Concat(RenderSwitches).Where(n => Intent?.GetStringExtra(n) is { Length: > 0 }))
			System.Environment.SetEnvironmentVariable(name, Intent!.GetStringExtra(name));
		// The frame stats print to stderr, which Android drops: send them to logcat with the rest (tag DOTNET).
		if (System.Environment.GetEnvironmentVariable("MG_FRAME_STATS") is { Length: > 0 })
			System.Console.SetError(System.Console.Out);
		base.OnCreate(savedInstanceState);
	}

	protected override void OnMauiStarted() => MgVerification.Run(MgApplication!, () => FinishAndRemoveTask());

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppMgAndroid(_ => new App())
			.ConfigureSampleGraphics();
		return builder.Build();
	}
}

/// <summary>
/// Receives WebAuthenticator's callback (mggallery://callback, MG_AUTH in GalleryAuth) and hands it to .NET MAUI's
/// sign-in, as in any MAUI app.
/// </summary>
[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "mggallery")]
public class WebAuthenticationCallbackActivity : Microsoft.Maui.Authentication.WebAuthenticatorCallbackActivity
{
}
