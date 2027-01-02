using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Platform.Web;

namespace Microsoft.Maui.Platform.Web.WebOS.Interop;

/// <summary>[JSImport] bindings for wwwroot/maui-web-webos.js.</summary>
internal static partial class WebOSJs
{
	public const string Module = "maui-web-webos";

	/// <summary>Imports the module once (the library initializer has already started the remote).</summary>
	public static Task EnsureLoadedAsync()
		=> WebAssets.ImportModuleAsync(Module, MauiWebAssets.MauiWebWebosJs);

	[JSImport("setKeyListener", Module)]
	public static partial void SetKeyListener([JSMarshalAs<JSType.Function<JSType.String, JSType.Boolean>>] Func<string, bool> listener);

	[JSImport("setFocusRing", Module)]
	public static partial void SetFocusRing(string color, double width);

	[JSImport("exit", Module)]
	public static partial void Exit();

	[JSImport("isWebOS", Module)]
	public static partial bool IsWebOS();
}
