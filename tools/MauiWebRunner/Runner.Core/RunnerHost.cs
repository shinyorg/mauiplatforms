using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using MauiApkRunner.Apk;

namespace MauiApkRunner;

/// <summary>The run flow both renderers share: read the package, serve its files, retarget and load the app, start it.</summary>
public static class RunnerHost
{
	static bool _started;

	/// <param name="package">The .apk or .ipa, as dropped or picked.</param>
	/// <param name="shim">The renderer's shim class (see <see cref="AppLoader"/>).</param>
	/// <param name="start">Starts MAUI with the app's CreateMauiApp(); completes once the first window is up.</param>
	/// <returns>"ok", or why the app didn't start.</returns>
	public static async Task<string> RunAsync(byte[] package, Type shim, Func<MethodInfo, Task> start)
	{
		if (_started)
			return "An app has already run in this page: the page reloads to run another.";
		_started = true;

		try
		{
			var clock = Stopwatch.StartNew();
			var app = AppPackage.Read(package);
			Log($"{app.Kind} read in {clock.ElapsedMilliseconds} ms: {app.Assemblies.Count} assemblies from {app.AssemblySource}, {app.WebFiles.Count} assets and images");

			// Assets and images are served by the service worker under the names the app asks for.
			foreach (var (path, bytes) in app.WebFiles)
				await Interop.PutAsset(path, bytes);
			Log($"Published: {string.Join(", ", app.WebFiles.Keys.Order())}");

			var loader = new AppLoader(app, shim, Log);
			loader.Load();
			Log($"App loaded in {clock.ElapsedMilliseconds} ms; starting MAUI");

			Interop.ShowApp();
			await start(loader.CreateMauiApp!);
			Log($"First window up after {clock.ElapsedMilliseconds} ms");
			return "ok";
		}
		catch (Exception ex)
		{
			var error = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
			Log($"Failed: {error}");
			return error.Message;
		}
	}

	public static void Log(string message)
	{
		Console.WriteLine($"[runner] {message}");
		Interop.Log(message);
	}
}

static partial class Interop
{
	const string Module = "runner";

	[JSImport("putAsset", Module)]
	public static partial Task PutAsset(string path, byte[] bytes);

	[JSImport("log", Module)]
	public static partial void Log(string message);

	[JSImport("showApp", Module)]
	public static partial void ShowApp();
}
