using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Android.Webkit;
using Android.Widget;
using AWebView = Android.Webkit.WebView;
using Rect = Microsoft.Maui.Graphics.Rect;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// Any Android view over the Impeller surface: placed where its node is each frame, inside a clipping FrameLayout that
/// shows only what the node's clipping ancestors (scroll views) show, and gone when the node is covered or detached.
/// The overlay it sits in can change (an activity recreated): the host moves its children to the new one.
/// </summary>
sealed class AndroidPlatformViewSlot : IImpellerNativeView
{
	readonly AndroidImpellerWindowHost _host;
	readonly FrameLayout _clip;
	readonly global::Android.Views.View _content;
	(Rect Bounds, Rect Clip, bool Visible) _placed;

	public AndroidPlatformViewSlot(FrameLayout overlay, AndroidImpellerWindowHost host, global::Android.Views.View content)
	{
		_host = host;
		_content = content;
		_clip = new FrameLayout(overlay.Context!) { Visibility = global::Android.Views.ViewStates.Gone };
		_clip.SetClipChildren(true);
		_clip.AddView(content, new FrameLayout.LayoutParams(0, 0));
		overlay.AddView(_clip, new FrameLayout.LayoutParams(0, 0));
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		// Each frame: only a change lays the views out again.
		if (_placed == (bounds, clip, visible))
			return;
		_placed = (bounds, clip, visible);
		_clip.Visibility = visible ? global::Android.Views.ViewStates.Visible : global::Android.Views.ViewStates.Gone;
		if (!visible)
			return;
		_clip.LayoutParameters = new FrameLayout.LayoutParams(_host.ToPixels(clip.Width), _host.ToPixels(clip.Height))
		{
			LeftMargin = _host.ToPixels(clip.X),
			TopMargin = _host.ToPixels(clip.Y),
		};
		_content.LayoutParameters = new FrameLayout.LayoutParams(_host.ToPixels(bounds.Width), _host.ToPixels(bounds.Height))
		{
			LeftMargin = _host.ToPixels(bounds.X - clip.X),
			TopMargin = _host.ToPixels(bounds.Y - clip.Y),
		};
	}

	public void Dispose()
	{
		_clip.RemoveAllViews();
		(_clip.Parent as FrameLayout)?.RemoveView(_clip);
		_clip.Dispose();
	}
}

/// <summary>
/// An Android WebView over the Impeller surface, in an <see cref="AndroidPlatformViewSlot"/>: the backend places it each
/// frame where its node is, showing only the part its clipping ancestors (scroll views) show, and hides it when it's
/// covered or detached.
/// </summary>
abstract class AndroidWebViewBase : IImpellerNativeView, IImpellerNativeSnapshot
{
	readonly AndroidPlatformViewSlot _slot;

	protected AndroidWebViewBase(FrameLayout overlay, AndroidImpellerWindowHost host)
	{
		WebView = new AWebView(overlay.Context!);
		WebView.Settings.JavaScriptEnabled = true;
		WebView.Settings.DomStorageEnabled = true;
		_slot = new AndroidPlatformViewSlot(overlay, host, WebView);
	}

	protected AWebView WebView { get; }

	public (Rect Bounds, Rect Clip)? Placement { get; private set; }

	/// <summary>The web view drawn into a bitmap (what it shows, at its scroll position).</summary>
	public Task<byte[]?> SnapshotPngAsync(double scale)
	{
		var width = WebView.Width;
		var height = WebView.Height;
		if (Placement is null || width <= 0 || height <= 0)
			return Task.FromResult<byte[]?>(null);
		using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(width, height, global::Android.Graphics.Bitmap.Config.Argb8888!);
		using var canvas = new global::Android.Graphics.Canvas(bitmap);
		WebView.Draw(canvas);
		using var stream = new MemoryStream();
		bitmap.Compress(global::Android.Graphics.Bitmap.CompressFormat.Png!, 100, stream);
		return Task.FromResult<byte[]?>(stream.ToArray());
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		Placement = visible ? (bounds, clip) : null;
		_slot.Place(bounds, clip, visible);
	}

	/// <summary>A JavaScript string literal for <paramref name="value"/>.</summary>
	protected static string Literal(string value) => "\"" + JsonEncodedText.Encode(value) + "\"";

	/// <summary>Runs <paramref name="script"/>; EvaluateJavascript reports its value as JSON (null when there is none).</summary>
	protected Task<string?> EvaluateRawAsync(string script)
	{
		var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		WebView.EvaluateJavascript(script, new ValueCallback(json => result.TrySetResult(string.IsNullOrEmpty(json) || json == "null" ? null : json)));
		return result.Task;
	}

	/// <summary>A JSON string value as the text it holds; any other JSON as it is.</summary>
	protected static string? Unquote(string? json)
	{
		if (json is null)
			return null;
		try
		{
			using var document = JsonDocument.Parse(json);
			return document.RootElement.ValueKind == JsonValueKind.String ? document.RootElement.GetString() : json;
		}
		catch (JsonException)
		{
			return json;
		}
	}

	public virtual void Dispose()
	{
		WebView.StopLoading();
		_slot.Dispose();
		WebView.Destroy();
		WebView.Dispose();
	}

	sealed class ValueCallback(Action<string?> callback) : Java.Lang.Object, IValueCallback
	{
		public void OnReceiveValue(Java.Lang.Object? value) => callback(value?.ToString());
	}
}

/// <summary>MAUI's WebView: URLs and HTML in an Android WebView.</summary>
sealed class AndroidWebView : AndroidWebViewBase, IImpellerWebView
{
	public AndroidWebView(FrameLayout overlay, AndroidImpellerWindowHost host) : base(overlay, host)
		=> WebView.SetWebViewClient(new Client(this));

	public event EventHandler<string?>? Navigated;

	// The app package's files (MauiAssets) as an Android WebView reaches them.
	const string AssetBaseUrl = "file:///android_asset/";

	/// <summary>
	/// Loads <paramref name="url"/>; a path to a file in the app package ("web/index.html", a MauiAsset) loads from the
	/// app's assets, as .NET MAUI's WebView loads it on Android, so the page's relative CSS, scripts and images load
	/// too. Web addresses and absolute file URLs load as they are.
	/// </summary>
	public void LoadUrl(string url) => WebView.LoadUrl(IsAppPackagePath(url) ? AssetBaseUrl + url : url);

	/// <summary>
	/// Relative resources in the HTML resolve against <paramref name="baseUrl"/>, or the app's assets when there is
	/// none, as in .NET MAUI; an app package path is a folder in the assets.
	/// </summary>
	public void LoadHtml(string html, string? baseUrl)
	{
		var resolved = string.IsNullOrEmpty(baseUrl) ? AssetBaseUrl : IsAppPackagePath(baseUrl) ? AssetBaseUrl + baseUrl : baseUrl;
		WebView.LoadDataWithBaseURL(resolved, html, "text/html", "utf-8", null);
	}

	/// <summary>Whether <paramref name="url"/> is a path in the app package: no scheme, and not rooted.</summary>
	static bool IsAppPackagePath(string url) => !url.StartsWith('/') && !Uri.TryCreate(url, UriKind.Absolute, out _);

	public void GoBack() => WebView.GoBack();

	public void GoForward() => WebView.GoForward();

	public void Reload() => WebView.Reload();

	/// <summary>The script's value as text (strings as they are, other values as JSON), or null.</summary>
	public async Task<string?> EvaluateJavaScriptAsync(string script)
	{
		var wrapped = "(() => { const v = eval(" + Literal(script) + "); return v === undefined || v === null ? null : (typeof v === 'string' ? v : JSON.stringify(v)); })()";
		return Unquote(await EvaluateRawAsync(wrapped));
	}

	sealed class Client(AndroidWebView owner) : WebViewClient
	{
		public override void OnPageFinished(AWebView? view, string? url) => owner.Navigated?.Invoke(owner, url);
	}
}

/// <summary>
/// MAUI's HybridWebView: the app's page from its Android assets, served from https://0.0.0.1/ (the origin .NET MAUI's
/// Android HybridWebView uses) by the WebView client, which adds .NET MAUI's window.HybridWebView bridge to every HTML
/// page. Messages from the page reach .NET as requests to https://0.0.0.1/__mauihybrid that the client answers itself:
/// no JavaScript interface object, so nothing is bound by reflection.
/// </summary>
sealed class AndroidHybridWebView : AndroidWebViewBase, IImpellerHybridWebView
{
	const string Origin = "https://0.0.0.1";
	const string MessagePath = "/__mauihybrid";

	// The host object the bridge talks to, then the bridge itself (the API and message formats of .NET MAUI's own
	// HybridWebView.js, so pages written for the native platforms run unchanged), as the macOS host has it.
	const string BridgeScript = """
		(() => {
		    if (window.HybridWebView) return;
		    const post = m => fetch('https://0.0.0.1/__mauihybrid?' + new URLSearchParams(m)).catch(() => {});
		    const host = {
		        onMessage: message => post({ kind: 'message', message }),
		        onInvoke: (id, body) => post({ kind: 'invoke', id, body }),
		        pending: new Map(),
		        nextId: 1,
		    };
		    window.__mauiHybridHost = host;
		    window.__mauiHybridPost = post;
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

	readonly ConcurrentDictionary<string, TaskCompletionSource<string?>> _jsCalls = new();
	readonly Client _client;
	int _nextCall;

	public AndroidHybridWebView(FrameLayout overlay, AndroidImpellerWindowHost host) : base(overlay, host)
	{
		_client = new Client(this, overlay.Context!.Assets!);
		WebView.SetWebViewClient(_client);
	}

	public event EventHandler<string>? RawMessageReceived;

	public event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	/// <summary>Loads <paramref name="pageUrl"/> ("hybrid/index.html") from the app's Android assets.</summary>
	public Task LoadAsync(string pageUrl)
	{
		var loaded = _client.BeginLoad();
		WebView.LoadUrl(Origin + "/" + pageUrl.TrimStart('/'));
		return loaded;
	}

	public void InvokeResult(string id, string json)
		=> WebView.EvaluateJavascript("window.__mauiHybridResolve(" + Literal(id) + ", " + Literal(json) + ")", null);

	public void SendRawMessage(string message)
		=> WebView.EvaluateJavascript("window.dispatchEvent(new CustomEvent('HybridWebViewMessageReceived', { detail: { message: " + Literal(message) + " } }))", null);

	public Task<string?> EvaluateAsync(string script)
		=> EvaluateRawAsync("(() => { try { const v = eval(" + Literal(script) + "); return v === undefined ? null : JSON.stringify(v); } catch { return null; } })()")
			.ContinueWith(static t => Unquote(t.Result), TaskScheduler.Default);

	/// <summary>Calls <paramref name="methodName"/> in the page with the JSON array of arguments, awaiting a promise it returns.</summary>
	public Task<string?> InvokeAsync(string methodName, string argumentsJson)
	{
		var id = "js" + Interlocked.Increment(ref _nextCall);
		var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		_jsCalls[id] = result;
		var script = "(async () => {"
			+ "const fn = eval(" + Literal(methodName) + ");"
			+ "if (typeof fn !== 'function') throw new Error(" + Literal(methodName + " is not a function in the HybridWebView page.") + ");"
			+ "const result = await fn.apply(window, " + argumentsJson + ");"
			+ "return result === undefined ? null : JSON.stringify(result);"
			+ "})().then(json => window.__mauiHybridPost({ kind: 'jsresult', id: " + Literal(id) + ", json: json === null ? '' : json, hasValue: json === null ? '0' : '1' }),"
			+ " error => window.__mauiHybridPost({ kind: 'jserror', id: " + Literal(id) + ", message: String(error) }))";
		WebView.EvaluateJavascript(script, null);
		return result.Task;
	}

	/// <summary>A message from the page (on a WebView thread): handled on the UI thread.</summary>
	void OnPageMessage(global::Android.Net.Uri url)
	{
		var kind = url.GetQueryParameter("kind");
		var id = url.GetQueryParameter("id") ?? string.Empty;
		AndroidDispatcher.Main.Post(() =>
		{
			switch (kind)
			{
				case "message":
					RawMessageReceived?.Invoke(this, url.GetQueryParameter("message") ?? string.Empty);
					break;
				case "invoke":
					InvokeDotNetRequested?.Invoke(this, (id, url.GetQueryParameter("body") ?? string.Empty));
					break;
				case "jsresult" when _jsCalls.TryRemove(id, out var call):
					call.TrySetResult(url.GetQueryParameter("hasValue") == "1" ? url.GetQueryParameter("json") : null);
					break;
				case "jserror" when _jsCalls.TryRemove(id, out var failed):
					failed.TrySetException(new InvalidOperationException(url.GetQueryParameter("message")));
					break;
			}
		});
	}

	public override void Dispose()
	{
		foreach (var call in _jsCalls.Values)
			call.TrySetCanceled();
		_jsCalls.Clear();
		base.Dispose();
	}

	/// <summary>Serves the app's assets at https://0.0.0.1/, adds the bridge to HTML pages and takes the page's messages.</summary>
	sealed class Client(AndroidHybridWebView owner, global::Android.Content.Res.AssetManager assets) : WebViewClient
	{
		TaskCompletionSource? _pending;

		public Task BeginLoad()
		{
			_pending?.TrySetCanceled();
			_pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			return _pending.Task;
		}

		public override void OnPageFinished(AWebView? view, string? url) => _pending?.TrySetResult();

		public override WebResourceResponse? ShouldInterceptRequest(AWebView? view, IWebResourceRequest? request)
		{
			var url = request?.Url;
			if (url is null || url.Scheme != "https" || url.Host != "0.0.0.1")
				return base.ShouldInterceptRequest(view, request);
			var path = url.Path ?? "/";
			if (path == MessagePath)
			{
				owner.OnPageMessage(url);
				return new WebResourceResponse("text/plain", "utf-8", 200, "OK", null, new MemoryStream());
			}
			var asset = path.TrimStart('/');
			var bytes = Read(asset);
			if (bytes is null)
			{
				// .NET MAUI's pages load its bridge script from _framework; here the bridge is already in the page.
				return asset.EndsWith("hybridwebview.js", StringComparison.OrdinalIgnoreCase)
					? new WebResourceResponse("text/javascript", "utf-8", new MemoryStream())
					: new WebResourceResponse("text/plain", "utf-8", 404, "Not Found", null, new MemoryStream());
			}
			var mime = MimeType(asset);
			if (mime == "text/html")
				bytes = WithBridge(bytes);
			return new WebResourceResponse(mime, mime.StartsWith("text/", StringComparison.Ordinal) ? "utf-8" : null, new MemoryStream(bytes));
		}

		byte[]? Read(string name)
		{
			try
			{
				using var stream = assets.Open(name);
				using var copy = new MemoryStream();
				stream.CopyTo(copy);
				return copy.ToArray();
			}
			catch (Java.IO.IOException)
			{
				return null;
			}
		}

		/// <summary>The page with the bridge script as the first thing in its head, so it runs before the page's own scripts.</summary>
		static byte[] WithBridge(byte[] html)
		{
			var text = Encoding.UTF8.GetString(html);
			var tag = "<script>" + BridgeScript + "</script>";
			var head = text.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
			var insertAt = head < 0 ? 0 : text.IndexOf('>', head) + 1;
			return Encoding.UTF8.GetBytes(text.Insert(insertAt, tag));
		}

		static string MimeType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
		{
			".html" or ".htm" => "text/html",
			".js" or ".mjs" => "text/javascript",
			".css" => "text/css",
			".json" => "application/json",
			".svg" => "image/svg+xml",
			".png" => "image/png",
			".jpg" or ".jpeg" => "image/jpeg",
			".gif" => "image/gif",
			".webp" => "image/webp",
			".wasm" => "application/wasm",
			".woff2" => "font/woff2",
			".ttf" => "font/ttf",
			_ => "application/octet-stream",
		};
	}
}
