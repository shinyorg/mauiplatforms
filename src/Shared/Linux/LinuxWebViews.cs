using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Maui.Graphics;
using static Microsoft.Maui.Platform.LinuxHost.GObjectNative;
using static Microsoft.Maui.Platform.LinuxHost.WebKitNative;

namespace Microsoft.Maui.Platform.LinuxHost;

// The backend's interfaces are named per backend (ISkiaWebView, IImpellerWebView ...): each host maps the aliases used
// here (NativeViewI, WebViewI, HybridWebViewI, NativeSnapshotI) to its own in a global using file.

/// <summary>
/// A WebKitGTK 6 web view over the drawn canvas, in the window's <see cref="LinuxNativeLayer"/>: the backend places it
/// each frame where its node is, cut to what its clipping ancestors (scroll views) show, and hides it when it's covered
/// or detached. Web content runs in WebKit's own processes; WebKitGTK is loaded only when the first one is made.
/// </summary>
abstract unsafe class LinuxWebViewBase : NativeViewI, NativeSnapshotI
{
	readonly LinuxNativeLayer _layer;
	readonly nint _clip;
	readonly List<(nint Instance, nuint Id)> _signals = new();
	GCHandle _self;
	bool _disposed;

	protected LinuxWebViewBase(LinuxNativeLayer layer, nint webView)
	{
		_layer = layer;
		// Our own reference: the view lives until Dispose, whatever GTK does with its parent.
		WebView = ObjectRefSink(webView);
		_self = GCHandle.Alloc(this);
		var settings = WebViewGetSettings(WebView);
		// Pages from the app's folder load their scripts, styles and data (fetch) from beside them.
		SettingsSetAllowFileAccessFromFileUrls(settings, 1);
		if (Environment.GetEnvironmentVariable("MAUI_LINUX_WEBVIEW_DEVTOOLS") is "1" or "true")
			SettingsSetEnableDeveloperExtras(settings, 1);
		_clip = layer.Add(WebView);
		Connect(WebView, "load-changed", (nint)(delegate* unmanaged<nint, int, nint, void>)&OnLoadChanged);
		Connect(WebView, "load-failed", (nint)(delegate* unmanaged<nint, int, byte*, GError*, nint, int>)&OnLoadFailed);
	}

	protected nint WebView { get; }

	protected nint Self => GCHandle.ToIntPtr(_self);

	protected void Connect(nint instance, string signal, nint callback)
		=> _signals.Add((instance, SignalConnectData(instance, signal, callback, Self, 0, 0)));

	public (Rect Bounds, Rect Clip)? Placement { get; private set; }

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		if (_disposed)
			return;
		Placement = visible ? (bounds, clip) : null;
		_layer.Place(_clip, WebView, bounds, clip, visible);
	}

	/// <summary>WebKit's own capture of the visible page (the web process draws it; the canvas can't).</summary>
	public Task<byte[]?> SnapshotPngAsync(double scale)
	{
		if (Placement is null || _disposed)
			return Task.FromResult<byte[]?>(null);
		var request = new AsyncRequest<byte[]?>(this);
		// WEBKIT_SNAPSHOT_REGION_VISIBLE, WEBKIT_SNAPSHOT_OPTIONS_NONE.
		WebViewGetSnapshot(WebView, 0, 0, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnSnapshot, request.Handle);
		return request.Task;
	}

	[UnmanagedCallersOnly]
	static void OnSnapshot(nint source, nint result, nint data)
	{
		var request = AsyncRequest<byte[]?>.Take(data);
		GError* error = null;
		var texture = WebViewGetSnapshotFinish(source, result, &error);
		TakeError(error);
		if (texture == 0)
		{
			request.Complete(null);
			return;
		}
		var bytes = GtkNative.TextureSaveToPngBytes(texture);
		ObjectUnref(texture);
		if (bytes == 0)
		{
			request.Complete(null);
			return;
		}
		var pointer = BytesGetData(bytes, out var size);
		var png = new ReadOnlySpan<byte>(pointer, (int)size).ToArray();
		BytesUnref(bytes);
		request.Complete(png);
	}

	/// <summary>A page finished loading (WEBKIT_LOAD_FINISHED), with its URL.</summary>
	protected virtual void OnLoaded(string? url)
	{
	}

	protected virtual void OnFailed(string? url, string? message)
	{
	}

	[UnmanagedCallersOnly]
	static void OnLoadChanged(nint webView, int loadEvent, nint data)
	{
		if (loadEvent != LoadFinished || From(data) is not { } view)
			return;
		view.Run(() => view.OnLoaded(Utf8(WebViewGetUri(webView))));
	}

	[UnmanagedCallersOnly]
	static int OnLoadFailed(nint webView, int loadEvent, byte* uri, GError* error, nint data)
	{
		if (From(data) is { } view)
		{
			var url = Utf8(uri);
			var message = error is null ? null : Utf8(error->Message);
			view.Run(() => view.OnFailed(url, message));
		}
		// Let WebKit show its error page.
		return 0;
	}

	protected static LinuxWebViewBase? From(nint data)
		=> data == 0 ? null : GCHandle.FromIntPtr(data).Target as LinuxWebViewBase;

	protected void Run(Action action)
	{
		if (_disposed)
			return;
		try
		{
			action();
		}
		catch (Exception ex)
		{
			DiagnosticsT.ReportUnhandled("web view callback", ex);
		}
	}

	/// <summary>Runs <paramref name="script"/> in the page; the value as text (strings as they are), or null.</summary>
	protected Task<string?> EvaluateTextAsync(string script)
	{
		if (_disposed)
			return Task.FromResult<string?>(null);
		var request = new AsyncRequest<string?>(this);
		WebViewEvaluateJavascript(WebView, script, -1, null, null, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnEvaluated, request.Handle);
		return request.Task;
	}

	[UnmanagedCallersOnly]
	static void OnEvaluated(nint source, nint result, nint data)
	{
		var request = AsyncRequest<string?>.Take(data);
		GError* error = null;
		var value = WebViewEvaluateJavascriptFinish(source, result, &error);
		TakeError(error);
		request.Complete(TakeValueText(value));
	}

	/// <summary>Runs <paramref name="body"/> as an async function (await allowed); its value as text, or null.</summary>
	protected Task<string?> CallAsyncFunctionAsync(string body)
	{
		if (_disposed)
			return Task.FromResult<string?>(null);
		var request = new AsyncRequest<string?>(this);
		WebViewCallAsyncJavascriptFunction(WebView, body, -1, 0, null, null, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnCalled, request.Handle);
		return request.Task;
	}

	[UnmanagedCallersOnly]
	static void OnCalled(nint source, nint result, nint data)
	{
		var request = AsyncRequest<string?>.Take(data);
		GError* error = null;
		var value = WebViewCallAsyncJavascriptFunctionFinish(source, result, &error);
		var message = TakeError(error);
		if (value == 0 && message is not null)
		{
			request.Fail(new InvalidOperationException(message));
			return;
		}
		request.Complete(TakeValueText(value));
	}

	static string? TakeValueText(nint value)
	{
		if (value == 0)
			return null;
		try
		{
			return ValueText(value);
		}
		finally
		{
			ObjectUnref(value);
		}
	}

	/// <summary>A JavaScript string literal for <paramref name="value"/>.</summary>
	protected static string Literal(string value) => "\"" + JsonEncodedText.Encode(value) + "\"";

	/// <summary>An absolute file URL for a path (with the trailing slash a folder needs as a base).</summary>
	protected static string FileUrl(string path, bool folder = false)
	{
		var full = Path.GetFullPath(path);
		if (folder && !full.EndsWith('/'))
			full += "/";
		return new Uri(full).AbsoluteUri;
	}

	public virtual void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		foreach (var (instance, id) in _signals)
			SignalHandlerDisconnect(instance, id);
		_signals.Clear();
		WebViewStopLoading(WebView);
		_layer.Remove(_clip, WebView);
		ObjectUnref(WebView);
		// Pending async calls hold their own handle to this object; ours goes now.
		_self.Free();
	}

	/// <summary>An async WebKit call's completion, kept alive (and found again) through a GC handle.</summary>
	protected sealed class AsyncRequest<T>
	{
		readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		readonly GCHandle _handle;
		// Keeps the view (and its WebKit object) alive until WebKit answers.
		readonly LinuxWebViewBase _owner;

		public AsyncRequest(LinuxWebViewBase owner)
		{
			_owner = owner;
			_handle = GCHandle.Alloc(this);
		}

		public nint Handle => GCHandle.ToIntPtr(_handle);

		public Task<T> Task => _completion.Task;

		public static AsyncRequest<T> Take(nint data)
		{
			var handle = GCHandle.FromIntPtr(data);
			var request = (AsyncRequest<T>)handle.Target!;
			handle.Free();
			return request;
		}

		public void Complete(T value) => _completion.TrySetResult(value);

		public void Fail(Exception exception) => _completion.TrySetException(exception);
	}
}

/// <summary>MAUI's WebView: URLs and HTML in a WebKitGTK view.</summary>
sealed class LinuxWebView : LinuxWebViewBase, WebViewI
{
	public LinuxWebView(LinuxNativeLayer layer) : base(layer, WebViewNew())
	{
	}

	public event EventHandler<string?>? Navigated;

	protected override void OnLoaded(string? url) => Navigated?.Invoke(this, url);

	public void LoadUrl(string url)
	{
		// A path to a file shipped with the app ("web/index.html", a MauiAsset next to the executable), as .NET MAUI's
		// WebView loads it from the bundle on iOS and Mac Catalyst.
		if (AppPackageFile(url) is { } file)
		{
			WebViewLoadUri(WebView, FileUrl(file));
			return;
		}
		WebViewLoadUri(WebView, url);
	}

	/// <summary>The app's file a relative URL names, or null for web addresses and files the app doesn't have.</summary>
	static string? AppPackageFile(string url)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile)
			return null;
		var path = Path.Combine(AppContext.BaseDirectory, url.TrimStart('/'));
		return File.Exists(path) ? path : null;
	}

	/// <summary>
	/// Relative resources in the HTML resolve against <paramref name="baseUrl"/>, or the app's folder when there is none,
	/// as in .NET MAUI: a base with a scheme is used as it is, an app package path is a folder in the app's folder and any
	/// other path a folder on disk.
	/// </summary>
	public void LoadHtml(string html, string? baseUrl) => WebViewLoadHtml(WebView, html, HtmlBaseUrl(baseUrl));

	static string HtmlBaseUrl(string? baseUrl)
	{
		if (string.IsNullOrEmpty(baseUrl))
			return FileUrl(AppContext.BaseDirectory, folder: true);
		if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var absolute) && !absolute.IsFile)
			return baseUrl;
		var isPackagePath = !baseUrl.StartsWith('/') && !Uri.TryCreate(baseUrl, UriKind.Absolute, out _);
		return FileUrl(isPackagePath ? Path.Combine(AppContext.BaseDirectory, baseUrl) : baseUrl, folder: true);
	}

	public void GoBack() => WebViewGoBack(WebView);

	public void GoForward() => WebViewGoForward(WebView);

	public void Reload() => WebViewReload(WebView);

	/// <summary>The script's value as text (strings as they are, other values as JSON), or null.</summary>
	public Task<string?> EvaluateJavaScriptAsync(string script)
		=> EvaluateTextAsync("(() => { const v = eval(" + Literal(script) + "); return v === undefined || v === null ? null : (typeof v === 'string' ? v : JSON.stringify(v)); })()");
}

/// <summary>
/// MAUI's HybridWebView: the app's page from its folder, with .NET MAUI's window.HybridWebView bridge injected before the
/// page's own scripts run. The bridge is the one the other hosts use; here it posts to a WebKit script message handler
/// (window.webkit.messageHandlers, as on Apple's WebKit).
/// </summary>
sealed unsafe class LinuxHybridWebView : LinuxWebViewBase, HybridWebViewI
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

	readonly nint _content;
	TaskCompletionSource? _loading;

	LinuxHybridWebView(LinuxNativeLayer layer, nint content, nint webView) : base(layer, webView)
	{
		_content = content;
		Connect(_content, "script-message-received::" + MessageHandlerName, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnScriptMessage);
	}

	public static LinuxHybridWebView Create(LinuxNativeLayer layer)
	{
		var content = UserContentManagerNew();
		UserContentManagerRegisterScriptMessageHandler(content, MessageHandlerName, null);
		var script = UserScriptNew(BridgeScript, InjectTopFrame, InjectAtDocumentStart, 0, 0);
		UserContentManagerAddScript(content, script);
		UserScriptUnref(script);
		// user-content-manager is construct-only: the view is made with it.
		GValue value = default;
		ValueInit(&value, UserContentManagerGetType());
		ValueSetObject(&value, content);
		nint webView;
		fixed (byte* name = "user-content-manager\0"u8)
		{
			var names = stackalloc byte*[1];
			names[0] = name;
			webView = ObjectNewWithProperties(WebViewGetType(), 1, names, &value);
		}
		ValueUnset(&value);
		return new LinuxHybridWebView(layer, content, webView);
	}

	public event EventHandler<string>? RawMessageReceived;

	public event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	/// <summary>Loads <paramref name="pageUrl"/> ("hybrid/index.html") from the app's folder.</summary>
	public Task LoadAsync(string pageUrl)
	{
		var page = Path.Combine(AppContext.BaseDirectory, pageUrl);
		if (!File.Exists(page))
			throw new FileNotFoundException($"The HybridWebView page '{pageUrl}' isn't in the app's folder ({AppContext.BaseDirectory}).", page);
		_loading?.TrySetCanceled();
		var loading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		_loading = loading;
		WebViewLoadUri(WebView, FileUrl(page));
		return loading.Task;
	}

	protected override void OnLoaded(string? url) => _loading?.TrySetResult();

	protected override void OnFailed(string? url, string? message)
		=> _loading?.TrySetException(new InvalidOperationException($"The HybridWebView page didn't load ({url}): {message}"));

	public void InvokeResult(string id, string json)
		=> _ = EvaluateTextAsync("window.__mauiHybridResolve(" + Literal(id) + ", " + Literal(json) + ")");

	public void SendRawMessage(string message)
		=> _ = EvaluateTextAsync("window.dispatchEvent(new CustomEvent('HybridWebViewMessageReceived', { detail: { message: " + Literal(message) + " } }))");

	public Task<string?> EvaluateAsync(string script)
		=> EvaluateTextAsync("(() => { try { const v = eval(" + Literal(script) + "); return v === undefined ? null : JSON.stringify(v); } catch { return null; } })()");

	/// <summary>Calls <paramref name="methodName"/> in the page with the JSON array of arguments, awaiting a promise it returns.</summary>
	public Task<string?> InvokeAsync(string methodName, string argumentsJson)
	{
		var body = "const fn = eval(" + Literal(methodName) + ");"
			+ "if (typeof fn !== 'function') throw new Error(" + Literal(methodName + " is not a function in the HybridWebView page.") + ");"
			+ "const result = await fn.apply(window, " + argumentsJson + ");"
			+ "return result === undefined ? null : JSON.stringify(result);";
		return CallAsyncFunctionAsync(body);
	}

	[UnmanagedCallersOnly]
	static void OnScriptMessage(nint manager, nint value, nint data)
	{
		if (From(data) is not LinuxHybridWebView view)
			return;
		var kind = PropertyText(value, "kind");
		if (kind == "message")
		{
			var message = PropertyText(value, "message") ?? string.Empty;
			view.Run(() => view.RawMessageReceived?.Invoke(view, message));
		}
		else if (kind == "invoke")
		{
			var id = PropertyText(value, "id") ?? string.Empty;
			var body = PropertyText(value, "body") ?? string.Empty;
			view.Run(() => view.InvokeDotNetRequested?.Invoke(view, (id, body)));
		}
	}

	public override void Dispose()
	{
		_loading?.TrySetCanceled();
		base.Dispose();
		UserContentManagerUnregisterScriptMessageHandler(_content, MessageHandlerName, null);
		ObjectUnref(_content);
	}
}
