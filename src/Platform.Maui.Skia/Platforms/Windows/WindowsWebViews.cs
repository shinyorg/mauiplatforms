using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Win32;

namespace Microsoft.Maui.Platform.Skia.Windows;

/// <summary>
/// A WebView2 control over the Skia canvas (<see cref="WindowsWebView2"/>): the backend places it each frame where its
/// node is, showing only the part its clipping ancestors (scroll views) show, and hides it when it's covered or detached.
/// </summary>
abstract class WindowsWebViewBase : ISkiaNativeView, ISkiaNativeSnapshot
{
	readonly Func<double> _scale;

	protected WindowsWebViewBase(WindowsWebView2 web, Func<double> scale)
	{
		Web = web;
		_scale = scale;
	}

	protected WindowsWebView2 Web { get; }

	public (Rect Bounds, Rect Clip)? Placement => Web.Placement;

	public void Place(Rect bounds, Rect clip, bool visible) => Web.Place(bounds, clip, visible, _scale());

	/// <summary>WebView2's own capture of what it shows (Chromium draws it; the canvas can't).</summary>
	public Task<byte[]?> SnapshotPngAsync(double scale) => Web.CapturePngAsync();

	public virtual void Dispose() => Web.Dispose();
}

/// <summary>MAUI's WebView: URLs, app package files and HTML in WebView2.</summary>
sealed class WindowsWebView : WindowsWebViewBase, ISkiaWebView
{
	public WindowsWebView(WindowsWebView2 web, Func<double> scale) : base(web, scale)
	{
		// The app's files (MauiAsset items next to the executable) at https://appfiles.maui.example/.
		web.MapFolder(WindowsWebBridge.AppFilesHost, AppContext.BaseDirectory);
		web.NavigationCompleted += (_, url) => Navigated?.Invoke(this, url);
	}

	public event EventHandler<string?>? Navigated;

	public void LoadUrl(string url)
		=> Web.Navigate(WindowsWebBridge.ResolveUrl(url, name => File.Exists(Path.Combine(AppContext.BaseDirectory, name.Replace('/', Path.DirectorySeparatorChar)))));

	public void LoadHtml(string html, string? baseUrl) => Web.NavigateToString(WindowsWebBridge.HtmlWithBase(html, baseUrl));

	public void GoBack() => Web.GoBack();

	public void GoForward() => Web.GoForward();

	public void Reload() => Web.Reload();

	public async Task<string?> EvaluateJavaScriptAsync(string script)
		=> WindowsWebBridge.DecodeScriptResult(await Web.ExecuteScriptAsync(WindowsWebBridge.WebViewEvaluateScript(script)));
}

/// <summary>
/// MAUI's HybridWebView: the app's page from its folder next to the executable, served at https://0.0.0.1/ as .NET
/// MAUI's Windows HybridWebView serves it, with the window.HybridWebView bridge injected before the page's own scripts.
/// </summary>
sealed class WindowsHybridWebView : WindowsWebViewBase, ISkiaHybridWebView
{
	readonly Dictionary<string, TaskCompletionSource<string?>> _invocations = new();
	TaskCompletionSource? _loading;
	int _nextInvocation;

	public WindowsHybridWebView(WindowsWebView2 web, Func<double> scale) : base(web, scale)
	{
		_ = web.AddStartupScriptAsync(WindowsWebBridge.HybridBridgeScript);
		web.WebMessageReceived += OnWebMessage;
		web.NavigationCompleted += (success, _) =>
		{
			if (success)
				_loading?.TrySetResult();
			else
				_loading?.TrySetException(new InvalidOperationException("The HybridWebView page failed to load."));
		};
	}

	public event EventHandler<string>? RawMessageReceived;

	public event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	public Task LoadAsync(string pageUrl)
	{
		var (folder, url) = WindowsWebBridge.HybridPage(AppContext.BaseDirectory, pageUrl);
		var page = Path.Combine(AppContext.BaseDirectory, pageUrl.Replace('/', Path.DirectorySeparatorChar));
		if (!File.Exists(page))
			throw new FileNotFoundException($"The HybridWebView page '{pageUrl}' isn't next to the app's executable.", page);
		_loading?.TrySetCanceled();
		_loading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		Web.MapFolder(WindowsWebBridge.HybridHost, folder);
		Web.Navigate(url);
		return _loading.Task;
	}

	public void InvokeResult(string id, string json) => _ = Web.ExecuteScriptAsync(WindowsWebBridge.ResolveScript(id, json));

	public void SendRawMessage(string message) => _ = Web.ExecuteScriptAsync(WindowsWebBridge.RawMessageScript(message));

	public async Task<string?> EvaluateAsync(string script)
		=> WindowsWebBridge.DecodeScriptResult(await Web.ExecuteScriptAsync(WindowsWebBridge.HybridEvaluateScript(script)));

	public Task<string?> InvokeAsync(string methodName, string argumentsJson)
	{
		var id = "invoke-" + (++_nextInvocation);
		var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		_invocations[id] = result;
		_ = Web.ExecuteScriptAsync(WindowsWebBridge.InvokeScript(id, methodName, argumentsJson));
		return result.Task;
	}

	void OnWebMessage(string json)
	{
		if (WindowsWebBridge.ParseMessage(json) is not { } message)
			return;
		if (message.Kind == "message")
			RawMessageReceived?.Invoke(this, message.Message ?? string.Empty);
		else if (message.Kind == "invoke")
			InvokeDotNetRequested?.Invoke(this, (message.Id ?? string.Empty, message.Body ?? string.Empty));
		else if (message.Kind == "result" && message.Id is { } id && _invocations.Remove(id, out var pending))
			Complete(pending, message);
	}

	static void Complete(TaskCompletionSource<string?> pending, WindowsWebMessage message)
	{
		if (message.Error is { } error)
			pending.TrySetException(new InvalidOperationException(error));
		else
			pending.TrySetResult(message.Value);
	}

	public override void Dispose()
	{
		Web.WebMessageReceived -= OnWebMessage;
		foreach (var pending in _invocations.Values)
			pending.TrySetCanceled();
		_invocations.Clear();
		_loading?.TrySetCanceled();
		base.Dispose();
	}
}
