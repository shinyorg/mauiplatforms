using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Web.Interop;

namespace Microsoft.Maui.Platform.Impeller.Web;

/// <summary>The page's views over the canvas, by id, for the callbacks from maui-impeller-webviews.js.</summary>
[SupportedOSPlatform("browser")]
internal static class WebPlatformViews
{
	static readonly Dictionary<int, WebPlatformView> Views = new();

	public static void Add(int id, WebPlatformView view) => Views[id] = view;

	public static void Remove(int id) => Views.Remove(id);

	public static void Loaded(int id, string url)
	{
		if (Views.TryGetValue(id, out var view) && view is WebViewFrame frame)
			frame.OnLoaded(url);
	}

	public static void HybridMessage(int id, string message)
	{
		if (Views.TryGetValue(id, out var view) && view is WebHybridFrame hybrid)
			hybrid.OnMessage(message);
	}

	public static void HybridInvoke(int id, string requestId, string body)
	{
		if (Views.TryGetValue(id, out var view) && view is WebHybridFrame hybrid)
			hybrid.OnInvoke(requestId, body);
	}
}

/// <summary>
/// An HTML element the host floats over the canvas where its node is. The module that places them loads on first use,
/// so the element is made once it has; what's asked of the view before then runs, in order, when it's there.
/// </summary>
[SupportedOSPlatform("browser")]
internal abstract class WebPlatformView : IImpellerNativeView
{
	readonly Task _ready;
	(Rect Bounds, Rect Clip, bool Visible)? _placed;
	(Rect Bounds, Rect Clip, bool Visible)? _applied;
	bool _disposed;

	protected WebPlatformView(Func<int> create) => _ready = CreateAsync(create);

	/// <summary>The element's id in the module, 0 until it's made.</summary>
	protected int Id { get; private set; }

	async Task CreateAsync(Func<int> create)
	{
		await ImpellerWebViewsJs.EnsureLoadedAsync();
		if (_disposed)
			return;
		Id = create();
		WebPlatformViews.Add(Id, this);
		ApplyPlacement();
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		_placed = (bounds, clip, visible);
		ApplyPlacement();
	}

	void ApplyPlacement()
	{
		// Each frame: only a change moves the element.
		if (Id == 0 || _placed is not { } placed || _applied == placed)
			return;
		_applied = placed;
		ImpellerWebViewsJs.PlaceView(Id, placed.Bounds.X, placed.Bounds.Y, placed.Bounds.Width, placed.Bounds.Height, placed.Visible,
			placed.Clip.X, placed.Clip.Y, placed.Clip.Width, placed.Clip.Height);
	}

	/// <summary>Runs <paramref name="action"/> with the element's id now, or once the element is made.</summary>
	protected void WhenReady(Action<int> action)
	{
		if (Id != 0)
		{
			action(Id);
			return;
		}
		_ = RunWhenReady(action);
	}

	async Task RunWhenReady(Action<int> action)
	{
		try
		{
			await _ready;
			if (!_disposed && Id != 0)
				action(Id);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("web view", ex);
		}
	}

	/// <summary>Awaits the element, then <paramref name="call"/> with its id.</summary>
	protected async Task<T?> WhenReadyAsync<T>(Func<int, Task<T?>> call)
	{
		await _ready;
		return _disposed || Id == 0 ? default : await call(Id);
	}

	public void Dispose()
	{
		_disposed = true;
		if (Id == 0)
			return;
		WebPlatformViews.Remove(Id);
		ImpellerWebViewsJs.RemoveView(Id);
	}
}

/// <summary>An element an app or a library made (IImpellerNativeViews.CreatePlatformView): moved into the page, never disposed here.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebAdoptedElement(JSObject element) : WebPlatformView(() => ImpellerWebViewsJs.AdoptElement(element));

/// <summary>MAUI's WebView: an iframe showing a URL or HTML.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebViewFrame() : WebPlatformView(ImpellerWebViewsJs.CreateFrame), IImpellerWebView
{
	public event EventHandler<string?>? Navigated;

	public void OnLoaded(string url) => Navigated?.Invoke(this, url);

	public void LoadUrl(string url) => WhenReady(id => ImpellerWebViewsJs.FrameLoadUrl(id, url));

	public void LoadHtml(string html, string? baseUrl) => WhenReady(id => ImpellerWebViewsJs.FrameLoadHtml(id, html, baseUrl));

	public void GoBack() => WhenReady(static id => ImpellerWebViewsJs.FrameNavigate(id, 0));

	public void GoForward() => WhenReady(static id => ImpellerWebViewsJs.FrameNavigate(id, 1));

	public void Reload() => WhenReady(static id => ImpellerWebViewsJs.FrameNavigate(id, 2));

	public Task<string?> EvaluateJavaScriptAsync(string script)
		=> WhenReadyAsync(id => Task.FromResult(ImpellerWebViewsJs.FrameEval(id, script)));
}

/// <summary>
/// MAUI's HybridWebView: the app's page (served from this site) in a same-origin iframe, with .NET MAUI's
/// window.HybridWebView bridge (maui-hybridwebview.js) talking to a host object instead of a native channel.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebHybridFrame() : WebPlatformView(ImpellerWebViewsJs.CreateFrame), IImpellerHybridWebView
{
	public event EventHandler<string>? RawMessageReceived;

	public event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	public void OnMessage(string message) => RawMessageReceived?.Invoke(this, message);

	public void OnInvoke(string requestId, string body) => InvokeDotNetRequested?.Invoke(this, (requestId, body));

	public Task LoadAsync(string pageUrl)
		=> WhenReadyAsync<object>(async id =>
		{
			await ImpellerWebViewsJs.HybridLoad(id, pageUrl, ImpellerWebJs.ContentPath + "maui-hybridwebview.js" + WebModuleVersion.Query);
			return null;
		});

	public void InvokeResult(string id, string json) => WhenReady(frame => ImpellerWebViewsJs.HybridInvokeResult(frame, id, json));

	public void SendRawMessage(string message) => WhenReady(frame => ImpellerWebViewsJs.HybridSendRaw(frame, message));

	public Task<string?> EvaluateAsync(string script)
		=> WhenReadyAsync(id => Task.FromResult(ImpellerWebViewsJs.HybridEvaluate(id, script)));

	public Task<string?> InvokeAsync(string methodName, string argumentsJson)
		=> WhenReadyAsync(id => ImpellerWebViewsJs.HybridInvoke(id, methodName, argumentsJson));
}
