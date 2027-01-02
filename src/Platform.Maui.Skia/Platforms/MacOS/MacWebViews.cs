using System.Text.Json;
using AppKit;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using WebKit;

namespace Microsoft.Maui.Platform.Skia.MacOS;

/// <summary>A top-left-origin view: native views over the canvas are placed in the scene's coordinates.</summary>
sealed class MacFlippedView : NSView
{
	public MacFlippedView(CGRect frame) : base(frame)
	{
	}

	public override bool IsFlipped => true;
}

/// <summary>
/// A WKWebView over the Skia canvas: the backend places it each frame where its node is, showing only the part its
/// clipping ancestors (scroll views) show, and hides it when it's covered or detached.
/// </summary>
abstract class MacWebViewBase : ISkiaNativeView, ISkiaNativeSnapshot
{
	readonly MacFlippedView _clip;

	protected MacWebViewBase(NSView overlay, WKWebViewConfiguration configuration)
	{
		_clip = new MacFlippedView(CGRect.Empty) { WantsLayer = true, Hidden = true };
		_clip.Layer!.MasksToBounds = true;
		WebView = new WKWebView(CGRect.Empty, configuration);
		_clip.AddSubview(WebView);
		overlay.AddSubview(_clip);
	}

	protected WKWebView WebView { get; }

	public (Rect Bounds, Rect Clip)? Placement { get; private set; }

	/// <summary>WKWebView's own snapshot of what it shows (WebKit draws it; the layer tree can't be captured).</summary>
	public Task<byte[]?> SnapshotPngAsync(double scale)
	{
		var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
		if (Placement is null)
		{
			result.SetResult(null);
			return result.Task;
		}
		WebView.TakeSnapshot(new WKSnapshotConfiguration(), (image, error) =>
		{
			var cgImage = image?.CGImage;
			if (cgImage is null)
			{
				result.TrySetResult(null);
				return;
			}
			using var rep = new NSBitmapImageRep(cgImage);
			result.TrySetResult(rep.RepresentationUsingTypeProperties(NSBitmapImageFileType.Png)?.ToArray());
		});
		return result.Task;
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		Placement = visible ? (bounds, clip) : null;
		_clip.Hidden = !visible;
		if (!visible)
			return;
		_clip.Frame = new CGRect(clip.X, clip.Y, clip.Width, clip.Height);
		WebView.Frame = new CGRect(bounds.X - clip.X, bounds.Y - clip.Y, bounds.Width, bounds.Height);
	}

	public virtual void Dispose()
	{
		WebView.StopLoading();
		WebView.RemoveFromSuperview();
		_clip.RemoveFromSuperview();
		WebView.Dispose();
		_clip.Dispose();
	}

	/// <summary>A JavaScript string literal for <paramref name="value"/>.</summary>
	protected static string Literal(string value) => "\"" + JsonEncodedText.Encode(value) + "\"";
}

/// <summary>MAUI's WebView: URLs and HTML in a WKWebView.</summary>
sealed class MacWebView : MacWebViewBase, ISkiaWebView
{
	readonly NavigationDelegate _navigation;

	public MacWebView(NSView overlay) : base(overlay, new WKWebViewConfiguration())
	{
		_navigation = new NavigationDelegate(this);
		WebView.NavigationDelegate = _navigation;
	}

	public event EventHandler<string?>? Navigated;

	public void LoadUrl(string url)
	{
		// A path to a file in the app package ("web/index.html", a MauiAsset), as .NET MAUI's WebView loads it from the
		// bundle on iOS and Mac Catalyst; the page can read the rest of the Resources folder (its CSS, scripts, images).
		if (AppPackageFile(url) is { } file)
		{
			WebView.LoadFileUrl(NSUrl.FromFilename(file), NSUrl.FromFilename(NSBundle.MainBundle.ResourcePath!));
			return;
		}
		var target = NSUrl.FromString(url);
		if (target is not null)
			WebView.LoadRequest(new NSUrlRequest(target));
	}

	/// <summary>The bundle file a relative URL names, or null for web addresses and files the bundle doesn't have.</summary>
	static string? AppPackageFile(string url)
	{
		var hasScheme = Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile;
		var resources = NSBundle.MainBundle.ResourcePath;
		if (hasScheme || resources is null)
			return null;
		var path = Path.Combine(resources, url.TrimStart('/'));
		return File.Exists(path) ? path : null;
	}

	/// <summary>
	/// Relative resources in the HTML resolve against <paramref name="baseUrl"/>, or the bundle's Resources when there
	/// is none, as in .NET MAUI: a base with a scheme is used as it is, an app package path is a folder in Resources
	/// and any other path a folder on disk.
	/// </summary>
	public void LoadHtml(string html, string? baseUrl)
		=> WebView.LoadHtmlString(html, HtmlBaseUrl(baseUrl));

	static NSUrl HtmlBaseUrl(string? baseUrl)
	{
		var resources = NSBundle.MainBundle.ResourcePath ?? NSBundle.MainBundle.BundlePath;
		if (string.IsNullOrEmpty(baseUrl))
			return new NSUrl(resources, true);
		var url = NSUrl.FromString(baseUrl);
		if (url is not null && !string.IsNullOrEmpty(url.Scheme))
			return url;
		var isPackagePath = !baseUrl.StartsWith('/') && !Uri.TryCreate(baseUrl, UriKind.Absolute, out _);
		return new NSUrl(isPackagePath ? Path.Combine(resources, baseUrl) : baseUrl, true);
	}

	public void GoBack() => WebView.GoBack();

	public void GoForward() => WebView.GoForward();

	public void Reload() => WebView.Reload();

	/// <summary>The script's value as text (strings as they are, other values as JSON), or null.</summary>
	public async Task<string?> EvaluateJavaScriptAsync(string script)
	{
		var wrapped = "(() => { const v = eval(" + Literal(script) + "); return v === undefined || v === null ? null : (typeof v === 'string' ? v : JSON.stringify(v)); })()";
		try
		{
			var result = await WebView.EvaluateJavaScriptAsync(wrapped);
			return result is NSString text ? text.ToString() : null;
		}
		catch (NSErrorException)
		{
			return null;
		}
	}

	public override void Dispose()
	{
		WebView.NavigationDelegate = null!;
		base.Dispose();
	}

	sealed class NavigationDelegate(MacWebView owner) : WKNavigationDelegate
	{
		public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
			=> owner.Navigated?.Invoke(owner, webView.Url?.AbsoluteString);
	}
}

/// <summary>
/// MAUI's HybridWebView: the app's page from the bundle's Resources folder, with .NET MAUI's window.HybridWebView
/// bridge injected before the page's own scripts run. The bridge is the one the Skia web host uses: it talks to a host
/// object, which here posts to a WebKit message handler.
/// </summary>
sealed class MacHybridWebView : MacWebViewBase, ISkiaHybridWebView
{
	const string MessageHandlerName = "mauiHybrid";

	// The host object the bridge talks to, then the bridge itself (the API and message formats of .NET MAUI's own
	// HybridWebView.js, so pages written for the native platforms run unchanged).
	const string BridgeScript = """
		(() => {
		    const post = m => window.webkit.messageHandlers.mauiHybrid.postMessage(m);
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

	readonly WKUserContentController _content;
	readonly MessageHandler _messages;
	readonly LoadDelegate _load = new();

	MacHybridWebView(NSView overlay, WKWebViewConfiguration configuration, WKUserContentController content, MessageHandler messages)
		: base(overlay, configuration)
	{
		_content = content;
		_messages = messages;
		_messages.Owner = this;
		WebView.NavigationDelegate = _load;
	}

	public static MacHybridWebView Create(NSView overlay)
	{
		var content = new WKUserContentController();
		var messages = new MessageHandler();
		content.AddScriptMessageHandler(messages, MessageHandlerName);
		content.AddUserScript(new WKUserScript(new NSString(BridgeScript), WKUserScriptInjectionTime.AtDocumentStart, isForMainFrameOnly: true));
		return new MacHybridWebView(overlay, new WKWebViewConfiguration { UserContentController = content }, content, messages);
	}

	public event EventHandler<string>? RawMessageReceived;

	public event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	/// <summary>Loads <paramref name="pageUrl"/> ("hybrid/index.html") from the bundle's Resources, with read access to its root folder.</summary>
	public Task LoadAsync(string pageUrl)
	{
		var resources = NSBundle.MainBundle.ResourcePath ?? throw new InvalidOperationException("The app bundle has no Resources folder.");
		var page = Path.Combine(resources, pageUrl);
		if (!File.Exists(page))
			throw new FileNotFoundException($"The HybridWebView page '{pageUrl}' isn't in the app bundle's Resources.", page);
		var root = Path.Combine(resources, pageUrl.Split('/', '\\')[0]);
		var loaded = _load.Begin();
		WebView.LoadFileUrl(NSUrl.FromFilename(page), NSUrl.FromFilename(root));
		return loaded;
	}

	public void InvokeResult(string id, string json)
		=> _ = WebView.EvaluateJavaScriptAsync("window.__mauiHybridResolve(" + Literal(id) + ", " + Literal(json) + ")");

	public void SendRawMessage(string message)
		=> _ = WebView.EvaluateJavaScriptAsync("window.dispatchEvent(new CustomEvent('HybridWebViewMessageReceived', { detail: { message: " + Literal(message) + " } }))");

	public async Task<string?> EvaluateAsync(string script)
	{
		var wrapped = "(() => { try { const v = eval(" + Literal(script) + "); return v === undefined ? null : JSON.stringify(v); } catch { return null; } })()";
		try
		{
			var result = await WebView.EvaluateJavaScriptAsync(wrapped);
			return result is NSString text ? text.ToString() : null;
		}
		catch (NSErrorException)
		{
			return null;
		}
	}

	/// <summary>Calls <paramref name="methodName"/> in the page with the JSON array of arguments, awaiting a promise it returns.</summary>
	public async Task<string?> InvokeAsync(string methodName, string argumentsJson)
	{
		var body = "const fn = eval(" + Literal(methodName) + ");"
			+ "if (typeof fn !== 'function') throw new Error(" + Literal(methodName + " is not a function in the HybridWebView page.") + ");"
			+ "const result = await fn.apply(window, " + argumentsJson + ");"
			+ "return result === undefined ? null : JSON.stringify(result);";
		var result = await WebView.CallAsyncJavaScriptAsync(body, null, null, WKContentWorld.Page);
		return result is NSString text ? text.ToString() : null;
	}

	public override void Dispose()
	{
		_content.RemoveScriptMessageHandler(MessageHandlerName);
		_messages.Owner = null;
		WebView.NavigationDelegate = null!;
		base.Dispose();
	}

	void OnScriptMessage(NSObject body)
	{
		if (body is not NSDictionary message)
			return;
		var kind = message["kind"]?.ToString();
		if (kind == "message")
			RawMessageReceived?.Invoke(this, message["message"]?.ToString() ?? string.Empty);
		else if (kind == "invoke")
			InvokeDotNetRequested?.Invoke(this, (message["id"]?.ToString() ?? string.Empty, message["body"]?.ToString() ?? string.Empty));
	}

	sealed class MessageHandler : NSObject, IWKScriptMessageHandler
	{
		public MacHybridWebView? Owner { get; set; }

		public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message)
			=> Owner?.OnScriptMessage(message.Body);
	}

	/// <summary>Completes a load when the page finishes (or fails) navigating.</summary>
	sealed class LoadDelegate : WKNavigationDelegate
	{
		TaskCompletionSource? _pending;

		public Task Begin()
		{
			_pending?.TrySetCanceled();
			_pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			return _pending.Task;
		}

		public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation) => _pending?.TrySetResult();

		public override void DidFailNavigation(WKWebView webView, WKNavigation navigation, NSError error)
			=> _pending?.TrySetException(new InvalidOperationException(error.LocalizedDescription));

		public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error)
			=> _pending?.TrySetException(new InvalidOperationException(error.LocalizedDescription));
	}
}
