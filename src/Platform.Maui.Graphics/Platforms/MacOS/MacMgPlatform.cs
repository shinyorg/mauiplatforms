using AppKit;
using CoreFoundation;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Controls;
using Microsoft.Maui.Platform.MauiGraphics.Hosting;

namespace Microsoft.Maui.Platform.MauiGraphics.MacOS;

/// <summary>
/// Entry point for a Mg-drawn MAUI app on macOS. Subclass it, return your MauiApp from CreateMauiApp, and call
/// <see cref="Run{TApp}"/> from Main.
/// </summary>
public abstract class MacMgApplication : MgMauiApplication
{
	AppDelegate? _delegate;

	/// <summary>Starts AppKit and MAUI; returns when the app quits.</summary>
	public static void Run<TApp>(string[] args) where TApp : MacMgApplication, new()
	{
		NSApplication.Init();
		var app = new TApp();
		app._delegate = new AppDelegate(app);
		NSApplication.SharedApplication.Delegate = app._delegate;
		NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Regular;
		NSApplication.Main(args);
	}

	internal void Launch()
	{
		ConfigureFonts();
		MgImages.SyncAssetLoader = OpenBundleResource;
		// MauiFont files sit in the bundle's Resources, not next to the executable.
		MgFonts.AssetLoader = name => Task.FromResult(OpenBundleResource(name));
		MacAccessibilitySettings.Start();
		StartMaui();
		ObserveTheme();
		BuildMainMenu();
		if (!MacDebug.NoActivate)
			NSApplication.SharedApplication.ActivateIgnoringOtherApps(true);
	}

	protected override AppTheme InitialSystemTheme => MacTheme.Current;

	protected override IMgWindowHost CreateWindowHost(IWindow window) => new MacMgWindowHost(this, window);

	protected override void OnLastWindowClosed() => NSApplication.SharedApplication.Terminate(NSApplication.SharedApplication);

	/// <summary>
	/// The Metal context, CoreText fonts (San Francisco for text that sets no family) and ImageIO codecs, and
	/// CoreText's text metrics: a font's own
	/// size-specific tracking, and a LineHeight's extra space above the text.
	/// </summary>
	static void ConfigureFonts()
	{
		Apple.AppleMgGraphics.Configure();
		MgFonts.DefaultFamily = ".AppleSystemUIFont";
		MgFonts.ApplyTrackingTables = true;
		MgFonts.ExtraLineHeightAbove = true;
	}

	/// <summary>Files from the app bundle's Resources folder, where MauiImage and MauiAsset items are copied.</summary>
	static Stream? OpenBundleResource(string name)
	{
		var path = NSBundle.MainBundle.PathForResource(Path.GetFileNameWithoutExtension(name), Path.GetExtension(name).TrimStart('.'));
		return path is not null && File.Exists(path) ? File.OpenRead(path) : null;
	}

	IDisposable? _themeObserver;

	void ObserveTheme()
	{
		_themeObserver = NSApplication.SharedApplication.AddObserver("effectiveAppearance", NSKeyValueObservingOptions.New,
			_ => SetSystemTheme(MacTheme.Current));
	}

	/// <summary>The standard app menu (Quit, Hide) and the Edit menu, so ⌘Q and the system text shortcuts work.</summary>
	static void BuildMainMenu() => SetMainMenu([]);

	/// <summary>The menu bar: the app menu (Hide, Quit), then <paramref name="items"/> (the key window's MenuBarItems).</summary>
	internal static void SetMainMenu(IEnumerable<NSMenuItem> items)
	{
		// The app's display name (CFBundleDisplayName, else CFBundleName), as the system shows it in the Dock.
		var name = NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleDisplayName")?.ToString() is { Length: > 0 } display
			? display
			: NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleName")?.ToString() ?? NSProcessInfo.ProcessInfo.ProcessName;
		var menu = new NSMenu { AutoEnablesItems = false };
		var appItem = new NSMenuItem();
		menu.AddItem(appItem);
		var appMenu = new NSMenu();
		appMenu.AddItem(new NSMenuItem($"Hide {name}", new ObjCRuntime.Selector("hide:"), "h"));
		appMenu.AddItem(NSMenuItem.SeparatorItem);
		appMenu.AddItem(new NSMenuItem($"Quit {name}", new ObjCRuntime.Selector("terminate:"), "q"));
		appItem.Submenu = appMenu;
		foreach (var item in items)
			menu.AddItem(item);
		NSApplication.SharedApplication.MainMenu = menu;
	}

	sealed class AppDelegate(MacMgApplication app) : NSApplicationDelegate
	{
		// AppKit swallows exceptions thrown from its callbacks, which would leave a running app with no window and no
		// word why: report a failed start and quit.
		public override void DidFinishLaunching(NSNotification notification)
		{
			try
			{
				app.Launch();
			}
			catch (Exception ex)
			{
				MgDiagnostics.ReportUnhandled("Starting the app", ex);
				Environment.Exit(1);
			}
		}

		public override bool ApplicationShouldTerminateAfterLastWindowClosed(NSApplication sender) => true;

		public override void DidHide(NSNotification notification) => app.OnStopped();

		public override void DidUnhide(NSNotification notification) => app.OnResumed();
	}
}

internal static class MacTheme
{
	public static AppTheme Current
	{
		get
		{
			var name = NSApplication.SharedApplication.EffectiveAppearance.FindBestMatch([NSAppearance.NameAqua, NSAppearance.NameDarkAqua]);
			return name == NSAppearance.NameDarkAqua ? AppTheme.Dark : AppTheme.Light;
		}
	}
}

public static class MacMgAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw every window with Mg on macOS. Use instead of <c>UseMauiApp</c>. The app is created by
	/// <paramref name="createApp"/> (no reflection: nothing is activated by type).
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppMgMacOS<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureMgBackend();
		builder.Services.TryAddSingleton<IAppInfo>(static _ => new MacAppInfo());
		// Announcements go to the window's accessibility bridge, then to Platform.Maui.Drawn.Essentials' platform
		// implementation when the app uses it (registered under this key).
		builder.Services.TryAddSingleton<Microsoft.Maui.Accessibility.ISemanticScreenReader>(static sp =>
			new Microsoft.Maui.Platform.MauiGraphics.MgSemanticScreenReader(sp.GetKeyedService<Microsoft.Maui.Accessibility.ISemanticScreenReader>("Platform.Maui.Drawn.Essentials")));
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new MacDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new MacTicker());
		// AVPlayer and AVCaptureSession for the media adapters (Shiny MediaElement, VideoText, CameraView).
		builder.Services.AddSingleton<Microsoft.Maui.Platform.MauiGraphics.Media.IMgMediaPlatform>(static _ => new Microsoft.Maui.Platform.MauiGraphics.Apple.Media.AppleMediaPlatform());
		return builder;
	}
}

sealed class MacDispatcherProvider : IDispatcherProvider
{
	readonly MacDispatcher _dispatcher = new();

	public IDispatcher? GetForCurrentThread() => NSThread.IsMain ? _dispatcher : null;
}

sealed class MacDispatcher : IDispatcher
{
	public bool IsDispatchRequired => !NSThread.IsMain;

	public bool Dispatch(Action action)
	{
		DispatchQueue.MainQueue.DispatchAsync(() => Run(action));
		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action)
	{
		DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, delay), () => Run(action));
		return true;
	}

	public IDispatcherTimer CreateTimer() => new MacDispatcherTimer();

	static void Run(Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("dispatched action", ex);
		}
	}
}

sealed class MacDispatcherTimer : IDispatcherTimer
{
	NSTimer? _timer;

	public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(16);
	public bool IsRepeating { get; set; } = true;
	public bool IsRunning => _timer is not null;
	public event EventHandler? Tick;

	public void Start()
	{
		Stop();
		_timer = NSTimer.CreateScheduledTimer(Interval.TotalSeconds, IsRepeating, _ =>
		{
			if (!IsRepeating)
				_timer = null;
			Tick?.Invoke(this, EventArgs.Empty);
		});
		NSRunLoop.Main.AddTimer(_timer, NSRunLoopMode.Common);
	}

	public void Stop()
	{
		_timer?.Invalidate();
		_timer = null;
	}
}

/// <summary>Drives MAUI animations on the main run loop (also while a menu or window resize tracks the mouse).</summary>
sealed class MacTicker : MgTicker
{
	NSTimer? _timer;

	public override bool IsRunning => _timer is not null;

	public override void Start()
	{
		if (_timer is not null)
			return;
		_timer = NSTimer.CreateScheduledTimer(1.0 / MaxFps, true, _ => Fire?.Invoke());
		NSRunLoop.Main.AddTimer(_timer, NSRunLoopMode.Common);
	}

	public override void Stop()
	{
		_timer?.Invalidate();
		_timer = null;
	}
}

sealed class MacAppInfo : IAppInfo
{
	static string? Info(string key) => NSBundle.MainBundle.ObjectForInfoDictionary(key)?.ToString();

	public string PackageName => NSBundle.MainBundle.BundleIdentifier ?? NSProcessInfo.ProcessInfo.ProcessName;
	public string Name => Info("CFBundleDisplayName") ?? Info("CFBundleName") ?? NSProcessInfo.ProcessInfo.ProcessName;
	public string VersionString => Info("CFBundleShortVersionString") ?? Version.ToString();
	public Version Version => Version.TryParse(Info("CFBundleShortVersionString"), out var v) ? v : new Version(1, 0);
	public string BuildString => Info("CFBundleVersion") ?? Version.Build.ToString();
	public AppTheme RequestedTheme => MacTheme.Current;
	public AppPackagingModel PackagingModel => AppPackagingModel.Packaged;
	public LayoutDirection RequestedLayoutDirection
		=> NSApplication.SharedApplication.UserInterfaceLayoutDirection == NSUserInterfaceLayoutDirection.RightToLeft ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;
	public void ShowSettingsUI() => NSWorkspace.SharedWorkspace.OpenUrl(new NSUrl("x-apple.systempreferences:"));
}

/// <summary>
/// Debug switches of the macOS host. <c>MG_NO_ACTIVATE=1</c> leaves the app in the background: it isn't activated and
/// its windows open behind the others instead of becoming key, so verification runs (tours, frame stats) don't take the
/// keyboard and the front of the screen from someone working on the same Mac.
/// </summary>
internal static class MacDebug
{
	public static bool NoActivate { get; } = Environment.GetEnvironmentVariable("MG_NO_ACTIVATE") is { Length: > 0 } and not ("0" or "false");
}
