using System.Text;
using System.Text.Json;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>WebView: a platform web view the host shows over the canvas (an iframe in the browser).</summary>
public class WebViewHandler : ImpellerViewHandler<IWebView, ImpellerNativeViewHost>
{
	public static IPropertyMapper<IWebView, WebViewHandler> Mapper =
		new PropertyMapper<IWebView, WebViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IWebView.Source)] = MapSource,
		};

	public static CommandMapper<IWebView, WebViewHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(IWebView.GoBack)] = (h, _, _) => h.Web?.GoBack(),
		[nameof(IWebView.GoForward)] = (h, _, _) => h.Web?.GoForward(),
		[nameof(IWebView.Reload)] = (h, _, _) => h.Web?.Reload(),
		[nameof(IWebView.Eval)] = (h, view, args) => h.Web?.EvaluateJavaScriptAsync(args as string ?? ""),
		[nameof(IWebView.EvaluateJavaScriptAsync)] = MapEvaluateJavaScriptAsync,
	};

	public WebViewHandler() : base(Mapper, CommandMapper)
	{
	}

	IImpellerWebView? Web => PlatformView.Native as IImpellerWebView;

	protected override ImpellerNativeViewHost CreatePlatformView() => new() { Placeholder = "WebView needs a host that can show web content over the canvas." };

	protected override void ConnectHandler(ImpellerNativeViewHost platformView)
	{
		base.ConnectHandler(platformView);
		var host = MauiContext?.Services.GetService(typeof(IImpellerWindowHost)) as IImpellerNativeViews;
		var web = host?.CreateWebView();
		if (web is not null)
			web.Navigated += OnNavigated;
		platformView.Native = web;
	}

	// MAUI has already cleared PlatformView here: use the argument.
	protected override void DisconnectHandler(ImpellerNativeViewHost platformView)
	{
		if (platformView.Native is IImpellerWebView web)
		{
			web.Navigated -= OnNavigated;
			web.Dispose();
		}
		platformView.Native = null;
		base.DisconnectHandler(platformView);
	}

	void OnNavigated(object? sender, string? url)
	{
		if (CurrentView is { } view)
			view.Navigated(WebNavigationEvent.NewPage, url ?? "", WebNavigationResult.Success);
	}

	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 300, double.IsFinite(heightConstraint) ? heightConstraint : 150);

	public static void MapSource(WebViewHandler handler, IWebView view)
	{
		if (handler.Web is not { } web)
			return;
		switch (view.Source)
		{
			case Microsoft.Maui.Controls.UrlWebViewSource url when !string.IsNullOrEmpty(url.Url):
				web.LoadUrl(url.Url);
				break;
			case Microsoft.Maui.Controls.HtmlWebViewSource html:
				web.LoadHtml(html.Html ?? "", html.BaseUrl);
				break;
		}
	}

	static async void MapEvaluateJavaScriptAsync(WebViewHandler handler, IWebView view, object? args)
	{
		if (args is not EvaluateJavaScriptAsyncRequest request)
			return;
		try
		{
			request.SetResult(handler.Web is { } web ? await web.EvaluateJavaScriptAsync(request.Script) ?? "" : "");
		}
		catch (Exception ex)
		{
			request.SetException(ex);
		}
	}
}

/// <summary>
/// HybridWebView: the app's page (HybridRoot/DefaultFile) in a host web view, with .NET MAUI's window.HybridWebView
/// bridge: raw messages both ways, InvokeJavaScriptAsync, EvaluateJavaScriptAsync and InvokeDotNet.
/// </summary>
public class HybridWebViewHandler : ImpellerViewHandler<IHybridWebView, ImpellerNativeViewHost>
{
	public static IPropertyMapper<IHybridWebView, HybridWebViewHandler> Mapper =
		new PropertyMapper<IHybridWebView, HybridWebViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IHybridWebView.HybridRoot)] = MapSource,
			[nameof(IHybridWebView.DefaultFile)] = MapSource,
		};

	public static CommandMapper<IHybridWebView, HybridWebViewHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(IHybridWebView.EvaluateJavaScriptAsync)] = MapEvaluateJavaScriptAsync,
		[nameof(IHybridWebView.InvokeJavaScriptAsync)] = MapInvokeJavaScriptAsync,
		[nameof(IHybridWebView.SendRawMessage)] = MapSendRawMessage,
	};

	public HybridWebViewHandler() : base(Mapper, CommandMapper)
	{
	}

	TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
	string? _source;

	IImpellerHybridWebView? Web => PlatformView.Native as IImpellerHybridWebView;

	protected override ImpellerNativeViewHost CreatePlatformView() => new() { Placeholder = "HybridWebView needs a host that can show web content over the canvas." };

	protected override void ConnectHandler(ImpellerNativeViewHost platformView)
	{
		base.ConnectHandler(platformView);
		var host = MauiContext?.Services.GetService(typeof(IImpellerWindowHost)) as IImpellerNativeViews;
		var web = host?.CreateHybridWebView();
		if (web is not null)
		{
			web.RawMessageReceived += OnRawMessage;
			web.InvokeDotNetRequested += OnInvokeDotNet;
		}
		platformView.Native = web;
	}

	protected override void DisconnectHandler(ImpellerNativeViewHost platformView)
	{
		if (platformView.Native is IImpellerHybridWebView web)
		{
			web.RawMessageReceived -= OnRawMessage;
			web.InvokeDotNetRequested -= OnInvokeDotNet;
			web.Dispose();
		}
		platformView.Native = null;
		base.DisconnectHandler(platformView);
	}

	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 300, double.IsFinite(heightConstraint) ? heightConstraint : 150);

	public static void MapSource(HybridWebViewHandler handler, IHybridWebView view)
	{
		if (handler.Web is not { } web)
			return;
		var root = (string.IsNullOrWhiteSpace(view.HybridRoot) ? "wwwroot" : view.HybridRoot).Trim('/', '\\');
		var file = (string.IsNullOrWhiteSpace(view.DefaultFile) ? "index.html" : view.DefaultFile).TrimStart('/', '\\');
		var source = $"{root}/{file}";
		if (source == handler._source)
			return;
		handler._source = source;
		if (handler._loaded.Task.IsCompleted)
			handler._loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_ = handler.LoadAsync(web, source);
	}

	async Task LoadAsync(IImpellerHybridWebView web, string source)
	{
		try
		{
			await web.LoadAsync(source);
			_loaded.TrySetResult();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("Loading the HybridWebView page", ex);
		}
	}

	static async void MapEvaluateJavaScriptAsync(HybridWebViewHandler handler, IHybridWebView view, object? args)
	{
		if (args is not EvaluateJavaScriptAsyncRequest request)
			return;
		try
		{
			await handler._loaded.Task;
			var json = handler.Web is { } web ? await web.EvaluateAsync(request.Script) : null;
			request.TrySetResult(json?.Trim('"')!);
		}
		catch (Exception ex)
		{
			request.TrySetException(ex);
		}
	}

	static async void MapInvokeJavaScriptAsync(HybridWebViewHandler handler, IHybridWebView view, object? args)
	{
		if (args is not HybridWebViewInvokeJavaScriptRequest request)
			return;
		try
		{
			var values = request.ParamValues ?? [];
			var arguments = new StringBuilder("[");
			for (var i = 0; i < values.Length; i++)
			{
				if (i > 0)
					arguments.Append(',');
				arguments.Append(values[i] is null ? "null" : JsonSerializer.Serialize(values[i], request.ParamJsonTypeInfos![i]!));
			}
			arguments.Append(']');
			await handler._loaded.Task;
			var json = handler.Web is { } web ? await web.InvokeAsync(request.MethodName, arguments.ToString()) : null;
			request.SetResult(json is null || request.ReturnTypeJsonTypeInfo is null ? null : JsonSerializer.Deserialize(json, request.ReturnTypeJsonTypeInfo));
		}
		catch (Exception ex)
		{
			request.SetException(ex);
		}
	}

	static async void MapSendRawMessage(HybridWebViewHandler handler, IHybridWebView view, object? args)
	{
		var message = args switch
		{
			HybridWebViewRawMessage raw => raw.Message ?? string.Empty,
			string text => text,
			_ => null,
		};
		if (message is null)
			return;
		try
		{
			await handler._loaded.Task;
			handler.Web?.SendRawMessage(message);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("HybridWebView.SendRawMessage", ex);
		}
	}

	void OnRawMessage(object? sender, string message) => CurrentView?.RawMessageReceived(message);

	// The body is .NET MAUI's { MethodName, ParamValues } request; the reply its { Result, IsJson, IsError, ... } result.
	async void OnInvokeDotNet(object? sender, (string Id, string Body) request)
	{
		string reply;
		try
		{
			var view = CurrentView ?? throw new InvalidOperationException("The HybridWebView has been disconnected.");
			using var document = JsonDocument.Parse(request.Body);
			var methodName = document.RootElement.GetProperty("MethodName").GetString()
				?? throw new InvalidOperationException("The invoke data did not provide a method name.");
			var paramValues = document.RootElement.TryGetProperty("ParamValues", out var values)
				? values.EnumerateArray().Select(v => v.GetString()!).ToArray()
				: null;
			var result = await view.Invoker.InvokeMethodAsync(methodName, paramValues);
			reply = Reply(writer =>
			{
				writer.WriteString("Result", result);
				writer.WriteBoolean("IsJson", result is not null);
				writer.WriteBoolean("IsError", false);
			});
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-impeller] HybridWebView InvokeDotNet failed: {ex}");
			reply = Reply(writer =>
			{
				writer.WriteBoolean("IsError", true);
				writer.WriteString("ErrorMessage", ex.Message);
				writer.WriteString("ErrorType", "Exception");
				writer.WriteString("ErrorStackTrace", ex.StackTrace);
			});
		}
		if (CurrentView is not null)
			Web?.InvokeResult(request.Id, reply);
	}

	static string Reply(Action<Utf8JsonWriter> write)
	{
		using var stream = new MemoryStream();
		using (var writer = new Utf8JsonWriter(stream))
		{
			writer.WriteStartObject();
			write(writer);
			writer.WriteEndObject();
		}
		return Encoding.UTF8.GetString(stream.ToArray());
	}
}
