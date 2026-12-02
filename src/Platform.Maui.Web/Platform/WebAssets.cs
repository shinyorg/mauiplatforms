using System.Runtime.InteropServices.JavaScript;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Loads the JavaScript modules that libraries ship as static web assets (everything under a library's wwwroot/ is
/// served at <c>_content/{PackageId}/</c>). Each library gets a generated <c>MauiWebAssets</c> class with those
/// paths, so a library's interop class needs only:
/// <code>
/// public static Task EnsureLoadedAsync() => WebAssets.ImportModuleAsync(Module, MauiWebAssets.MyLibraryJs);
/// </code>
/// </summary>
public static class WebAssets
{
	// WebAssembly runs .NET on the browser's one thread, so no locking.
	static readonly Dictionary<string, Task<JSObject>> Modules = new(StringComparer.Ordinal);

	/// <summary>
	/// Imports <paramref name="path"/> as the <c>[JSImport]</c> module <paramref name="moduleName"/>, once: later calls
	/// for the same module return the first call's task, so concurrent callers share one import.
	/// </summary>
	/// <param name="moduleName">The name the library's <c>[JSImport]</c> attributes use.</param>
	/// <param name="path">The module's path relative to the app's base URI, such as <c>_content/My.Library/my-library.js</c>.</param>
	public static Task<JSObject> ImportModuleAsync(string moduleName, string path)
	{
		if (!Modules.TryGetValue(moduleName, out var import))
		{
			import = JSHost.ImportAsync(moduleName, Resolve(path));
			Modules[moduleName] = import;
		}
		return import;
	}

	/// <summary>Whether <paramref name="moduleName"/> has been imported successfully.</summary>
	public static bool IsModuleLoaded(string moduleName)
		=> Modules.TryGetValue(moduleName, out var import) && import.IsCompletedSuccessfully;

	/// <summary>Resolves <paramref name="path"/> against the document's base URI, so the app also works below a site's root.</summary>
	public static string Resolve(string path)
		=> new Uri(new Uri(WebMauiApplication.BaseUri), path).ToString();
}
