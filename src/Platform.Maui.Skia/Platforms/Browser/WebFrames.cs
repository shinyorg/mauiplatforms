using System.Runtime.Versioning;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Web.Interop;

namespace Microsoft.Maui.Platform.Skia.Web;

/// <summary>The page's iframes over the canvas, by id, for the callbacks from the module.</summary>
[SupportedOSPlatform("browser")]
internal static class WebFrames
{
	static readonly Dictionary<int, WebFrame> Frames = new();

	public static void Add(WebFrame frame) => Frames[frame.Id] = frame;

	public static void Remove(int id) => Frames.Remove(id);

	public static void Loaded(int id, string url)
	{
		if (Frames.TryGetValue(id, out var frame))
			frame.OnLoaded(url);
	}

	public static void HybridMessage(int id, string message)
	{
		if (Frames.TryGetValue(id, out var frame) && frame is WebHybridFrame hybrid)
			hybrid.OnMessage(message);
	}

	public static void HybridInvoke(int id, string requestId, string body)
	{
		if (Frames.TryGetValue(id, out var frame) && frame is WebHybridFrame hybrid)
			hybrid.OnInvoke(requestId, body);
	}
}

/// <summary>An iframe the host floats over the canvas where its node is.</summary>
[SupportedOSPlatform("browser")]
internal class WebFrame : ISkiaNativeView
{
	(Rect Bounds, Rect Clip, bool Visible) _placed;

	public WebFrame(bool hybrid)
	{
		Id = SkiaWebJs.CreateFrame(hybrid);
		WebFrames.Add(this);
	}

	public int Id { get; }

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		if (_placed == (bounds, clip, visible))
			return;
		_placed = (bounds, clip, visible);
		SkiaWebJs.PlaceFrame(Id, bounds.X, bounds.Y, bounds.Width, bounds.Height, visible, clip.X, clip.Y, clip.Width, clip.Height);
	}

	public virtual void OnLoaded(string url)
	{
	}

	public void Dispose()
	{
		WebFrames.Remove(Id);
		SkiaWebJs.RemoveFrame(Id);
	}
}

[SupportedOSPlatform("browser")]
internal sealed class WebViewFrame() : WebFrame(false), ISkiaWebView
{
	public event EventHandler<string?>? Navigated;

	public override void OnLoaded(string url) => Navigated?.Invoke(this, url);

	public void LoadUrl(string url) => SkiaWebJs.FrameLoadUrl(Id, url);

	public void LoadHtml(string html, string? baseUrl) => SkiaWebJs.FrameLoadHtml(Id, html, baseUrl);

	public void GoBack() => SkiaWebJs.FrameNavigate(Id, 0);

	public void GoForward() => SkiaWebJs.FrameNavigate(Id, 1);

	public void Reload() => SkiaWebJs.FrameNavigate(Id, 2);

	public Task<string?> EvaluateJavaScriptAsync(string script) => Task.FromResult(SkiaWebJs.FrameEval(Id, script));
}

[SupportedOSPlatform("browser")]
internal sealed class WebHybridFrame() : WebFrame(true), ISkiaHybridWebView
{
	public event EventHandler<string>? RawMessageReceived;
	public event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	public void OnMessage(string message) => RawMessageReceived?.Invoke(this, message);

	public void OnInvoke(string requestId, string body) => InvokeDotNetRequested?.Invoke(this, (requestId, body));

	public Task LoadAsync(string pageUrl) => SkiaWebJs.HybridLoad(Id, pageUrl, SkiaWebJs.ContentPath + "maui-hybridwebview.js" + WebModuleVersion.Query);

	public void InvokeResult(string id, string json) => SkiaWebJs.HybridInvokeResult(Id, id, json);

	public void SendRawMessage(string message) => SkiaWebJs.HybridSendRaw(Id, message);

	public Task<string?> EvaluateAsync(string script) => Task.FromResult(SkiaWebJs.HybridEvaluate(Id, script));

	public Task<string?> InvokeAsync(string methodName, string argumentsJson) => SkiaWebJs.HybridInvoke(Id, methodName, argumentsJson);
}
