using System.Text.Json;
using CoreGraphics;
using Foundation;
using UIKit;
using Microsoft.Maui.Graphics;
using WebKit;

namespace Microsoft.Maui.Platform.Impeller.iOS;

/// <summary>A view that lets touches it has no subview under through to the Metal view beneath (the overlay layer).</summary>
sealed class IosPassThroughView : UIView
{
	public IosPassThroughView(CGRect frame) : base(frame)
	{
	}

	public override UIView? HitTest(CGPoint point, UIEvent? uievent)
	{
		var hit = base.HitTest(point, uievent);
		return hit == this ? null : hit;
	}
}

/// <summary>
/// Any UIView over the Metal view: placed where its node is each frame, inside a clip view that shows only what the
/// node's clipping ancestors (scroll views) show, and hidden when the node is covered or detached.
/// </summary>
sealed class IosPlatformViewSlot : IImpellerNativeView
{
	readonly UIView _clip;
	readonly UIView _content;
	(Rect Bounds, Rect Clip, bool Visible) _placed;

	public IosPlatformViewSlot(UIView overlay, UIView content)
	{
		_content = content;
		_clip = new UIView(CGRect.Empty) { ClipsToBounds = true, Hidden = true, BackgroundColor = UIColor.Clear };
		_clip.AddSubview(content);
		overlay.AddSubview(_clip);
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		// Each frame: only a change moves the views.
		if (_placed == (bounds, clip, visible))
			return;
		_placed = (bounds, clip, visible);
		_clip.Hidden = !visible;
		if (!visible)
			return;
		_clip.Frame = new CGRect(clip.X, clip.Y, clip.Width, clip.Height);
		_content.Frame = new CGRect(bounds.X - clip.X, bounds.Y - clip.Y, bounds.Width, bounds.Height);
	}

	public void Dispose()
	{
		_content.RemoveFromSuperview();
		_clip.RemoveFromSuperview();
		_clip.Dispose();
	}
}

/// <summary>
/// A WKWebView over the Impeller canvas, in an <see cref="IosPlatformViewSlot"/>: the backend places it each frame where
/// its node is, showing only the part its clipping ancestors (scroll views) show, and hides it when it's covered or detached.
/// </summary>
abstract class IosWebViewBase : IImpellerNativeView, IImpellerNativeSnapshot
{
	readonly IosPlatformViewSlot _slot;

	protected IosWebViewBase(UIView overlay, WKWebViewConfiguration configuration)
	{
		WebView = new WKWebView(CGRect.Empty, configuration);
		_slot = new IosPlatformViewSlot(overlay, WebView);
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
		WebView.TakeSnapshot(new WKSnapshotConfiguration(), (image, error) => result.TrySetResult(image?.AsPNG()?.ToArray()));
		return result.Task;
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		Placement = visible ? (bounds, clip) : null;
		_slot.Place(bounds, clip, visible);
	}

	public virtual void Dispose()
	{
		WebView.StopLoading();
		_slot.Dispose();
		WebView.Dispose();
	}

	/// <summary>A JavaScript string literal for <paramref name="value"/>.</summary>
	protected static string Literal(string value) => "\"" + JsonEncodedText.Encode(value) + "\"";
}

/// <summary>MAUI's WebView: URLs and HTML in a WKWebView.</summary>
sealed class IosWebView : IosWebViewBase, IImpellerWebView
{
	readonly NavigationDelegate _navigation;

	public IosWebView(UIView overlay) : base(overlay, new WKWebViewConfiguration())
	{
		_navigation = new NavigationDelegate(this);
		WebView.NavigationDelegate = _navigation;
	}

	public event EventHandler<string?>? Navigated;

	public void LoadUrl(string url)
	{
		// A path to a file in the app package ("web/index.html", a MauiAsset) loads from the bundle, as .NET MAUI's
		// WebView loads it on iOS, with read access to the whole bundle so the page's relative CSS, scripts and images
		// (in its folder or beside it) load too. Web addresses and absolute file URLs load as they are.
		if (AppPackageFile(url) is { } file)
		{
			WebView.LoadFileUrl(NSUrl.FromFilename(file), new NSUrl(BundleRoot, true));
			return;
		}
		var target = NSUrl.FromString(url);
		if (target is not null)
			WebView.LoadRequest(new NSUrlRequest(target));
	}

	/// <summary>
	/// Relative resources in the HTML resolve against <paramref name="baseUrl"/>, or the app bundle when there is none,
	/// as in .NET MAUI: a base with a scheme is used as it is, an app package path is a folder in the bundle and any
	/// other path a folder on disk.
	/// </summary>
	public void LoadHtml(string html, string? baseUrl)
		=> WebView.LoadHtmlString(html, HtmlBaseUrl(baseUrl));

	static string BundleRoot => NSBundle.MainBundle.ResourcePath ?? NSBundle.MainBundle.BundlePath;

	/// <summary>Whether <paramref name="url"/> is a path in the app package: no scheme, and not rooted.</summary>
	static bool IsAppPackagePath(string url) => !url.StartsWith('/') && !Uri.TryCreate(url, UriKind.Absolute, out _);

	/// <summary>The bundle file an app package path names, or null for web addresses and files the bundle doesn't have.</summary>
	static string? AppPackageFile(string url)
	{
		if (!IsAppPackagePath(url))
			return null;
		var path = Path.Combine(BundleRoot, url);
		return File.Exists(path) ? path : null;
	}

	static NSUrl HtmlBaseUrl(string? baseUrl)
	{
		if (string.IsNullOrEmpty(baseUrl))
			return new NSUrl(BundleRoot, true);
		var url = NSUrl.FromString(baseUrl);
		if (url is not null && !string.IsNullOrEmpty(url.Scheme))
			return url;
		return new NSUrl(IsAppPackagePath(baseUrl) ? Path.Combine(BundleRoot, baseUrl) : baseUrl, true);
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

	sealed class NavigationDelegate(IosWebView owner) : WKNavigationDelegate
	{
		public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
			=> owner.Navigated?.Invoke(owner, webView.Url?.AbsoluteString);
	}
}

/// <summary>
/// MAUI's HybridWebView: the app's page from the app bundle, with .NET MAUI's window.HybridWebView
/// bridge injected before the page's own scripts run. The bridge is the one the Impeller web host uses: it talks to a host
/// object, which here posts to a WebKit message handler.
/// </summary>
sealed class IosHybridWebView : IosWebViewBase, IImpellerHybridWebView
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

	IosHybridWebView(UIView overlay, WKWebViewConfiguration configuration, WKUserContentController content, MessageHandler messages)
		: base(overlay, configuration)
	{
		_content = content;
		_messages = messages;
		_messages.Owner = this;
		WebView.NavigationDelegate = _load;
	}

	public static IosHybridWebView Create(UIView overlay)
	{
		var content = new WKUserContentController();
		var messages = new MessageHandler();
		content.AddScriptMessageHandler(messages, MessageHandlerName);
		content.AddUserScript(new WKUserScript(new NSString(BridgeScript), WKUserScriptInjectionTime.AtDocumentStart, isForMainFrameOnly: true));
		return new IosHybridWebView(overlay, new WKWebViewConfiguration { UserContentController = content }, content, messages);
	}

	public event EventHandler<string>? RawMessageReceived;

	public event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	/// <summary>Loads <paramref name="pageUrl"/> ("hybrid/index.html") from the app bundle, with read access to its root folder.</summary>
	public Task LoadAsync(string pageUrl)
	{
		var resources = NSBundle.MainBundle.ResourcePath ?? throw new InvalidOperationException("The app has no bundle.");
		var page = Path.Combine(resources, pageUrl);
		if (!File.Exists(page))
			throw new FileNotFoundException($"The HybridWebView page '{pageUrl}' isn't in the app bundle.", page);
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
		public IosHybridWebView? Owner { get; set; }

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
