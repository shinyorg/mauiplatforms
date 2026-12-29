// Compiled into each drawn backend's Windows host as an internal type, and into the Skia Windows tests.
using System.Text;
using System.Text.Json;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>A message a page posted through <c>window.chrome.webview.postMessage</c>, as the bridge sends them.</summary>
readonly record struct WindowsWebMessage(string Kind, string? Id, string? Message, string? Body, string? Value, string? Error);

/// <summary>
/// The platform-neutral half of the WebView2 views: .NET MAUI's window.HybridWebView bridge over WebView2's web
/// messages, the scripts that wrap evaluation, decoding WebView2's JSON results and where app files are served from.
/// </summary>
static class WindowsWebBridge
{
	/// <summary>The virtual host HybridWebView pages are served from, as .NET MAUI's own Windows HybridWebView does.</summary>
	public const string HybridHost = "0.0.0.1";

	/// <summary>The virtual host WebView's app package files (and HTML strings' relative resources) are served from.</summary>
	public const string AppFilesHost = "appfiles.maui.example";

	/// <summary>
	/// The host object the bridge talks to, then the bridge itself (the API and message formats of .NET MAUI's own
	/// HybridWebView.js, so pages written for the native platforms run unchanged), posting to WebView2's web messages.
	/// </summary>
	public const string HybridBridgeScript = """
		(() => {
		    const post = m => window.chrome.webview.postMessage(m);
		    const host = {
		        onMessage: message => post({ kind: 'message', message }),
		        onInvoke: (id, body) => post({ kind: 'invoke', id, body }),
		        pending: new Map(),
		        nextId: 1,
		    };
		    window.__mauiHybridHost = host;
		    window.__mauiHybridResolve = (id, json) => {
		        const resolve = host.pending.get(id);
		        if (resolve) { host.pending.delete(id); resolve(json); }
		    };

		    async function invokeDotNet(methodName, paramValues) {
		        const body = { MethodName: methodName };
		        if (paramValues !== undefined) {
		            if (!Array.isArray(paramValues)) paramValues = [paramValues];
		            if (paramValues.length > 0) body.ParamValues = paramValues.map(v => JSON.stringify(v));
		        }
		        const id = String(host.nextId++);
		        const json = await new Promise(resolve => {
		            host.pending.set(id, resolve);
		            host.onInvoke(id, JSON.stringify(body));
		        });
		        const response = JSON.parse(json);
		        if (!response) return null;
		        if (response.IsError) {
		            const error = new Error(response.ErrorMessage || 'Unknown error occurred in .NET method');
		            if (response.ErrorType) error.dotNetErrorType = response.ErrorType;
		            if (response.ErrorStackTrace) error.dotNetStackTrace = response.ErrorStackTrace;
		            throw error;
		        }
		        return response.IsJson ? JSON.parse(response.Result) : response.Result;
		    }

		    window.HybridWebView = {
		        SendRawMessage: message => host.onMessage(String(message)),
		        InvokeDotNet: invokeDotNet,
		    };
		})();
		""";

	/// <summary>A JavaScript string literal for <paramref name="value"/>.</summary>
	public static string Literal(string value) => "\"" + JsonEncodedText.Encode(value) + "\"";

	/// <summary>WebView's EvaluateJavaScriptAsync: the value as text (strings as they are, other values as JSON), or null.</summary>
	public static string WebViewEvaluateScript(string script)
		=> "(() => { const v = eval(" + Literal(script) + "); return v === undefined || v === null ? null : (typeof v === 'string' ? v : JSON.stringify(v)); })()";

	/// <summary>HybridWebView's EvaluateJavaScriptAsync: the value as JSON, or null when it throws or has none.</summary>
	public static string HybridEvaluateScript(string script)
		=> "(() => { try { const v = eval(" + Literal(script) + "); return v === undefined ? null : JSON.stringify(v); } catch { return null; } })()";

	/// <summary>
	/// HybridWebView's InvokeJavaScriptAsync: calls the page's function with the JSON array of arguments and posts its
	/// (awaited) result back as a "result" message with <paramref name="id"/>. WebView2's ExecuteScript doesn't wait
	/// for promises, so the answer comes as a web message.
	/// </summary>
	public static string InvokeScript(string id, string methodName, string argumentsJson)
		=> "(async () => { try {"
			+ "const fn = eval(" + Literal(methodName) + ");"
			+ "if (typeof fn !== 'function') throw new Error(" + Literal(methodName + " is not a function in the HybridWebView page.") + ");"
			+ "const result = await fn.apply(window, " + argumentsJson + ");"
			+ "window.chrome.webview.postMessage({ kind: 'result', id: " + Literal(id) + ", value: result === undefined ? null : JSON.stringify(result) });"
			+ "} catch (e) { window.chrome.webview.postMessage({ kind: 'result', id: " + Literal(id) + ", error: String(e && e.message || e) }); } })(); null";

	/// <summary>Answers a page's InvokeDotNet call.</summary>
	public static string ResolveScript(string id, string json) => "window.__mauiHybridResolve(" + Literal(id) + ", " + Literal(json) + ")";

	/// <summary>Delivers a raw message to the page, as .NET MAUI's HybridWebView does.</summary>
	public static string RawMessageScript(string message)
		=> "window.dispatchEvent(new CustomEvent('HybridWebViewMessageReceived', { detail: { message: " + Literal(message) + " } }))";

	/// <summary>
	/// ExecuteScript's result (the script's value as JSON) as the string it holds: a JSON string decoded, null for JSON
	/// null, anything else as its JSON text.
	/// </summary>
	public static string? DecodeScriptResult(string? json)
	{
		if (string.IsNullOrEmpty(json))
			return null;
		try
		{
			using var document = JsonDocument.Parse(json);
			var root = document.RootElement;
			return root.ValueKind switch
			{
				JsonValueKind.Null or JsonValueKind.Undefined => null,
				JsonValueKind.String => root.GetString(),
				_ => root.GetRawText(),
			};
		}
		catch (JsonException)
		{
			return null;
		}
	}

	/// <summary>A web message the bridge posted (WebMessageAsJson), or null for anything else.</summary>
	public static WindowsWebMessage? ParseMessage(string? json)
	{
		if (string.IsNullOrEmpty(json))
			return null;
		try
		{
			using var document = JsonDocument.Parse(json);
			var root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String)
				return null;
			return new WindowsWebMessage(kind.GetString()!, Text(root, "id"), Text(root, "message"), Text(root, "body"), Text(root, "value"), Text(root, "error"));
		}
		catch (JsonException)
		{
			return null;
		}
	}

	static string? Text(JsonElement element, string name)
		=> element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	/// <summary>
	/// Where a HybridWebView page is served from: its first folder ("hybrid" of "hybrid/index.html") under the app's
	/// directory, mapped to <see cref="HybridHost"/>, and the page's URL there.
	/// </summary>
	public static (string Folder, string Url) HybridPage(string appDirectory, string pageUrl)
	{
		var parts = pageUrl.Replace('\\', '/').TrimStart('/').Split('/', 2);
		if (parts.Length == 1)
			return (appDirectory, "https://" + HybridHost + "/" + parts[0]);
		return (Path.Combine(appDirectory, parts[0]), "https://" + HybridHost + "/" + parts[1]);
	}

	/// <summary>
	/// The URL WebView loads for <paramref name="url"/>: a path to a file the app ships ("web/index.html", a MauiAsset
	/// next to the executable) is served from <see cref="AppFilesHost"/>, as .NET MAUI's WebView loads app package
	/// files; anything else (a web address, a missing file) is used as it is.
	/// </summary>
	public static string ResolveUrl(string url, Func<string, bool> appFileExists)
	{
		var hasScheme = Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile;
		if (hasScheme || !appFileExists(url.TrimStart('/')))
			return url;
		return "https://" + AppFilesHost + "/" + EscapePath(url.Replace('\\', '/').TrimStart('/'));
	}

	static string EscapePath(string path)
	{
		var segments = path.Split('/');
		var builder = new StringBuilder();
		for (var i = 0; i < segments.Length; i++)
		{
			if (i > 0)
				builder.Append('/');
			builder.Append(Uri.EscapeDataString(segments[i]));
		}
		return builder.ToString();
	}

	/// <summary>
	/// HTML for NavigateToString with relative resources resolving against <paramref name="baseUrl"/>, or the app's
	/// files when there is none, as in .NET MAUI: a base with a scheme is used as it is, any other path is a folder of
	/// the app's files. WebView2 has no base URL for strings, so a &lt;base&gt; element goes first in the document.
	/// </summary>
	public static string HtmlWithBase(string html, string? baseUrl)
	{
		var href = BaseHref(baseUrl);
		var tag = "<base href=\"" + System.Net.WebUtility.HtmlEncode(href) + "\">";
		var head = html.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
		if (head >= 0)
		{
			var close = html.IndexOf('>', head);
			if (close > 0)
				return html.Insert(close + 1, tag);
		}
		return tag + html;
	}

	static string BaseHref(string? baseUrl)
	{
		if (string.IsNullOrEmpty(baseUrl))
			return "https://" + AppFilesHost + "/";
		if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var absolute) && !absolute.IsFile)
			return baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
		var path = baseUrl.Replace('\\', '/').Trim('/');
		return path.Length == 0 ? "https://" + AppFilesHost + "/" : "https://" + AppFilesHost + "/" + EscapePath(path) + "/";
	}
}
