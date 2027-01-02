// Compiled into each drawn backend's Windows host (Platform.Maui.Skia and Platform.Maui.Impeller, in their net11.0-windows builds) as an
// internal type; each host's web views (WindowsWebViews.cs) wrap it in its backend's native-view contracts.
using System.Runtime.InteropServices;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>
/// A WebView2 control over the drawn canvas: a clipping child window of the host's HWND, with the WebView2 controller
/// inside it placed so only the part its node's clipping ancestors show is visible. WebView2 is created asynchronously:
/// everything asked for before it's ready runs in order once it is. Created, called and disposed on the UI thread (an
/// STA with a message loop, as WebView2 requires); its callbacks arrive there too.
/// </summary>
sealed class WindowsWebView2 : IDisposable
{
	static Task<nint>? s_environment;
	static unsafe delegate* unmanaged[Stdcall]<char*, char*, nint, nint, int> s_createEnvironment;
	static unsafe delegate* unmanaged[Stdcall]<char*, char**, int> s_browserVersion;
	static bool? s_available;

	readonly nint _clip;
	readonly TaskCompletionSource<nint> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
	Task _chain = Task.CompletedTask;
	nint _controller;
	nint _webView;
	long _navigationToken;
	long _messageToken;
	NativeRect _lastClip;
	NativeRect _lastBounds;
	bool _shown;
	bool _disposed;

	/// <summary>A navigation finished: whether it succeeded and the page's URL.</summary>
	public event Action<bool, string?>? NavigationCompleted;

	/// <summary>A page posted a message (window.chrome.webview.postMessage): its JSON.</summary>
	public event Action<string>? WebMessageReceived;

	WindowsWebView2(nint parent)
	{
		_clip = Win32Windows.CreateClipWindow(parent);
		_ = CreateAsync();
	}

	/// <summary>A web view in <paramref name="parent"/>, or null when WebView2 isn't available (no loader or no runtime).</summary>
	public static WindowsWebView2? TryCreate(nint parent) => IsAvailable ? new WindowsWebView2(parent) : null;

	/// <summary>Whether the WebView2 loader is next to the app and a WebView2 runtime is installed (Windows 11 has one).</summary>
	public static bool IsAvailable => s_available ??= Probe();

	public (Rect Bounds, Rect Clip)? Placement { get; private set; }

	static unsafe bool Probe()
	{
		if (!OperatingSystem.IsWindows() || !LoadLoader())
			return false;
		char* version = null;
		var hr = s_browserVersion(null, &version);
		if (version != null)
			Marshal.FreeCoTaskMem((nint)version);
		if (hr < 0 || version == null)
			Log($"no WebView2 runtime is installed (0x{hr:X8}): web views show a placeholder.");
		return hr >= 0 && version != null;
	}

	static unsafe bool LoadLoader()
	{
		var rid = RuntimeInformation.ProcessArchitecture switch
		{
			Architecture.X64 => "win-x64",
			Architecture.Arm64 => "win-arm64",
			Architecture.X86 => "win-x86",
			_ => null,
		};
		var candidates = new List<string>();
		if (rid is not null)
			candidates.Add(Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native", "WebView2Loader.dll"));
		candidates.Add(Path.Combine(AppContext.BaseDirectory, "WebView2Loader.dll"));
		candidates.Add("WebView2Loader.dll");
		var handle = candidates.Where(c => !Path.IsPathRooted(c) || File.Exists(c)).Select(Load).FirstOrDefault(h => h != 0);
		if (handle == 0)
		{
			Log("WebView2Loader.dll wasn't found next to the app: web views show a placeholder.");
			return false;
		}
		if (!NativeLibrary.TryGetExport(handle, "CreateCoreWebView2EnvironmentWithOptions", out var create)
			|| !NativeLibrary.TryGetExport(handle, "GetAvailableCoreWebView2BrowserVersionString", out var version))
			return false;
		s_createEnvironment = (delegate* unmanaged[Stdcall]<char*, char*, nint, nint, int>)create;
		s_browserVersion = (delegate* unmanaged[Stdcall]<char*, char**, int>)version;
		return true;
	}

	static nint Load(string path) => NativeLibrary.TryLoad(path, out var handle) ? handle : 0;

	internal static void Log(string message) => Console.Error.WriteLine("[maui-webview2] " + message);

	/// <summary>The process's one environment, its user data in %LOCALAPPDATA%\&lt;app&gt;\WebView2 (the app's folder may be read-only).</summary>
	static unsafe Task<nint> Environment()
	{
		if (s_environment is { } existing)
			return existing;
		var result = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
		s_environment = result.Task;
		var name = System.Environment.ProcessPath is { } exe ? Path.GetFileNameWithoutExtension(exe) : "MauiApp";
		var userData = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), name, "WebView2");
		var handler = new WebView2EnvironmentCompleted((hr, environment) =>
		{
			if (hr < 0 || environment == 0)
			{
				result.TrySetException(new InvalidOperationException($"WebView2 couldn't start (0x{hr:X8})."));
				return;
			}
			// Borrowed: kept for the process's lifetime.
			Win32Com.AddRef(environment);
			result.TrySetResult(environment);
		});
		var pointer = Win32Com.Pointer(handler, new Guid(WebView2Abi.IID_EnvironmentCompletedHandler));
		int created;
		fixed (char* folder = userData)
			created = s_createEnvironment(null, folder, 0, pointer);
		Win32Com.Release(pointer);
		if (created < 0)
			result.TrySetException(new InvalidOperationException($"WebView2 couldn't start (0x{created:X8})."));
		return s_environment;
	}

	async Task CreateAsync()
	{
		try
		{
			var environment = await Environment();
			if (_disposed)
				return;
			var created = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
			var handler = new WebView2ControllerCompleted((hr, controller) =>
			{
				if (hr < 0 || controller == 0)
				{
					created.TrySetException(new InvalidOperationException($"The WebView2 controller couldn't be created (0x{hr:X8})."));
					return;
				}
				Win32Com.AddRef(controller);
				created.TrySetResult(controller);
			});
			var pointer = Win32Com.Pointer(handler, new Guid(WebView2Abi.IID_ControllerCompletedHandler));
			var hr = Win32Com.Call(environment, WebView2Abi.Environment.CreateCoreWebView2Controller, _clip, pointer);
			Win32Com.Release(pointer);
			if (hr < 0)
				throw new InvalidOperationException($"The WebView2 controller couldn't be created (0x{hr:X8}).");
			var controllerPointer = await created.Task;
			if (_disposed)
			{
				Win32Com.Call(controllerPointer, WebView2Abi.Controller.Close);
				Win32Com.Release(controllerPointer);
				return;
			}
			_controller = controllerPointer;
			_webView = Win32Com.GetPointer(_controller, WebView2Abi.Controller.get_CoreWebView2);
			Configure();
			ApplyPlacement();
			_ready.TrySetResult(_webView);
		}
		catch (Exception ex)
		{
			Log(ex.Message);
			_ready.TrySetException(ex);
		}
	}

	void Configure()
	{
		var settings = Win32Com.GetPointer(_webView, WebView2Abi.WebView.get_Settings);
		if (settings != 0)
		{
			Win32Com.Call(settings, WebView2Abi.Settings.put_IsStatusBarEnabled, 0);
			Win32Com.Call(settings, WebView2Abi.Settings.put_IsWebMessageEnabled, 1);
			Win32Com.Release(settings);
		}

		var navigation = new WebView2NavigationCompleted(args =>
		{
			var success = Win32Com.GetBool(args, WebView2Abi.NavigationCompletedArgs.get_IsSuccess);
			NavigationCompleted?.Invoke(success, Source);
		});
		var navigationPointer = Win32Com.Pointer(navigation, new Guid(WebView2Abi.IID_NavigationCompletedEventHandler));
		_navigationToken = Win32Com.AddHandler(_webView, WebView2Abi.WebView.add_NavigationCompleted, navigationPointer);
		Win32Com.Release(navigationPointer);

		var messages = new WebView2WebMessageReceived(args =>
		{
			if (Win32Com.GetString(args, WebView2Abi.WebMessageArgs.get_WebMessageAsJson) is { } json)
				WebMessageReceived?.Invoke(json);
		});
		var messagesPointer = Win32Com.Pointer(messages, new Guid(WebView2Abi.IID_WebMessageReceivedEventHandler));
		_messageToken = Win32Com.AddHandler(_webView, WebView2Abi.WebView.add_WebMessageReceived, messagesPointer);
		Win32Com.Release(messagesPointer);
	}

	/// <summary>The page's URL, or null before WebView2 is ready.</summary>
	public string? Source => _webView == 0 ? null : Win32Com.GetString(_webView, WebView2Abi.WebView.get_Source);

	/// <summary>Runs <paramref name="operation"/> once WebView2 is ready, after everything asked for before it.</summary>
	Task Enqueue(Func<nint, Task> operation)
	{
		var task = RunAfter(_chain, operation);
		_chain = task;
		return task;
	}

	async Task RunAfter(Task previous, Func<nint, Task> operation)
	{
		try
		{
			await previous;
		}
		catch (Exception)
		{
			// One failed operation doesn't stop the ones after it.
		}
		var webView = await _ready.Task;
		if (!_disposed)
			await operation(webView);
	}

	void Run(Action<nint> operation)
		=> _ = Enqueue(webView =>
		{
			operation(webView);
			return Task.CompletedTask;
		});

	public void Navigate(string url) => Run(w => Win32Com.Call(w, WebView2Abi.WebView.Navigate, url));

	public void NavigateToString(string html) => Run(w => Win32Com.Call(w, WebView2Abi.WebView.NavigateToString, html));

	public void GoBack() => Run(w => Win32Com.Call(w, WebView2Abi.WebView.GoBack));

	public void GoForward() => Run(w => Win32Com.Call(w, WebView2Abi.WebView.GoForward));

	public void Reload() => Run(w => Win32Com.Call(w, WebView2Abi.WebView.Reload));

	public void PostWebMessageAsJson(string json) => Run(w => Win32Com.Call(w, WebView2Abi.WebView.PostWebMessageAsJson, json));

	/// <summary>Serves <paramref name="folder"/> at https://<paramref name="host"/>/ (ICoreWebView2_3, WebView2 runtime 1.0.864+).</summary>
	public unsafe void MapFolder(string host, string folder) => Run(w =>
	{
		if (Win32Com.QueryInterface(w, WebView2Abi.IID_ICoreWebView2_3, out var webView3) < 0 || webView3 == 0)
		{
			Log("the WebView2 runtime is too old to serve app files (needs ICoreWebView2_3).");
			return;
		}
		fixed (char* hostName = host)
		fixed (char* folderPath = folder)
			((delegate* unmanaged[Stdcall]<nint, char*, char*, int, int>)Win32Com.Slot(webView3, WebView2Abi.WebView.SetVirtualHostNameToFolderMapping))(webView3, hostName, folderPath, WebView2Abi.HostResourceAccessDenyCors);
		Win32Com.Release(webView3);
	});

	/// <summary>Runs <paramref name="script"/> at the start of every document from the next navigation on.</summary>
	public Task AddStartupScriptAsync(string script) => Enqueue(w =>
	{
		var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var handler = new WebView2AddScriptCompleted(_ => done.TrySetResult());
		var pointer = Win32Com.Pointer(handler, new Guid(WebView2Abi.IID_AddScriptCompletedHandler));
		var hr = Win32Com.Call(w, WebView2Abi.WebView.AddScriptToExecuteOnDocumentCreated, script, pointer);
		Win32Com.Release(pointer);
		if (hr < 0)
			done.TrySetResult();
		return done.Task;
	});

	/// <summary>The script's value as JSON (WebView2's ExecuteScript), or null when it fails.</summary>
	public Task<string?> ExecuteScriptAsync(string script)
	{
		var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		_ = Enqueue(w =>
		{
			var handler = new WebView2ExecuteScriptCompleted((hr, json) => result.TrySetResult(hr < 0 ? null : json));
			var pointer = Win32Com.Pointer(handler, new Guid(WebView2Abi.IID_ExecuteScriptCompletedHandler));
			var hr = Win32Com.Call(w, WebView2Abi.WebView.ExecuteScript, script, pointer);
			Win32Com.Release(pointer);
			if (hr < 0)
				result.TrySetResult(null);
			return result.Task;
		}).ContinueWith(t => result.TrySetResult(null), TaskScheduler.Default);
		return result.Task;
	}

	/// <summary>What the view shows, as a PNG (WebView2's CapturePreview), or null.</summary>
	public unsafe Task<byte[]?> CapturePngAsync()
	{
		var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
		if (_webView == 0 || Placement is null)
		{
			result.SetResult(null);
			return result.Task;
		}
		nint stream = 0;
		if (Win32Com.CreateStreamOnHGlobal(0, 1, &stream) < 0 || stream == 0)
		{
			result.SetResult(null);
			return result.Task;
		}
		var captured = stream;
		var handler = new WebView2CapturePreviewCompleted(hr =>
		{
			result.TrySetResult(hr < 0 ? null : Win32Com.ReadHGlobalStream(captured));
			Win32Com.Release(captured);
		});
		var pointer = Win32Com.Pointer(handler, new Guid(WebView2Abi.IID_CapturePreviewCompletedHandler));
		var started = ((delegate* unmanaged[Stdcall]<nint, int, nint, nint, int>)Win32Com.Slot(_webView, WebView2Abi.WebView.CapturePreview))(_webView, WebView2Abi.CapturePng, stream, pointer);
		Win32Com.Release(pointer);
		if (started < 0)
		{
			Win32Com.Release(stream);
			result.TrySetResult(null);
		}
		return result.Task;
	}

	/// <summary>
	/// Places the view at <paramref name="bounds"/>, showing only <paramref name="clip"/> (window units, converted with
	/// <paramref name="scale"/> pixels per unit), or hides it. Unchanged placements cost nothing (this runs every frame).
	/// </summary>
	public void Place(Rect bounds, Rect clip, bool visible, double scale)
	{
		if (_disposed)
			return;
		Placement = visible ? (bounds, clip) : null;
		if (!visible)
		{
			if (_shown)
			{
				_shown = false;
				Win32Windows.Hide(_clip);
				if (_controller != 0)
					Win32Com.Call(_controller, WebView2Abi.Controller.put_IsVisible, 0);
			}
			return;
		}
		var clipPixels = Pixels(clip, scale);
		var boundsPixels = new NativeRect(
			(int)Math.Round((bounds.X - clip.X) * scale), (int)Math.Round((bounds.Y - clip.Y) * scale),
			(int)Math.Round(bounds.Width * scale), (int)Math.Round(bounds.Height * scale));
		if (_shown && Same(clipPixels, _lastClip) && Same(boundsPixels, _lastBounds))
			return;
		_shown = true;
		_lastClip = clipPixels;
		_lastBounds = boundsPixels;
		Win32Windows.Show(_clip, clipPixels);
		ApplyPlacement();
	}

	unsafe void ApplyPlacement()
	{
		if (_controller == 0)
			return;
		((delegate* unmanaged[Stdcall]<nint, NativeRect, int>)Win32Com.Slot(_controller, WebView2Abi.Controller.put_Bounds))(_controller, _lastBounds);
		Win32Com.Call(_controller, WebView2Abi.Controller.put_IsVisible, _shown ? 1 : 0);
		Win32Com.Call(_controller, WebView2Abi.Controller.NotifyParentWindowPositionChanged);
	}

	static NativeRect Pixels(Rect rect, double scale)
	{
		var left = (int)Math.Round(rect.X * scale);
		var top = (int)Math.Round(rect.Y * scale);
		return new NativeRect(left, top, (int)Math.Round(rect.Right * scale) - left, (int)Math.Round(rect.Bottom * scale) - top);
	}

	static bool Same(NativeRect a, NativeRect b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		if (_webView != 0)
		{
			Win32Com.RemoveHandler(_webView, WebView2Abi.WebView.remove_NavigationCompleted, _navigationToken);
			Win32Com.RemoveHandler(_webView, WebView2Abi.WebView.remove_WebMessageReceived, _messageToken);
			Win32Com.Release(_webView);
			_webView = 0;
		}
		if (_controller != 0)
		{
			Win32Com.Call(_controller, WebView2Abi.Controller.Close);
			Win32Com.Release(_controller);
			_controller = 0;
		}
		Win32Windows.Destroy(_clip);
		_ready.TrySetCanceled();
	}
}
