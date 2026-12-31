using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Microsoft.Maui.Platform.MauiGraphics.Web.Interop;

/// <summary>[JSImport] bindings for wwwroot/maui-mg-web.js.</summary>
[SupportedOSPlatform("browser")]
internal static partial class MgWebJs
{
	public const string Module = "maui-mg-web";

	/// <summary>Where the static web assets SDK serves this package's wwwroot.</summary>
	public const string ContentPath = "./_content/Platform.Maui.Graphics.Web/";

	// Versioned by content (WebModuleVersion), so a cached module from an earlier build is never used with this one.
	public const string ModulePath = ContentPath + "maui-mg-web.js" + WebModuleVersion.Query;

	[JSImport("init", Module)]
	public static partial Task<bool> Init(string? hostSelector, JSObject dotnetApi);

	[JSImport("isApplePlatform", Module)]
	public static partial bool IsApplePlatform();

	[JSImport("resetCanvas", Module)]
	public static partial void ResetCanvas();

	[JSImport("size", Module)]
	public static partial JSObject GetSize();

	[JSImport("requestFrame", Module)]
	public static partial void RequestFrame();

	[JSImport("setTitle", Module)]
	public static partial void SetTitle(string? title);

	[JSImport("setFullScreen", Module)]
	public static partial void SetFullScreen(bool on);

	[JSImport("setCursor", Module)]
	public static partial void SetCursor(string cursor);

	[JSImport("log", Module)]
	public static partial void Log(string message);

	[JSImport("hideSplashScreen", Module)]
	public static partial void HideSplashScreen();

	[JSImport("showTextInput", Module)]
	public static partial void ShowTextInput(double x, double y, double height, int inputMode, bool multiline, int contentKind, int returnType, string capitalize, bool suggest, string before);

	[JSImport("hideTextInput", Module)]
	public static partial void HideTextInput();

	[JSImport("writeClipboard", Module)]
	public static partial void WriteClipboard(string text);

	[JSImport("readClipboard", Module)]
	public static partial Task<string?> ReadClipboard();

	[JSImport("fetchBytes", Module)]
	[return: JSMarshalAs<JSType.Promise<JSType.Any>>]
	public static partial Task<object?> FetchBytes(string url);

	[JSImport("rasterizeText", Module)]
	public static partial JSObject RasterizeText(string text, double px, int weight, bool italic, string color);

	[JSImport("createFrame", Module)]
	public static partial int CreateFrame(bool hybrid);

	[JSImport("placeFrame", Module)]
	public static partial void PlaceFrame(int id, double x, double y, double width, double height, bool visible, double clipX, double clipY, double clipWidth, double clipHeight);

	[JSImport("removeFrame", Module)]
	public static partial void RemoveFrame(int id);

	[JSImport("frameLoadUrl", Module)]
	public static partial void FrameLoadUrl(int id, string url);

	[JSImport("frameLoadHtml", Module)]
	public static partial void FrameLoadHtml(int id, string html, string? baseUrl);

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

	/// <summary>Replaces the ARIA mirror of the scene (a JSON array of nodes, see WebSemantics).</summary>
	[JSImport("updateSemantics", Module)]
	public static partial void UpdateSemantics(string json);

	/// <summary>Speaks <paramref name="text"/> through the mirror's aria-live region (assertive interrupts).</summary>
	[JSImport("announceSemantics", Module)]
	public static partial void AnnounceSemantics(string text, bool assertive);

	/// <summary>Moves DOM focus (so the screen reader's cursor) to the mirror element of item <paramref name="id"/>.</summary>
	[JSImport("focusSemantics", Module)]
	public static partial bool FocusSemantics(string id);

	/// <summary>Plays a frame's Canvas 2D commands (<see cref="WebCanvas2D"/>) onto the page's canvas.</summary>
	[JSImport("drawFrame", Module)]
	public static partial void DrawFrame([JSMarshalAs<JSType.MemoryView>] Span<float> commands, int width, int height);

	/// <summary>Plays Canvas 2D commands into an offscreen canvas and returns its pixels (RGBA, not premultiplied).</summary>
	[JSImport("rasterizeFrame", Module)]
	public static partial byte[] RasterizeFrame([JSMarshalAs<JSType.MemoryView>] Span<float> commands, int width, int height);

	/// <summary>Decodes an encoded image with the browser: { width, height, data } (RGBA, not premultiplied), or null.</summary>
	[JSImport("decodeImage", Module)]
	public static partial Task<JSObject?> DecodeImage(byte[] data);

	/// <summary>An image's pixels (RGBA, not premultiplied) for the 2D context to draw by id.</summary>
	[JSImport("defineImage", Module)]
	public static partial void DefineImage(int id, int width, int height, byte[] pixels);

	[JSImport("setTimer", Module)]
	public static partial int SetTimer([JSMarshalAs<JSType.Function>] Action callback, int delay);

	[JSImport("clearTimer", Module)]
	public static partial void ClearTimer(int id);

	/// <summary>Starts browser history tracking: <paramref name="onBack"/> gets how many steps browser Back took.</summary>
	[JSImport("historyInit", Module)]
	public static partial void HistoryInit([JSMarshalAs<JSType.Function<JSType.Number>>] Action<int> onBack);

	/// <summary>How many steps Back can take inside the app now.</summary>
	[JSImport("historySync", Module)]
	public static partial void HistorySync(int depth);

	/// <summary>Resolves with the length of dropped file <paramref name="id"/> once the page has read its bytes.</summary>
	[JSImport("readDroppedFile", Module)]
	public static partial Task<int> ReadDroppedFile(int id);

	/// <summary>Copies the bytes <see cref="ReadDroppedFile"/> read into <paramref name="view"/>.</summary>
	[JSImport("copyDroppedFile", Module)]
	public static partial void CopyDroppedFile(int id, [JSMarshalAs<JSType.MemoryView>] Span<byte> view);
}

/// <summary>Callbacks from wwwroot/maui-mg-web.js into the running app.</summary>
[SupportedOSPlatform("browser")]
public static partial class MgWebExports
{
	static WebMgWindowHost? Host => WebMgApplication.CurrentHost;

	[JSExport]
	public static void OnFrame() => Guard("frame", () => Host?.RenderFrame());

	[JSExport]
	public static void OnResize(double width, double height, double ratio) => Guard("resize", () => Host?.OnResized(width, height, ratio));

	/// <summary>kind: 0 pressed, 1 moved, 2 released, 3 canceled, 4 left the canvas.</summary>
	[JSExport]
	public static bool OnPointer(int kind, int id, double x, double y, int device, int buttons, int modifiers)
		=> Guard("pointer", () => Host?.OnPointer(kind, id, x, y, device, buttons, modifiers) ?? false);

	[JSExport]
	public static bool OnWheel(double x, double y, double deltaX, double deltaY, int modifiers, bool precise)
		=> Guard("wheel", () => Host?.OnWheel(x, y, deltaX, deltaY, (MgKeyModifiers)modifiers, precise) ?? false);

	[JSExport]
	public static bool OnKey(bool down, string key, string code, int modifiers, bool repeat)
		=> Guard("key", () => Host?.OnKey(down, key, code.Length == 0 ? null : code, (MgKeyModifiers)modifiers, repeat) ?? false);

	[JSExport]
	public static void OnText(string text) => Guard("text input", () => Host?.Root?.OnTextInput(text));

	[JSExport]
	public static void OnComposition(string text, int cursor) => Guard("composition", () => Host?.Root?.OnCompositionChanged(text, cursor));

	/// <summary>kind: a <see cref="MgTextContentKind"/>.</summary>
	[JSExport]
	public static void OnAutofill(int kind, string text) => Guard("autofill", () => Host?.Root?.OnAutofill((MgTextContentKind)kind, text));

	/// <summary>How much of the canvas's bottom the on-screen keyboard covers, in CSS pixels (0 when it's down).</summary>
	[JSExport]
	public static void OnKeyboard(double overlap) => Guard("keyboard", () => Host?.OnKeyboardOverlap(overlap));

	[JSExport]
	public static void OnFocus(bool focused) => Guard("focus", () => Host?.OnWindowFocus(focused));

	[JSExport]
	public static void OnFrameLoaded(int id, string url) => Guard("frame loaded", () => WebFrames.Loaded(id, url));

	[JSExport]
	public static void OnHybridMessage(int id, string message) => Guard("HybridWebView message", () => WebFrames.HybridMessage(id, message));

	[JSExport]
	public static void OnHybridInvoke(int id, string requestId, string body) => Guard("HybridWebView invoke", () => WebFrames.HybridInvoke(id, requestId, body));

	[JSExport]
	public static void OnTheme(bool dark) => Guard("theme", () => WebMgApplication.Current?.OnSystemTheme(dark));

	[JSExport]
	public static void OnFullScreen(bool fullScreen) => Guard("fullscreen", () => Host?.OnFullScreen(fullScreen));

	/// <summary>
	/// The browser's accessibility preferences (prefers-reduced-motion, prefers-contrast: more or forced-colors,
	/// prefers-reduced-transparency, and the root font size over 16px as the text scale), at start and on each change.
	/// </summary>
	[JSExport]
	public static void OnAccessibilityPreferences(bool reduceMotion, bool increaseContrast, bool reduceTransparency, double textScale)
		=> Guard("accessibility preferences", () => MgAccessibilitySettings.Update(reduceMotion: reduceMotion, increaseContrast: increaseContrast, reduceTransparency: reduceTransparency, textScale: textScale));

	[JSExport]
	public static void OnVisibility(bool visible) => Guard("visibility", () => WebMgApplication.Current?.OnVisibility(visible));

	/// <summary>A screen reader activated an item of the ARIA mirror at (x, y), in canvas CSS pixels.</summary>
	[JSExport]
	public static void OnSemanticActivate(double x, double y) => Guard("accessibility", () => Host?.ActivateSemantic(x, y));

	/// <summary>A screen reader asked an item of the ARIA mirror for "focus", "increment" or "decrement". True when done.</summary>
	[JSExport]
	public static bool OnSemanticAction(string id, string action) => Guard("accessibility", () => Host?.SemanticAction(id, action) ?? false);

	/// <summary>
	/// Something dragged from outside the page (files, text, a link) is over the canvas at (x, y), in canvas CSS pixels:
	/// the <see cref="Microsoft.Maui.Controls.DataPackageOperation"/> the view there accepts (0 none, 1 copy).
	/// </summary>
	[JSExport]
	public static int OnExternalDragOver(double x, double y) => Guard("drag over", () => (int)(Host?.OnExternalDragOver(x, y) ?? Microsoft.Maui.Controls.DataPackageOperation.None));

	/// <summary>The drag from outside the page left the canvas.</summary>
	[JSExport]
	public static void OnExternalDragLeave() => Guard("drag leave", () => Host?.OnExternalDragLeave());

	/// <summary>Dropped on the canvas at (x, y): <c>{ text, files: [{ id, name, type, size }] }</c>.</summary>
	[JSExport]
	public static void OnExternalDrop(double x, double y, string json) => Guard("drop", () => Host?.OnExternalDrop(x, y, json));

	static void Guard(string context, Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled(context, ex);
		}
	}

	static T Guard<T>(string context, Func<T> action)
	{
		try
		{
			return action();
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled(context, ex);
			return default!;
		}
	}
}
