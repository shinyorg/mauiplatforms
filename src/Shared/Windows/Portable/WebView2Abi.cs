// Compiled into each drawn backend's Windows host (Platform.Maui.Skia and Platform.Maui.Impeller, in their net11.0-windows builds) as an
// internal type, and into the Skia Windows tests, which check every slot and IID against WebView2.idl from the
// Microsoft.Web.WebView2 package.
namespace Microsoft.Maui.Platform.Win32;

/// <summary>
/// The WebView2 COM ABI the hosts call through raw vtable slots: interface IDs and slot numbers, counted from
/// WebView2.idl (0-2 are IUnknown's; each interface's methods follow its base's in declaration order, a property's get
/// and put as they are declared).
/// </summary>
static class WebView2Abi
{
	public static readonly Guid IID_ICoreWebView2Environment = new("b96d755e-0319-4e92-a296-23436f46a1fc");
	public static readonly Guid IID_ICoreWebView2Controller = new("4d00c0d1-9434-4eb6-8078-8697a560334f");
	public static readonly Guid IID_ICoreWebView2 = new("76eceacb-0462-4d94-ac83-423a6793775e");
	public static readonly Guid IID_ICoreWebView2_3 = new("A0D6DF20-3B92-416D-AA0C-437A9C727857");
	public static readonly Guid IID_ICoreWebView2Settings = new("e562e4f0-d7fa-43ac-8d71-c05150499f00");
	public static readonly Guid IID_ICoreWebView2NavigationCompletedEventArgs = new("30d68b7d-20d9-4752-a9ca-ec8448fbb5c1");
	public static readonly Guid IID_ICoreWebView2WebMessageReceivedEventArgs = new("0f99a40c-e962-4207-9e92-e3d542eff849");

	// The handlers the hosts implement.
	public const string IID_EnvironmentCompletedHandler = "4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d";
	public const string IID_ControllerCompletedHandler = "6c4819f3-c9b7-4260-8127-c9f5bde7f68c";
	public const string IID_NavigationCompletedEventHandler = "d33a35bf-1c49-4f98-93ab-006e0533fe1c";
	public const string IID_WebMessageReceivedEventHandler = "57213f19-00e6-49fa-8e07-898ea01ecbd2";
	public const string IID_ExecuteScriptCompletedHandler = "49511172-cc67-4bca-9923-137112f4c4cc";
	public const string IID_AddScriptCompletedHandler = "b99369f3-9b11-47b5-bc6f-8e7895fcea17";
	public const string IID_CapturePreviewCompletedHandler = "697e05e9-3d8f-45fa-96f4-8ffe1ededaf5";

	/// <summary>ICoreWebView2Environment.</summary>
	public static class Environment
	{
		public const int CreateCoreWebView2Controller = 3;
	}

	/// <summary>ICoreWebView2Controller.</summary>
	public static class Controller
	{
		public const int put_IsVisible = 4;
		public const int put_Bounds = 6;
		public const int put_ZoomFactor = 8;
		public const int MoveFocus = 12;
		public const int NotifyParentWindowPositionChanged = 23;
		public const int Close = 24;
		public const int get_CoreWebView2 = 25;
	}

	/// <summary>ICoreWebView2, and ICoreWebView2_3 (which extends it through ICoreWebView2_2).</summary>
	public static class WebView
	{
		public const int get_Settings = 3;
		public const int get_Source = 4;
		public const int Navigate = 5;
		public const int NavigateToString = 6;
		public const int add_NavigationCompleted = 15;
		public const int remove_NavigationCompleted = 16;
		public const int AddScriptToExecuteOnDocumentCreated = 27;
		public const int ExecuteScript = 29;
		public const int CapturePreview = 30;
		public const int Reload = 31;
		public const int PostWebMessageAsJson = 32;
		public const int add_WebMessageReceived = 34;
		public const int remove_WebMessageReceived = 35;
		public const int get_CanGoBack = 38;
		public const int get_CanGoForward = 39;
		public const int GoBack = 40;
		public const int GoForward = 41;
		public const int Stop = 43;
		// ICoreWebView2_3.
		public const int SetVirtualHostNameToFolderMapping = 71;
	}

	/// <summary>ICoreWebView2Settings.</summary>
	public static class Settings
	{
		public const int put_IsWebMessageEnabled = 6;
		public const int put_AreDevToolsEnabled = 12;
		public const int put_IsStatusBarEnabled = 10;
	}

	/// <summary>ICoreWebView2NavigationCompletedEventArgs.</summary>
	public static class NavigationCompletedArgs
	{
		public const int get_IsSuccess = 3;
	}

	/// <summary>ICoreWebView2WebMessageReceivedEventArgs.</summary>
	public static class WebMessageArgs
	{
		public const int get_WebMessageAsJson = 4;
	}

	/// <summary>
	/// COREWEBVIEW2_HOST_RESOURCE_ACCESS_KIND_DENY_CORS: the mapped folder's files load as pages and subresources
	/// (images, styles, scripts) and through same-origin requests, but other origins can't read them with fetch: a web
	/// page shown in a WebView can't read the app's files.
	/// </summary>
	public const int HostResourceAccessDenyCors = 2;

	/// <summary>COREWEBVIEW2_CAPTURE_PREVIEW_IMAGE_FORMAT_PNG.</summary>
	public const int CapturePng = 0;

	/// <summary>COREWEBVIEW2_MOVE_FOCUS_REASON_PROGRAMMATIC.</summary>
	public const int MoveFocusProgrammatic = 0;
}
