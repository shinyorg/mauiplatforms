using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Microsoft.Maui.Platform.Impeller.Web.Interop;

/// <summary>[JSImport] bindings for wwwroot/maui-impeller-webviews.js, imported on first use (see <see cref="EnsureLoadedAsync"/>).</summary>
[SupportedOSPlatform("browser")]
internal static partial class ImpellerWebViewsJs
{
	public const string Module = "maui-impeller-webviews";

	static Task? s_loading;

	/// <summary>Imports the module (once) and connects its callbacks.</summary>
	public static Task EnsureLoadedAsync() => s_loading ??= LoadAsync();

	static async Task LoadAsync()
	{
		var baseUri = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsString("baseURI") ?? "/";
		await JSHost.ImportAsync(Module, new Uri(new Uri(baseUri), ImpellerWebJs.ContentPath + "maui-impeller-webviews.js" + WebModuleVersion.Query).ToString());
		await Init(JSHost.DotnetInstance);
	}

	[JSImport("init", Module)]
	private static partial Task Init(JSObject dotnetApi);

	[JSImport("adoptElement", Module)]
	public static partial int AdoptElement(JSObject element);

	[JSImport("createFrame", Module)]
	public static partial int CreateFrame();

	[JSImport("placeView", Module)]
	public static partial void PlaceView(int id, double x, double y, double width, double height, bool visible, double clipX, double clipY, double clipWidth, double clipHeight);

	[JSImport("removeView", Module)]
	public static partial void RemoveView(int id);

	[JSImport("frameLoadUrl", Module)]
	public static partial void FrameLoadUrl(int id, string url);

	[JSImport("frameLoadHtml", Module)]
	public static partial void FrameLoadHtml(int id, string html, string? baseUrl);

	/// <summary>action: 0 back, 1 forward, 2 reload.</summary>
	[JSImport("frameNavigate", Module)]
	public static partial void FrameNavigate(int id, int action);

	[JSImport("frameEval", Module)]
	public static partial string? FrameEval(int id, string script);

	[JSImport("hybridLoad", Module)]
	public static partial Task HybridLoad(int id, string pageUrl, string bridgeUrl);

	[JSImport("hybridInvokeResult", Module)]
	public static partial void HybridInvokeResult(int id, string requestId, string json);

	[JSImport("hybridSendRaw", Module)]
	public static partial void HybridSendRaw(int id, string message);

	[JSImport("hybridEvaluate", Module)]
	public static partial string? HybridEvaluate(int id, string script);

	[JSImport("hybridInvoke", Module)]
	public static partial Task<string?> HybridInvoke(int id, string methodName, string argsJson);
}

/// <summary>Callbacks from wwwroot/maui-impeller-webviews.js into the running app.</summary>
[SupportedOSPlatform("browser")]
public static partial class ImpellerWebViewsExports
{
	[JSExport]
	public static void OnFrameLoaded(int id, string url) => Guard("frame loaded", () => WebPlatformViews.Loaded(id, url));

	[JSExport]
	public static void OnHybridMessage(int id, string message) => Guard("HybridWebView message", () => WebPlatformViews.HybridMessage(id, message));

	[JSExport]
	public static void OnHybridInvoke(int id, string requestId, string body) => Guard("HybridWebView invoke", () => WebPlatformViews.HybridInvoke(id, requestId, body));

	static void Guard(string context, Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled(context, ex);
		}
	}
}
