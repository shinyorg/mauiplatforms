using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Platform.Web;

namespace SampleLibrary;

// Compiled for net11.0-browser only. MauiWebAssets is generated from wwwroot/: GreetingJs is the .js that greeting.ts
// compiles to, at _content/SampleLibrary/greeting.js.
public static partial class Greeter
{
	const string Module = "sample-greeting";

	private static async partial Task<string> PlatformGreetAsync(string name)
	{
		await WebAssets.ImportModuleAsync(Module, MauiWebAssets.GreetingJs);
		return Greet(name);
	}

	[JSImport("greet", Module)]
	private static partial string Greet(string name);
}
