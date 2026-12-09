using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web;

namespace MauiApkRunner;

/// <summary>Runs the app on Platform.Maui.Web: CreateMauiApp() is the app's own MauiProgram, retargeted to the browser.</summary>
sealed class PackageMauiApplication(MethodInfo createMauiApp) : WebMauiApplication
{
	protected override string? HostElementSelector => "#app";

	protected override MauiApp CreateMauiApp() => (MauiApp)createMauiApp.Invoke(null, null)!;
}

public static partial class Program
{
	public static void Main()
	{
		MauiShim.HideSingleItemFlyout();
		RunnerHost.Log("HTML renderer (Platform.Maui.Web) ready");
	}

	/// <summary>Called by main.js with the .apk or .ipa.</summary>
	[JSExport]
	public static Task<string> RunApk(byte[] package) =>
		RunnerHost.RunAsync(package, typeof(MauiShim), createMauiApp => new PackageMauiApplication(createMauiApp).RunAsync());
}
