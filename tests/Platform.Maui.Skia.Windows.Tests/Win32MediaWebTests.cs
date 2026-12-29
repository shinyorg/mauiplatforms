using System.Text.RegularExpressions;
using Microsoft.Maui.Platform.Win32;

namespace Platform.Maui.Skia.Windows.Tests;

/// <summary>
/// Every WebView2 vtable slot and interface id the Windows hosts call, counted again from WebView2.idl (the WebView2
/// SDK's, copied next to the tests): a wrong slot calls the wrong method and crashes only on Windows.
/// </summary>
public partial class WebView2AbiTests
{
	static readonly Lazy<Dictionary<string, (Guid Id, string Base, List<string> Methods)>> Interfaces = new(Parse);

	[GeneratedRegex(@"\[\s*uuid\(([0-9a-fA-F-]+)\)[^\]]*\]\s*interface\s+(\w+)\s*:\s*(\w+)\s*\{(.*?)\n\}", RegexOptions.Singleline)]
	private static partial Regex InterfacePattern();

	[GeneratedRegex(@"(\[(prop\w+)[^\]]*\]\s*)?HRESULT\s+(\w+)\s*\(")]
	private static partial Regex MethodPattern();

	static Dictionary<string, (Guid, string, List<string>)> Parse()
	{
		var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "WebView2.idl"));
		text = Regex.Replace(text, @"//.*", "");
		text = Regex.Replace(text, @"/\*.*?\*/", "", RegexOptions.Singleline);
		var result = new Dictionary<string, (Guid, string, List<string>)>();
		foreach (Match match in InterfacePattern().Matches(text))
		{
			var methods = match.Groups[4].Value.Split(';')
				.Select(m => MethodPattern().Match(Regex.Replace(m, @"\s+", " ")))
				.Where(m => m.Success)
				.Select(m => (m.Groups[2].Value switch { "propget" => "get_", "propput" => "put_", _ => "" }) + m.Groups[3].Value)
				.ToList();
			result[match.Groups[2].Value] = (new Guid(match.Groups[1].Value), match.Groups[3].Value, methods);
		}
		return result;
	}

	static List<string> Slots(string name)
	{
		if (name == "IUnknown")
			return ["QueryInterface", "AddRef", "Release"];
		var (_, baseName, methods) = Interfaces.Value[name];
		return [.. Slots(baseName), .. methods];
	}

	public static TheoryData<string, string, int> SlotCases => new()
	{
		{ "ICoreWebView2Environment", "CreateCoreWebView2Controller", WebView2Abi.Environment.CreateCoreWebView2Controller },
		{ "ICoreWebView2Controller", "put_IsVisible", WebView2Abi.Controller.put_IsVisible },
		{ "ICoreWebView2Controller", "put_Bounds", WebView2Abi.Controller.put_Bounds },
		{ "ICoreWebView2Controller", "put_ZoomFactor", WebView2Abi.Controller.put_ZoomFactor },
		{ "ICoreWebView2Controller", "MoveFocus", WebView2Abi.Controller.MoveFocus },
		{ "ICoreWebView2Controller", "NotifyParentWindowPositionChanged", WebView2Abi.Controller.NotifyParentWindowPositionChanged },
		{ "ICoreWebView2Controller", "Close", WebView2Abi.Controller.Close },
		{ "ICoreWebView2Controller", "get_CoreWebView2", WebView2Abi.Controller.get_CoreWebView2 },
		{ "ICoreWebView2", "get_Settings", WebView2Abi.WebView.get_Settings },
		{ "ICoreWebView2", "get_Source", WebView2Abi.WebView.get_Source },
		{ "ICoreWebView2", "Navigate", WebView2Abi.WebView.Navigate },
		{ "ICoreWebView2", "NavigateToString", WebView2Abi.WebView.NavigateToString },
		{ "ICoreWebView2", "add_NavigationCompleted", WebView2Abi.WebView.add_NavigationCompleted },
		{ "ICoreWebView2", "remove_NavigationCompleted", WebView2Abi.WebView.remove_NavigationCompleted },
		{ "ICoreWebView2", "AddScriptToExecuteOnDocumentCreated", WebView2Abi.WebView.AddScriptToExecuteOnDocumentCreated },
		{ "ICoreWebView2", "ExecuteScript", WebView2Abi.WebView.ExecuteScript },
		{ "ICoreWebView2", "CapturePreview", WebView2Abi.WebView.CapturePreview },
		{ "ICoreWebView2", "Reload", WebView2Abi.WebView.Reload },
		{ "ICoreWebView2", "PostWebMessageAsJson", WebView2Abi.WebView.PostWebMessageAsJson },
		{ "ICoreWebView2", "add_WebMessageReceived", WebView2Abi.WebView.add_WebMessageReceived },
		{ "ICoreWebView2", "remove_WebMessageReceived", WebView2Abi.WebView.remove_WebMessageReceived },
		{ "ICoreWebView2", "get_CanGoBack", WebView2Abi.WebView.get_CanGoBack },
		{ "ICoreWebView2", "get_CanGoForward", WebView2Abi.WebView.get_CanGoForward },
		{ "ICoreWebView2", "GoBack", WebView2Abi.WebView.GoBack },
		{ "ICoreWebView2", "GoForward", WebView2Abi.WebView.GoForward },
		{ "ICoreWebView2", "Stop", WebView2Abi.WebView.Stop },
		{ "ICoreWebView2_3", "SetVirtualHostNameToFolderMapping", WebView2Abi.WebView.SetVirtualHostNameToFolderMapping },
		{ "ICoreWebView2Settings", "put_IsWebMessageEnabled", WebView2Abi.Settings.put_IsWebMessageEnabled },
		{ "ICoreWebView2Settings", "put_IsStatusBarEnabled", WebView2Abi.Settings.put_IsStatusBarEnabled },
		{ "ICoreWebView2Settings", "put_AreDevToolsEnabled", WebView2Abi.Settings.put_AreDevToolsEnabled },
		{ "ICoreWebView2NavigationCompletedEventArgs", "get_IsSuccess", WebView2Abi.NavigationCompletedArgs.get_IsSuccess },
		{ "ICoreWebView2WebMessageReceivedEventArgs", "get_WebMessageAsJson", WebView2Abi.WebMessageArgs.get_WebMessageAsJson },
	};

	[Theory]
	[MemberData(nameof(SlotCases))]
	public void SlotMatchesTheIdl(string interfaceName, string method, int slot)
		=> Assert.Equal(method, Slots(interfaceName)[slot]);

	public static TheoryData<string, string> IdCases => new()
	{
		{ "ICoreWebView2Environment", WebView2Abi.IID_ICoreWebView2Environment.ToString() },
		{ "ICoreWebView2Controller", WebView2Abi.IID_ICoreWebView2Controller.ToString() },
		{ "ICoreWebView2", WebView2Abi.IID_ICoreWebView2.ToString() },
		{ "ICoreWebView2_3", WebView2Abi.IID_ICoreWebView2_3.ToString() },
		{ "ICoreWebView2Settings", WebView2Abi.IID_ICoreWebView2Settings.ToString() },
		{ "ICoreWebView2NavigationCompletedEventArgs", WebView2Abi.IID_ICoreWebView2NavigationCompletedEventArgs.ToString() },
		{ "ICoreWebView2WebMessageReceivedEventArgs", WebView2Abi.IID_ICoreWebView2WebMessageReceivedEventArgs.ToString() },
		{ "ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler", WebView2Abi.IID_EnvironmentCompletedHandler },
		{ "ICoreWebView2CreateCoreWebView2ControllerCompletedHandler", WebView2Abi.IID_ControllerCompletedHandler },
		{ "ICoreWebView2NavigationCompletedEventHandler", WebView2Abi.IID_NavigationCompletedEventHandler },
		{ "ICoreWebView2WebMessageReceivedEventHandler", WebView2Abi.IID_WebMessageReceivedEventHandler },
		{ "ICoreWebView2ExecuteScriptCompletedHandler", WebView2Abi.IID_ExecuteScriptCompletedHandler },
		{ "ICoreWebView2AddScriptToExecuteOnDocumentCreatedCompletedHandler", WebView2Abi.IID_AddScriptCompletedHandler },
		{ "ICoreWebView2CapturePreviewCompletedHandler", WebView2Abi.IID_CapturePreviewCompletedHandler },
	};

	[Theory]
	[MemberData(nameof(IdCases))]
	public void InterfaceIdMatchesTheIdl(string interfaceName, string id)
		=> Assert.Equal(Interfaces.Value[interfaceName].Id, new Guid(id));

	[Theory]
	[InlineData("ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler")]
	[InlineData("ICoreWebView2CreateCoreWebView2ControllerCompletedHandler")]
	[InlineData("ICoreWebView2NavigationCompletedEventHandler")]
	[InlineData("ICoreWebView2WebMessageReceivedEventHandler")]
	[InlineData("ICoreWebView2ExecuteScriptCompletedHandler")]
	[InlineData("ICoreWebView2AddScriptToExecuteOnDocumentCreatedCompletedHandler")]
	[InlineData("ICoreWebView2CapturePreviewCompletedHandler")]
	public void HandlersHaveOneMethodAfterIUnknown(string interfaceName)
	{
		// The hosts implement these as source-generated COM classes with exactly one method: Invoke.
		var (_, baseName, methods) = Interfaces.Value[interfaceName];
		Assert.Equal("IUnknown", baseName);
		Assert.Equal(["Invoke"], methods);
	}
}

/// <summary>The Media Foundation ABI's internal consistency and the players' and cameras' helpers.</summary>
public class MediaFoundationAbiTests
{
	[Fact]
	public void DerivedInterfacesFollowIMFAttributes()
	{
		// IMFAttributes has 30 methods after IUnknown's 3: its derived interfaces start at slot 33.
		Assert.Equal(33, MediaFoundationAbi.Attributes.Count);
		Assert.Equal(33, MediaFoundationAbi.Activate.ActivateObject);
		Assert.Equal(35, MediaFoundationAbi.Sample.GetSampleTime);
		Assert.Equal(36, MediaFoundationAbi.Sample.SetSampleTime);
		Assert.Equal(38, MediaFoundationAbi.Sample.SetSampleDuration);
		Assert.Equal(41, MediaFoundationAbi.Sample.ConvertToContiguousBuffer);
		Assert.Equal(42, MediaFoundationAbi.Sample.AddBuffer);
	}

	[Fact]
	public void MediaEngineSlotsAreInHeaderOrder()
	{
		// mfmediaengine.h: GetError first after IUnknown, OnVideoStreamTick last (42 methods).
		Assert.Equal(3, MediaFoundationAbi.Engine.GetError);
		Assert.Equal(MediaFoundationAbi.Engine.GetCurrentTime + 1, MediaFoundationAbi.Engine.SetCurrentTime);
		Assert.Equal(MediaFoundationAbi.Engine.Play + 1, MediaFoundationAbi.Engine.Pause);
		Assert.Equal(MediaFoundationAbi.Engine.Shutdown + 1, MediaFoundationAbi.Engine.TransferVideoFrame);
		Assert.Equal(44, MediaFoundationAbi.Engine.OnVideoStreamTick);
	}

	[Fact]
	public void VideoSubtypesAreFourCcGuids()
	{
		// MFVideoFormat_*: the format code in the first 32 bits of the MFMediaType base GUID.
		Assert.EndsWith("-0000-0010-8000-00aa00389b71", MediaFoundationAbi.MFVideoFormat_RGB32.ToString());
		Assert.StartsWith("00000016", MediaFoundationAbi.MFVideoFormat_RGB32.ToString());
		Assert.StartsWith("34363248", MediaFoundationAbi.MFVideoFormat_H264.ToString()); // 'H264' little-endian
		Assert.StartsWith("73646976", MediaFoundationAbi.MFMediaType_Video.ToString()); // 'vids'
	}

	[Theory]
	[InlineData(10u, nameof(WindowsMediaEventKind.Opened))]
	[InlineData(13u, nameof(WindowsMediaEventKind.Playing))]
	[InlineData(9u, nameof(WindowsMediaEventKind.Paused))]
	[InlineData(19u, nameof(WindowsMediaEventKind.Ended))]
	[InlineData(5u, nameof(WindowsMediaEventKind.Error))]
	[InlineData(21u, nameof(WindowsMediaEventKind.Duration))]
	[InlineData(12u, nameof(WindowsMediaEventKind.Buffering))]
	[InlineData(1005u, nameof(WindowsMediaEventKind.Buffering))]
	[InlineData(2u, nameof(WindowsMediaEventKind.Progress))]
	[InlineData(1000u, nameof(WindowsMediaEventKind.Size))]
	[InlineData(18u, nameof(WindowsMediaEventKind.None))]
	public void EngineEventsMap(uint code, string kind) => Assert.Equal(kind, WindowsMediaEvents.Map(code).ToString());

	[Fact]
	public void UnknownDurationsAreZero()
	{
		Assert.Equal(TimeSpan.Zero, WindowsMediaEvents.Seconds(double.NaN));
		Assert.Equal(TimeSpan.Zero, WindowsMediaEvents.Seconds(double.PositiveInfinity));
		Assert.Equal(TimeSpan.FromSeconds(12.5), WindowsMediaEvents.Seconds(12.5));
	}

	[Fact]
	public void ErrorCodesAreExplained()
	{
		Assert.Contains("isn't supported", WindowsMediaEvents.ErrorText(4, unchecked((int)0xC00D36C4)));
		Assert.Contains("0xC00D36C4", WindowsMediaEvents.ErrorText(4, unchecked((int)0xC00D36C4)));
		Assert.Contains("network", WindowsMediaEvents.ErrorText(2, 0));
	}

	[Fact]
	public void BufferedFractionUsesTheFurthestRange()
	{
		Assert.Equal(0.5, WindowsVideoPixels.BufferedFraction([(0, 2), (4, 5)], 10));
		Assert.Equal(0, WindowsVideoPixels.BufferedFraction([(0, 2)], double.NaN));
		Assert.Equal(1, WindowsVideoPixels.BufferedFraction([(0, 20)], 10));
	}

	[Fact]
	public void PackedAttributesRoundTrip()
	{
		var packed = WindowsVideoPixels.Pack(1280, 720);
		Assert.Equal((1280u, 720u), WindowsVideoPixels.Unpack(packed));
		Assert.Equal(1280ul << 32 | 720ul, packed);
	}

	[Fact]
	public void CopyOpaqueFlipsBottomUpRowsAndForcesAlpha()
	{
		// Two rows of one pixel, stored bottom-up: the top row is the second in memory, so the pitch is negative.
		byte[] source = [1, 2, 3, 0, 4, 5, 6, 0];
		var destination = new byte[8];
		WindowsVideoPixels.CopyOpaque(source, 4, -4, destination, 1, 2);
		Assert.Equal([4, 5, 6, 255, 1, 2, 3, 255], destination);
	}

	[Fact]
	public void CopyOpaqueSkipsRowPadding()
	{
		byte[] source = [1, 2, 3, 9, 99, 99, 99, 99, 4, 5, 6, 9, 99, 99, 99, 99];
		var destination = new byte[8];
		WindowsVideoPixels.CopyOpaque(source, 0, 8, destination, 1, 2);
		Assert.Equal([1, 2, 3, 255, 4, 5, 6, 255], destination);
	}

	[Fact]
	public void SwapRedBlueTurnsBgraIntoRgba()
	{
		byte[] pixels = [10, 20, 30, 255, 40, 50, 60, 128];
		WindowsVideoPixels.SwapRedBlue(pixels);
		Assert.Equal([30, 20, 10, 255, 60, 50, 40, 128], pixels);
	}
}

/// <summary>The HybridWebView bridge and WebView's URLs over WebView2.</summary>
public class WindowsWebBridgeTests
{
	[Theory]
	[InlineData("\"hello\"", "hello")]
	[InlineData("null", null)]
	[InlineData("42", "42")]
	[InlineData("{\"a\":1}", "{\"a\":1}")]
	[InlineData("\"{\\\"a\\\":1}\"", "{\"a\":1}")]
	[InlineData("", null)]
	[InlineData("not json", null)]
	public void ScriptResultsDecode(string json, string? expected) => Assert.Equal(expected, WindowsWebBridge.DecodeScriptResult(json));

	[Fact]
	public void BridgeMessagesParse()
	{
		var invoke = WindowsWebBridge.ParseMessage("{\"kind\":\"invoke\",\"id\":\"3\",\"body\":\"{\\\"MethodName\\\":\\\"Add\\\"}\"}");
		Assert.Equal(new WindowsWebMessage("invoke", "3", null, "{\"MethodName\":\"Add\"}", null, null), invoke);
		var raw = WindowsWebBridge.ParseMessage("{\"kind\":\"message\",\"message\":\"hi\"}");
		Assert.Equal("hi", raw?.Message);
		var result = WindowsWebBridge.ParseMessage("{\"kind\":\"result\",\"id\":\"invoke-1\",\"value\":null,\"error\":\"boom\"}");
		Assert.Equal(("invoke-1", (string?)null, "boom"), (result?.Id, result?.Value, result?.Error));
	}

	[Theory]
	[InlineData("\"a string\"")]
	[InlineData("[1,2]")]
	[InlineData("{\"id\":1}")]
	[InlineData("{\"noKind\":true}")]
	public void OtherMessagesAreIgnored(string json) => Assert.Null(WindowsWebBridge.ParseMessage(json));

	[Theory]
	[InlineData("hybrid/index.html", "hybrid", "https://0.0.0.1/index.html")]
	[InlineData("hybrid_root/sub/page.html", "hybrid_root", "https://0.0.0.1/sub/page.html")]
	[InlineData("index.html", "", "https://0.0.0.1/index.html")]
	public void HybridPagesAreServedFromTheirFolder(string pageUrl, string folder, string url)
	{
		var app = Path.Combine(Path.GetTempPath(), "app");
		var (actualFolder, actualUrl) = WindowsWebBridge.HybridPage(app, pageUrl);
		Assert.Equal(folder.Length == 0 ? app : Path.Combine(app, folder), actualFolder);
		Assert.Equal(url, actualUrl);
	}

	[Theory]
	[InlineData("https://dotnet.microsoft.com", true, "https://dotnet.microsoft.com")]
	[InlineData("web/index.html", true, "https://appfiles.maui.example/web/index.html")]
	[InlineData("web/my page.html", true, "https://appfiles.maui.example/web/my%20page.html")]
	[InlineData("missing.html", false, "missing.html")]
	public void AppFilesAreServedFromTheVirtualHost(string url, bool exists, string expected)
		=> Assert.Equal(expected, WindowsWebBridge.ResolveUrl(url, _ => exists));

	[Theory]
	[InlineData("<html><head><title>x</title></head><body/></html>", null, "<html><head><base href=\"https://appfiles.maui.example/\"><title>x</title></head><body/></html>")]
	[InlineData("<p>hi</p>", "web", "<base href=\"https://appfiles.maui.example/web/\"><p>hi</p>")]
	[InlineData("<p>hi</p>", "https://example.com/docs", "<base href=\"https://example.com/docs/\"><p>hi</p>")]
	public void HtmlGetsABase(string html, string? baseUrl, string expected)
		=> Assert.Equal(expected, WindowsWebBridge.HtmlWithBase(html, baseUrl));

	[Fact]
	public void ScriptsQuoteTheirArguments()
	{
		var script = WindowsWebBridge.InvokeScript("invoke-1", "window.add\"evil", "[1,2]");
		Assert.Contains("eval(\"window.add\\u0022evil\")", script);
		Assert.Contains("fn.apply(window, [1,2])", script);
		Assert.Contains("kind: 'result', id: \"invoke-1\"", script);
		Assert.Equal("window.__mauiHybridResolve(\"7\", \"{\\u0022IsJson\\u0022:true}\")", WindowsWebBridge.ResolveScript("7", "{\"IsJson\":true}"));
	}

	[Fact]
	public void TheBridgePostsThroughWebView2()
	{
		Assert.Contains("window.chrome.webview.postMessage", WindowsWebBridge.HybridBridgeScript);
		Assert.Contains("window.HybridWebView", WindowsWebBridge.HybridBridgeScript);
		Assert.Contains("__mauiHybridResolve", WindowsWebBridge.HybridBridgeScript);
	}
}
