using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;

namespace MauiApkRunner;

/// <summary>Runs the app on Platform.Maui.Impeller (browser host): CreateMauiApp() is the app's own MauiProgram, retargeted to the browser.</summary>
sealed class PackageMauiApplication(MethodInfo createMauiApp) : WebImpellerApplication
{
	protected override string? HostElementSelector => "#app";

	protected override MauiApp CreateMauiApp() => (MauiApp)createMauiApp.Invoke(null, null)!;
}

public static partial class Program
{
	public static void Main() => RunnerHost.Log("Impeller renderer (Platform.Maui.Impeller) ready");

	/// <summary>Called by main.js with the .apk or .ipa.</summary>
	[JSExport]
	public static Task<string> RunApk(byte[] package) =>
		RunnerHost.RunAsync(package, typeof(MauiShim), createMauiApp => new PackageMauiApplication(createMauiApp).RunAsync());
}
