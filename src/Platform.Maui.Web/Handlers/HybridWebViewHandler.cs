using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web.Handlers;

/// <summary>
/// HybridWebView as a same-origin &lt;iframe&gt;. The page (<see cref="IHybridWebView.HybridRoot"/>/
/// <see cref="IHybridWebView.DefaultFile"/>) is the app's own Resources/Raw content, served from the site. Its
/// <c>_framework/hybridwebview.js</c> script is replaced by the backend's, which provides .NET MAUI's
/// <c>window.HybridWebView</c> API (<c>InvokeDotNet</c>, <c>SendRawMessage</c> and the
/// <c>HybridWebViewMessageReceived</c> event) over direct calls instead of a native message channel, so pages
/// written for the native platforms run unchanged.
/// </summary>
public class HybridWebViewHandler : WebElementHandler<IHybridWebView, WebElement>
{
	public static IPropertyMapper<IHybridWebView, HybridWebViewHandler> Mapper =
		new PropertyMapper<IHybridWebView, HybridWebViewHandler>(WebElementHandler.ViewMapper)
		{
			[nameof(IHybridWebView.HybridRoot)] = MapSource,
			[nameof(IHybridWebView.DefaultFile)] = MapSource,
		};

	public static CommandMapper<IHybridWebView, HybridWebViewHandler> CommandMapper = new(WebElementHandler.ViewCommandMapper)
	{
		[nameof(IHybridWebView.EvaluateJavaScriptAsync)] = MapEvaluateJavaScriptAsync,
		[nameof(IHybridWebView.InvokeJavaScriptAsync)] = MapInvokeJavaScriptAsync,
		[nameof(IHybridWebView.SendRawMessage)] = MapSendRawMessage,
	};

	// The page loads asynchronously; calls from .NET wait for it, as they do for a native web view.
	TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
	string? _source;

	public HybridWebViewHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override WebElement CreatePlatformView()
	{
		var frame = new WebElement("iframe", "maui-webview maui-hybridwebview");
		frame.SetAttribute("allow", "clipboard-write; fullscreen");
		return frame;
	}

	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
		Track(platformView.On("load", () => _loaded.TrySetResult()));
	}

	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 300, double.IsFinite(heightConstraint) ? heightConstraint : 150);

	public static void MapSource(HybridWebViewHandler handler, IHybridWebView webView)
	{
		var root = (string.IsNullOrWhiteSpace(webView.HybridRoot) ? "wwwroot" : webView.HybridRoot).Trim('/', '\\');
		var file = (string.IsNullOrWhiteSpace(webView.DefaultFile) ? "index.html" : webView.DefaultFile).TrimStart('/', '\\');
		var source = $"{root}/{file}";
		if (source == handler._source)
			return;

		handler._source = source;
		if (handler._loaded.Task.IsCompleted)
			handler._loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

		var baseUri = new Uri(WebMauiApplication.BaseUri);
		var pageUrl = new Uri(baseUri, source).ToString();
		var bridgeUrl = new Uri(baseUri, MauiWebAssets.MauiHybridwebviewJs).ToString();
		Dom.HybridLoad(handler.PlatformView.Js, pageUrl, bridgeUrl, handler.OnRawMessage, handler.OnInvokeDotNet)
			.FireAndForget("Loading the HybridWebView page");
	}

	public static async void MapEvaluateJavaScriptAsync(HybridWebViewHandler handler, IHybridWebView webView, object? args)
	{
		if (args is not EvaluateJavaScriptAsyncRequest request)
			return;

		try
		{
			await handler._loaded.Task;
			// Like the native platforms: the value as a string, with JSON string quotes removed; null when it has none.
			request.TrySetResult(Dom.HybridEvaluate(handler.PlatformView.Js, request.Script)?.Trim('"')!);
		}
		catch (Exception ex)
		{
			request.TrySetException(ex);
		}
	}

	public static async void MapInvokeJavaScriptAsync(HybridWebViewHandler handler, IHybridWebView webView, object? args)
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
			string? json;
			try
			{
				json = await Dom.HybridInvoke(handler.PlatformView.Js, request.MethodName, arguments.ToString());
			}
			catch (JSException ex)
			{
				// .NET MAUI's own HybridWebViewInvokeJavaScriptException is internal; keep its message format.
				throw new InvalidOperationException($"InvokeJavaScriptAsync threw an exception: {ex.Message}", ex);
			}

			request.SetResult(json is null || request.ReturnTypeJsonTypeInfo is null
				? null
				: JsonSerializer.Deserialize(json, request.ReturnTypeJsonTypeInfo));
		}
		catch (Exception ex)
		{
			request.SetException(ex);
		}
	}

	public static async void MapSendRawMessage(HybridWebViewHandler handler, IHybridWebView webView, object? args)
	{
		// HybridWebView sends a HybridWebViewRawMessage; accept a plain string too.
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
			Dom.HybridSendRaw(handler.PlatformView.Js, message);
		}
		catch (Exception ex)
		{
			WebMauiApplication.ReportUnhandledException("HybridWebView.SendRawMessage", ex);
		}
	}

	void OnRawMessage(string message)
	{
		WebSynchronizationContext.Install();
		CurrentView?.RawMessageReceived(message);
	}

	// window.HybridWebView.InvokeDotNet: the body is .NET MAUI's { MethodName, ParamValues } request, and the reply
	// its { Result, IsJson, IsError, ... } result, which the bridge script unpacks as .NET MAUI's own script does.
	async void OnInvokeDotNet(string id, string body)
	{
		WebSynchronizationContext.Install();
		string reply;
		try
		{
			var view = CurrentView ?? throw new InvalidOperationException("The HybridWebView has been disconnected.");
			using var request = JsonDocument.Parse(body);
			var methodName = request.RootElement.GetProperty("MethodName").GetString()
				?? throw new InvalidOperationException("The invoke data did not provide a method name.");
			var paramValues = request.RootElement.TryGetProperty("ParamValues", out var values)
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
			Console.Error.WriteLine($"[maui-web] HybridWebView InvokeDotNet failed: {ex}");
			reply = Reply(writer =>
			{
				writer.WriteBoolean("IsError", true);
				writer.WriteString("ErrorMessage", ex.Message);
				// The exception's kind without reflection (MAUI's native handlers send its type name).
				writer.WriteString("ErrorType", ErrorType(ex));
				writer.WriteString("ErrorStackTrace", ex.StackTrace);
			});
		}

		if (CurrentView is not null)
			Dom.HybridInvokeResult(PlatformView.Js, id, reply);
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

	static string ErrorType(Exception ex) => ex switch
	{
		ArgumentNullException => nameof(ArgumentNullException),
		ArgumentOutOfRangeException => nameof(ArgumentOutOfRangeException),
		ArgumentException => nameof(ArgumentException),
		ObjectDisposedException => nameof(ObjectDisposedException),
		InvalidOperationException => nameof(InvalidOperationException),
		NotSupportedException => nameof(NotSupportedException),
		NotImplementedException => nameof(NotImplementedException),
		NullReferenceException => nameof(NullReferenceException),
		FormatException => nameof(FormatException),
		KeyNotFoundException => nameof(KeyNotFoundException),
		IndexOutOfRangeException => nameof(IndexOutOfRangeException),
		TimeoutException => nameof(TimeoutException),
		OperationCanceledException => nameof(OperationCanceledException),
		UnauthorizedAccessException => nameof(UnauthorizedAccessException),
		System.Text.Json.JsonException => nameof(System.Text.Json.JsonException),
		IOException => nameof(IOException),
		_ => nameof(Exception),
	};
}
