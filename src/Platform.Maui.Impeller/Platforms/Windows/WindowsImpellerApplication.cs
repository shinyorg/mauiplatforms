using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Hosting;
using Microsoft.Maui.Platform.Impeller.Windows.Interop;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// Entry point for an Impeller-drawn MAUI app on Windows (plain Win32, no Windows App SDK). Subclass it, return your MauiApp
/// from CreateMauiApp, and call <see cref="Run{TApp}"/> from a <c>[STAThread]</c> Main.
/// </summary>
public abstract class WindowsImpellerApplication : ImpellerMauiApplication
{
	/// <summary>Runs the app on the calling thread (its UI thread); returns when the last window closes.</summary>
	public static int Run<TApp>(string[] args) where TApp : WindowsImpellerApplication, new()
	{
		WindowsPlatform.Initialize();
		var app = new TApp();
		try
		{
			app.Launch();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("Starting the app", ex);
			return 1;
		}
		return WindowsPlatform.RunMessageLoop();
	}

	void Launch()
	{
		ConfigureFonts();
		ImpellerImages.SyncAssetLoader = OpenAppFile;
		ImpellerFonts.AssetLoader = name => Task.FromResult(OpenAppFile(name));
		WindowsPlatform.SettingChanged += OnSettingChanged;
		WindowsAccessibilitySettings.Read();
		StartMaui();
	}

	protected override AppTheme InitialSystemTheme => WindowsTheme.Current;

	protected override IImpellerWindowHost CreateWindowHost(IWindow window) => new WindowsImpellerWindowHost(this, window);

	protected override void OnLastWindowClosed() => User32.PostQuitMessage(0);

	/// <summary>
	/// The system's fonts through DirectWrite, images through WIC, and Segoe UI (Segoe UI Variable on Windows 11) for
	/// text that sets no family. Snapshots draw off screen with the shared context, current on any surface.
	/// </summary>
	static void ConfigureFonts()
	{
		var provider = new WindowsFontProvider();
		ImpellerFonts.Provider ??= provider;
		ImpellerImaging.Codec ??= new WindowsImageCodec();
		ImpellerFonts.DefaultFamily = provider.HasFamily("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
		ImpellerGraphics.Rasterizer = static (picture, width, height) =>
		{
			Rendering.WindowsAngle.EnsureCurrent();
			return ImpellerGraphics.RasterizeOffscreen(picture, width, height);
		};
	}

	/// <summary>
	/// Files next to the executable, where the app's MauiImage, MauiFont and MauiAsset items are copied
	/// (buildTransitive/Platform.Maui.Impeller.Windows.targets), so images, fonts and package files load by name.
	/// </summary>
	internal static Stream? OpenAppFile(string name)
	{
		var path = Path.Combine(AppContext.BaseDirectory, name.Replace('/', Path.DirectorySeparatorChar));
		return File.Exists(path) ? File.OpenRead(path) : null;
	}

	void OnSettingChanged(string? area)
	{
		// "ImmersiveColorSet": the light/dark app mode changed.
		if (area == "ImmersiveColorSet")
			SetSystemTheme(WindowsTheme.Current);
		// Animation effects, contrast themes, transparency, text size and screen readers all broadcast WM_SETTINGCHANGE
		// (with an SPI or no area); reading them again is cheap and Update only raises Changed when one moved.
		WindowsAccessibilitySettings.Read();
	}
}

/// <summary>The light/dark app mode from the registry (Settings > Personalization > Colors).</summary>
static class WindowsTheme
{
	public static AppTheme Current
	{
		get
		{
			try
			{
				using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
				return key?.GetValue("AppsUseLightTheme") is int light && light == 0 ? AppTheme.Dark : AppTheme.Light;
			}
			catch (Exception)
			{
				return AppTheme.Light;
			}
		}
	}
}

/// <summary>
/// Process-wide Win32 state: DPI awareness, the window class, the UI thread's message loop, and a message-only window
/// that runs work posted to the UI thread (the dispatcher, the frame ticker).
/// </summary>
static unsafe class WindowsPlatform
{
	public const string WindowClassName = "PlatformMauiImpellerWindow";
	const string MessageClassName = "PlatformMauiImpellerMessages";
	const uint WM_DISPATCH = WinApi.WM_APP + 1;
	const uint WM_TICK = WinApi.WM_APP + 2;

	static nint s_messageWindow;
	static int s_uiThreadId;
	static readonly System.Collections.Concurrent.ConcurrentQueue<Action> s_queue = new();
	static int s_dispatchPosted;
	static int s_tickPosted;

	public static nint Instance { get; private set; }

	/// <summary>The UI thread's message-only window (posted work; the clipboard's owner when no window is given).</summary>
	public static nint MessageWindow => s_messageWindow;

	public static bool IsUiThread => Environment.CurrentManagedThreadId == s_uiThreadId;

	/// <summary>Whether the mouse arrives as WM_POINTER messages (EnableMouseInPointer), like touch and pen.</summary>
	public static bool MouseInPointer { get; private set; }

	/// <summary>WM_SETTINGCHANGE's area (lParam), for the theme.</summary>
	public static event Action<string?>? SettingChanged;

	/// <summary>Called on every frame-ticker pulse (at the display's refresh), on the UI thread.</summary>
	public static event Action? Tick;

	public static void Initialize()
	{
		if (Instance != 0)
			return;
		s_uiThreadId = Environment.CurrentManagedThreadId;
		Instance = Kernel32.GetModuleHandleW(null);

		// Per-monitor v2: the window gets WM_DPICHANGED and the non-client area scales; Windows 10 1703+.
		if (User32.SetProcessDpiAwarenessContext(WinApi.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2) == 0)
			User32.SetProcessDPIAware();
		// Mouse, touch and pen all as WM_POINTER (Windows 8+), so one code path handles them. Process-wide, before any window.
		MouseInPointer = User32.EnableMouseInPointer(1) != 0;

		s_icon = AppIcon();
		RegisterClass(WindowClassName, &WindowsImpellerWindowHost.WndProc, WinApi.CS_HREDRAW | WinApi.CS_VREDRAW | WinApi.CS_OWNDC);
		RegisterClass(MessageClassName, &MessageWndProc, 0);
		s_messageWindow = User32.CreateWindowExW(0, MessageClassName, null, 0, 0, 0, 0, 0, WinApi.HWND_MESSAGE, 0, Instance, 0);

		// await continuations in UI code come back to the UI thread, as on every other MAUI platform.
		SynchronizationContext.SetSynchronizationContext(new WindowsSynchronizationContext());
	}

	static void RegisterClass(string name, delegate* unmanaged<nint, uint, nint, nint, nint> wndProc, uint style)
	{
		fixed (char* className = name)
		{
			var wc = new WNDCLASSEXW
			{
				Size = (uint)sizeof(WNDCLASSEXW),
				Style = style,
				WndProc = wndProc,
				Instance = Instance,
				Icon = s_icon.Large,
				IconSmall = s_icon.Small,
				Cursor = User32.LoadCursorW(0, WinApi.IDC_ARROW),
				ClassName = className,
			};
			if (User32.RegisterClassExW(&wc) == 0)
				throw new InvalidOperationException($"RegisterClassEx({name}) failed: {Marshal.GetLastPInvokeError()}");
		}
	}

	static (nint Large, nint Small) s_icon;

	/// <summary>The executable's first icon (the project's ApplicationIcon), else the system's application icon.</summary>
	static (nint Large, nint Small) AppIcon()
	{
		nint large = 0;
		nint small = 0;
		if (Environment.ProcessPath is { } exe)
			Shell32.ExtractIconExW(exe, 0, &large, &small, 1);
		var fallback = User32.LoadIconW(0, WinApi.IDI_APPLICATION);
		return (large != 0 ? large : fallback, small != 0 ? small : large != 0 ? large : fallback);
	}

	public static int RunMessageLoop()
	{
		MSG msg;
		while (User32.GetMessageW(&msg, 0, 0, 0) > 0)
		{
			User32.TranslateMessage(&msg);
			User32.DispatchMessageW(&msg);
		}
		WindowsTicker.Shutdown();
		return (int)msg.WParam;
	}

	/// <summary>Runs <paramref name="action"/> on the UI thread, after the messages already queued.</summary>
	public static void Post(Action action)
	{
		s_queue.Enqueue(action);
		if (Interlocked.Exchange(ref s_dispatchPosted, 1) == 0)
			User32.PostMessageW(s_messageWindow, WM_DISPATCH, 0, 0);
	}

	/// <summary>From the ticker thread: one pending tick at most, so a busy UI thread never falls behind.</summary>
	public static void PostTick()
	{
		if (Interlocked.Exchange(ref s_tickPosted, 1) == 0)
			User32.PostMessageW(s_messageWindow, WM_TICK, 0, 0);
	}

	static void Drain()
	{
		Volatile.Write(ref s_dispatchPosted, 0);
		// Only what was queued before this pass: actions that queue more run on the next message.
		var count = s_queue.Count;
		while (count-- > 0 && s_queue.TryDequeue(out var action))
			Run(action);
	}

	static void Run(Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("dispatched action", ex);
		}
	}

	[UnmanagedCallersOnly]
	static nint MessageWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
	{
		try
		{
			switch (msg)
			{
				case WM_DISPATCH:
					Drain();
					return 0;
				case WM_TICK:
					Volatile.Write(ref s_tickPosted, 0);
					Tick?.Invoke();
					return 0;
			}
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("UI thread message", ex);
			return 0;
		}
		return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
	}

	/// <summary>Relays WM_SETTINGCHANGE (top-level windows get it, the message-only window doesn't).</summary>
	public static void OnSettingChange(nint lParam)
	{
		var area = lParam != 0 ? new string((char*)lParam) : null;
		SettingChanged?.Invoke(area);
	}
}

/// <summary>Async continuations captured on the UI thread run there again, through the dispatcher's queue.</summary>
sealed class WindowsSynchronizationContext : SynchronizationContext
{
	public override void Post(SendOrPostCallback d, object? state) => WindowsPlatform.Post(() => d(state));

	public override void Send(SendOrPostCallback d, object? state)
	{
		if (WindowsPlatform.IsUiThread)
		{
			d(state);
			return;
		}
		using var done = new ManualResetEventSlim();
		Exception? error = null;
		WindowsPlatform.Post(() =>
		{
			try
			{
				d(state);
			}
			catch (Exception ex)
			{
				error = ex;
			}
			finally
			{
				done.Set();
			}
		});
		done.Wait();
		if (error is not null)
			throw new InvalidOperationException("A callback sent to the UI thread failed.", error);
	}

	public override SynchronizationContext CreateCopy() => this;
}

public static class WindowsImpellerAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw every window with Impeller on Windows. Use instead of <c>UseMauiApp</c>. The app is created
	/// by <paramref name="createApp"/> (no reflection: nothing is activated by type).
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppImpellerWindows<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureImpellerBackend();
		builder.Services.TryAddSingleton<IAppInfo>(static _ => new WindowsAppInfo());
		// Announcements go to the window's accessibility bridge, then to Platform.Maui.Drawn.Essentials' platform
		// implementation when the app uses it (registered under this key).
		builder.Services.TryAddSingleton<Microsoft.Maui.Accessibility.ISemanticScreenReader>(static sp =>
			new Microsoft.Maui.Platform.Impeller.ImpellerSemanticScreenReader(sp.GetKeyedService<Microsoft.Maui.Accessibility.ISemanticScreenReader>("Platform.Maui.Drawn.Essentials")));
		// Screenshots are drawn off screen by this backend, so the host has them rather than the Essentials.
		builder.Services.TryAddSingleton<Microsoft.Maui.Media.IScreenshot>(static _ => new WindowsScreenshot());
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new WindowsDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new WindowsTicker());
		// MediaElement, VideoText and CameraView on Media Foundation.
		builder.Services.TryAddSingleton<Microsoft.Maui.Platform.Impeller.Media.IImpellerMediaPlatform>(static _ => new Media.WindowsMediaPlatform());
		return builder;
	}
}

sealed class WindowsDispatcherProvider : IDispatcherProvider
{
	readonly WindowsDispatcher _dispatcher = new();

	public IDispatcher? GetForCurrentThread() => WindowsPlatform.IsUiThread ? _dispatcher : null;
}

sealed class WindowsDispatcher : IDispatcher
{
	public bool IsDispatchRequired => !WindowsPlatform.IsUiThread;

	public bool Dispatch(Action action)
	{
		WindowsPlatform.Post(action);
		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action)
	{
		// A one-shot thread-pool timer that posts the action; the closure keeps the timer alive until it fires.
		Timer? timer = null;
		timer = new Timer(_ =>
		{
			timer?.Dispose();
			WindowsPlatform.Post(action);
		}, null, Timeout.Infinite, Timeout.Infinite);
		timer.Change(delay < TimeSpan.Zero ? TimeSpan.Zero : delay, Timeout.InfiniteTimeSpan);
		return true;
	}

	public IDispatcherTimer CreateTimer() => new WindowsDispatcherTimer();
}

sealed class WindowsDispatcherTimer : IDispatcherTimer
{
	Timer? _timer;
	int _generation;

	public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(16);
	public bool IsRepeating { get; set; } = true;
	public bool IsRunning => _timer is not null;
	public event EventHandler? Tick;

	public void Start()
	{
		Stop();
		var generation = ++_generation;
		var interval = Interval <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : Interval;
		_timer = new Timer(_ => WindowsPlatform.Post(() => OnTick(generation)), null, interval, IsRepeating ? interval : Timeout.InfiniteTimeSpan);
	}

	void OnTick(int generation)
	{
		// A tick posted before Stop (or a restart) is dropped.
		if (generation != _generation || _timer is null)
			return;
		if (!IsRepeating)
			Stop();
		Tick?.Invoke(this, EventArgs.Empty);
	}

	public void Stop()
	{
		_generation++;
		_timer?.Dispose();
		_timer = null;
	}
}

/// <summary>
/// Drives MAUI animations at the display's refresh: a background thread waits for each DWM composition (DwmFlush,
/// which returns once per vblank) and posts one tick to the UI thread. Without composition (DwmFlush fails, as on
/// a remote session) it sleeps a frame instead. It keeps running while the user drags a window edge or holds a menu
/// open, because those modal loops still dispatch posted messages.
/// </summary>
sealed class WindowsTicker : ImpellerTicker
{
	static Thread? s_thread;
	static volatile bool s_running;
	static volatile bool s_shutdown;
	static readonly AutoResetEvent s_wake = new(false);

	public WindowsTicker() => WindowsPlatform.Tick += () =>
	{
		if (s_running)
			Fire?.Invoke();
	};

	public override bool IsRunning => s_running;

	public override void Start()
	{
		s_running = true;
		if (s_thread is null)
		{
			s_thread = new Thread(Loop) { IsBackground = true, Name = "Maui Impeller frame ticker" };
			s_thread.Start();
		}
		s_wake.Set();
	}

	public override void Stop() => s_running = false;

	internal static void Shutdown()
	{
		s_shutdown = true;
		s_wake.Set();
	}

	static void Loop()
	{
		while (!s_shutdown)
		{
			if (!s_running)
				s_wake.WaitOne();
			else if (Dwmapi.DwmFlush() >= 0)
				WindowsPlatform.PostTick();
			else
			{
				Thread.Sleep(16);
				WindowsPlatform.PostTick();
			}
		}
	}
}

/// <summary>
/// The app's identity from MSBuild (ApplicationTitle, ApplicationId, ApplicationDisplayVersion, ApplicationVersion),
/// passed through runtimeconfig.json by buildTransitive/Platform.Maui.Impeller.Windows.targets: no assembly attributes.
/// </summary>
sealed class WindowsAppInfo : IAppInfo
{
	internal static string? Setting(string name) => Convert.ToString(AppContext.GetData("Platform.Maui.Impeller." + name), System.Globalization.CultureInfo.InvariantCulture) is { Length: > 0 } value ? value : null;

	internal static string ProcessName => Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "app";

	public string PackageName => Setting("ApplicationId") ?? ProcessName;
	public string Name => Setting("ApplicationTitle") ?? ProcessName;
	public string VersionString => Setting("ApplicationDisplayVersion") ?? "1.0";
	public Version Version => Version.TryParse(Setting("ApplicationDisplayVersion"), out var v) ? v : new Version(1, 0);
	public string BuildString => Setting("ApplicationVersion") ?? "1";
	public AppTheme RequestedTheme => WindowsTheme.Current;
	public AppPackagingModel PackagingModel => AppPackagingModel.Unpackaged;
	public LayoutDirection RequestedLayoutDirection
		=> System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;
	public void ShowSettingsUI() => Shell32.ShellExecuteW(0, "open", "ms-settings:", null, null, WinApi.SW_SHOWNORMAL);
}
