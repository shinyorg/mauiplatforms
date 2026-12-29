// Compiled into each drawn backend's Windows host as an internal type.
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Microsoft.Maui.Platform.Win32;

// WebView2's completion and event handlers, implemented by the hosts as source-generated COM classes (each one method
// after IUnknown's, so the generated vtables match WebView2.idl). Pointers WebView2 passes in are borrowed.

[GeneratedComInterface, Guid(WebView2Abi.IID_EnvironmentCompletedHandler)]
partial interface IWebView2EnvironmentCompletedHandler
{
	[PreserveSig]
	int Invoke(int errorCode, nint environment);
}

[GeneratedComInterface, Guid(WebView2Abi.IID_ControllerCompletedHandler)]
partial interface IWebView2ControllerCompletedHandler
{
	[PreserveSig]
	int Invoke(int errorCode, nint controller);
}

[GeneratedComInterface, Guid(WebView2Abi.IID_NavigationCompletedEventHandler)]
partial interface IWebView2NavigationCompletedHandler
{
	[PreserveSig]
	int Invoke(nint sender, nint args);
}

[GeneratedComInterface, Guid(WebView2Abi.IID_WebMessageReceivedEventHandler)]
partial interface IWebView2WebMessageReceivedHandler
{
	[PreserveSig]
	int Invoke(nint sender, nint args);
}

[GeneratedComInterface, Guid(WebView2Abi.IID_ExecuteScriptCompletedHandler)]
partial interface IWebView2ExecuteScriptCompletedHandler
{
	[PreserveSig]
	int Invoke(int errorCode, nint resultJson);
}

[GeneratedComInterface, Guid(WebView2Abi.IID_AddScriptCompletedHandler)]
partial interface IWebView2AddScriptCompletedHandler
{
	[PreserveSig]
	int Invoke(int errorCode, nint id);
}

[GeneratedComInterface, Guid(WebView2Abi.IID_CapturePreviewCompletedHandler)]
partial interface IWebView2CapturePreviewCompletedHandler
{
	[PreserveSig]
	int Invoke(int errorCode);
}

[GeneratedComClass]
sealed partial class WebView2EnvironmentCompleted(Action<int, nint> callback) : IWebView2EnvironmentCompletedHandler
{
	public int Invoke(int errorCode, nint environment)
	{
		callback(errorCode, environment);
		return 0;
	}
}

[GeneratedComClass]
sealed partial class WebView2ControllerCompleted(Action<int, nint> callback) : IWebView2ControllerCompletedHandler
{
	public int Invoke(int errorCode, nint controller)
	{
		callback(errorCode, controller);
		return 0;
	}
}

[GeneratedComClass]
sealed partial class WebView2NavigationCompleted(Action<nint> callback) : IWebView2NavigationCompletedHandler
{
	public int Invoke(nint sender, nint args)
	{
		callback(args);
		return 0;
	}
}

[GeneratedComClass]
sealed partial class WebView2WebMessageReceived(Action<nint> callback) : IWebView2WebMessageReceivedHandler
{
	public int Invoke(nint sender, nint args)
	{
		callback(args);
		return 0;
	}
}

[GeneratedComClass]
sealed partial class WebView2ExecuteScriptCompleted(Action<int, string?> callback) : IWebView2ExecuteScriptCompletedHandler
{
	public int Invoke(int errorCode, nint resultJson)
	{
		callback(errorCode, resultJson == 0 ? null : Marshal.PtrToStringUni(resultJson));
		return 0;
	}
}

[GeneratedComClass]
sealed partial class WebView2AddScriptCompleted(Action<int> callback) : IWebView2AddScriptCompletedHandler
{
	public int Invoke(int errorCode, nint id)
	{
		callback(errorCode);
		return 0;
	}
}

[GeneratedComClass]
sealed partial class WebView2CapturePreviewCompleted(Action<int> callback) : IWebView2CapturePreviewCompletedHandler
{
	public int Invoke(int errorCode)
	{
		callback(errorCode);
		return 0;
	}
}
