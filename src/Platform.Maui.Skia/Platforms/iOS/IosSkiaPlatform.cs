using CoreAnimation;
using CoreFoundation;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Hosting;
using UIKit;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// Entry point for a Skia-drawn MAUI app on iOS. Subclass it, return your MauiApp from CreateMauiApp, and call
/// <see cref="Run{TApp}"/> from Main. Each connected UIWindowScene shows one MAUI window.
/// </summary>
public abstract class IosSkiaApplication : SkiaMauiApplication
{
	static Func<IosSkiaApplication>? s_factory;
	static IosSkiaApplication? s_current;
	UIWindowScene? _pendingScene;
	bool _started;

	/// <summary>
	/// Starts UIKit and MAUI; never returns. The app's Info.plist declares the scene delegate (see the sample head's
	/// UIApplicationSceneManifest), which connects each window.
	/// </summary>
	public static void Run<TApp>(string[] args) where TApp : IosSkiaApplication, new()
	{
		s_factory = static () => new TApp();
		UIApplication.Main(args, null, typeof(SkiaAppDelegate));
	}

	internal static IosSkiaApplication Instance => s_current ??= (s_factory ?? throw new InvalidOperationException("Start the app with IosSkiaApplication.Run<TApp>()."))();

	/// <summary>
	/// The NSUserActivity type that carries a window's state: Application.OpenWindow's request (the new scene's
	/// connection options) and a scene's restoration activity.
	/// </summary>
	public const string WindowActivityType = "org.shiny.maui.skia.window";

	/// <summary>
	/// A scene connected: the first starts MAUI (which opens its first window there), later ones open another window.
	/// <paramref name="request"/> is Application.OpenWindow's request, or the state the scene restores.
	/// </summary>
	internal void OnSceneConnected(UIWindowScene scene, Microsoft.Maui.Handlers.OpenWindowRequest? request)
	{
		_pendingScene = scene;
		try
		{
			if (!_started)
			{
				_started = true;
				ConfigureFonts();
				SkiaImages.SyncAssetLoader = OpenBundleResource;
				SkiaFonts.AssetLoader = name => Task.FromResult(OpenBundleResource(name));
				IosAccessibilitySettings.Start();
#if !__TVOS__
				// Essentials (MAUI's own iOS build) presents its pickers and sheets from the active window's view controller.
				// (MAUI's Essentials has no tvOS build: tvOS apps use Platform.Maui.Essentials.TvOS.)
				Microsoft.Maui.ApplicationModel.WindowStateManager.Default.Init(static () => Instance.CurrentViewController);
#endif
				StartMaui(request);
			}
			else
			{
				OpenWindow(request);
			}
		}
		finally
		{
			_pendingScene = null;
		}
	}

	/// <summary>The active window's view controller (else the first window's), for Essentials' sheets and pickers.</summary>
	internal UIViewController? CurrentViewController
	{
		get
		{
			var hosts = Windows.Select(w => (w.Handler?.PlatformView as SkiaRoot)?.Host).OfType<IosSkiaWindowHost>().ToList();
			var active = ActiveWindow is { } window ? HostOf(window) as IosSkiaWindowHost : null;
			return (active ?? hosts.FirstOrDefault())?.ViewController;
		}
	}

	/// <summary>
	/// Application.OpenWindow: each window is a scene of its own, so the new window opens when UIKit connects the scene
	/// this asks for (on an iPad, or a Mac running the iPad app). As in MAUI's iOS backend, nothing opens where the app
	/// can't have more than one scene: an iPhone, or an Info.plist without <c>UIApplicationSupportsMultipleScenes</c>.
	/// </summary>
	public override void RequestOpenWindow(Microsoft.Maui.Handlers.OpenWindowRequest? request)
	{
		if (!_started || _pendingScene is not null)
		{
			base.RequestOpenWindow(request);
			return;
		}
		var application = UIApplication.SharedApplication;
		if (!application.SupportsMultipleScenes)
		{
			Console.Error.WriteLine("[skia] Application.OpenWindow: this app can't show more than one scene (an iPhone, or UIApplicationSupportsMultipleScenes is off in Info.plist).");
			return;
		}
		var activity = CreateWindowActivity(request?.State);
		if (OperatingSystem.IsIOSVersionAtLeast(17))
		{
			var activation = UISceneSessionActivationRequest.Create();
			activation.UserActivity = activity;
			application.ActivateSceneSession(activation, static error => Console.Error.WriteLine($"[skia] Application.OpenWindow: {error.LocalizedDescription}"));
			return;
		}
#pragma warning disable CA1422 // Deprecated from iOS 17, where ActivateSceneSession replaces it.
		application.RequestSceneSessionActivation(null, activity, null, static error => Console.Error.WriteLine($"[skia] Application.OpenWindow: {error.LocalizedDescription}"));
#pragma warning restore CA1422
	}

	/// <summary>Application.ActivateWindow: brings the window's scene to the front; the scene reports the activation.</summary>
	public override void ActivateWindow(IWindow window)
	{
		if (HostOf(window) is not IosSkiaWindowHost { Session: { } session })
		{
			base.ActivateWindow(window);
			return;
		}
		var application = UIApplication.SharedApplication;
		if (OperatingSystem.IsIOSVersionAtLeast(17))
		{
			var activation = UISceneSessionActivationRequest.Create(session);
			application.ActivateSceneSession(activation, static _ => { });
			return;
		}
#pragma warning disable CA1422
		application.RequestSceneSessionActivation(session, null, null, static _ => { });
#pragma warning restore CA1422
	}

	/// <summary>An NSUserActivity carrying a window's state as its user info (strings to strings, as MAUI's iOS backend keeps it).</summary>
	internal static NSUserActivity CreateWindowActivity(IPersistedState? state)
	{
		var activity = new NSUserActivity(WindowActivityType);
		var info = new NSMutableDictionary();
		foreach (var entry in state ?? new PersistedState())
			info[new NSString(entry.Key)] = new NSString(entry.Value ?? string.Empty);
		activity.AddUserInfoEntries(info);
		return activity;
	}

	/// <summary>The window request a scene connects with: Application.OpenWindow's activity, else the state it restores.</summary>
	internal static Microsoft.Maui.Handlers.OpenWindowRequest? WindowRequest(UISceneSession session, UISceneConnectionOptions options)
	{
		var activity = options.UserActivities?.ToArray().FirstOrDefault(a => a.ActivityType == WindowActivityType)
			?? (session.StateRestorationActivity is { ActivityType: WindowActivityType } restored ? restored : null);
		if (activity?.UserInfo is not { } info)
			return null;
		var state = new PersistedState();
		foreach (var key in info.Keys.OfType<NSString>())
			state[key.ToString()] = info[key]?.ToString();
		return new Microsoft.Maui.Handlers.OpenWindowRequest(state);
	}

	protected override AppTheme InitialSystemTheme => IosTheme.Current(UIScreen.MainScreen.TraitCollection);

	protected override ISkiaWindowHost CreateWindowHost(IWindow window)
	{
		var scene = _pendingScene
			?? UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>().FirstOrDefault()
			?? throw new InvalidOperationException("No UIWindowScene to show the window in.");
		return new IosSkiaWindowHost(this, scene, window);
	}

	/// <summary>
	/// The system UI font (San Francisco) for text that sets no family, and CoreText's text metrics: a font's own
	/// size-specific tracking, and a LineHeight's extra space above the text.
	/// </summary>
	static void ConfigureFonts()
	{
		var system = SkiaSharp.SKFontManager.Default.MatchFamily(".AppleSystemUIFont");
		SkiaFonts.DefaultFamily = system is { GlyphCount: > 0 } ? ".AppleSystemUIFont" : "Helvetica Neue";
		SkiaFonts.ApplyTrackingTables = true;
		SkiaFonts.ExtraLineHeightAbove = true;
	}

	/// <summary>Files from the app bundle, where MauiImage, MauiAsset and BundleResource items are copied.</summary>
	static Stream? OpenBundleResource(string name)
	{
		var path = NSBundle.MainBundle.PathForResource(Path.GetFileNameWithoutExtension(name), Path.GetExtension(name).TrimStart('.'));
		if (path is null && NSBundle.MainBundle.ResourcePath is { } root)
			path = Path.Combine(root, name);
		return path is not null && File.Exists(path) ? File.OpenRead(path) : null;
	}
}

/// <summary>The UIApplication delegate: every window is a scene (UIKit requires the scene life cycle).</summary>
[Register("SkiaAppDelegate")]
public sealed class SkiaAppDelegate : UIApplicationDelegate
{
	public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
	{
		_ = IosSkiaApplication.Instance;
		return true;
	}

	public override UISceneConfiguration GetConfiguration(UIApplication application, UISceneSession connectingSceneSession, UISceneConnectionOptions options)
		=> new("Default Configuration", connectingSceneSession.Role) { DelegateType = typeof(SkiaSceneDelegate) };
}

/// <summary>One window scene: connects a MAUI window and relays the scene's life cycle.</summary>
[Register("SkiaSceneDelegate")]
public sealed class SkiaSceneDelegate : UIResponder, IUIWindowSceneDelegate
{
	[Export("window")]
	public UIWindow? Window { get; set; }

	internal IosSkiaWindowHost? Host { get; set; }

	[Export("scene:willConnectToSession:options:")]
	public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
	{
		if (scene is not UIWindowScene windowScene)
			return;
		try
		{
			IosSkiaApplication.Instance.OnSceneConnected(windowScene, IosSkiaApplication.WindowRequest(session, connectionOptions));
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("Starting the app", ex);
			throw;
		}
	}

	// The scene's traits changed (the system's light/dark setting among them). The window's view controller hears of
	// a change only while the window follows the system; with Application.UserAppTheme set, its style is overridden.
#if !__TVOS__
	[Export("windowScene:didUpdateCoordinateSpace:interfaceOrientation:traitCollection:")]
	public void DidUpdateCoordinateSpace(UIWindowScene windowScene, IUICoordinateSpace previousCoordinateSpace, UIInterfaceOrientation previousInterfaceOrientation, UITraitCollection previousTraitCollection)
	{
		if (previousTraitCollection.UserInterfaceStyle != windowScene.TraitCollection.UserInterfaceStyle)
			Host?.OnThemeChanged();
	}
#endif

	/// <summary>
	/// The state UIKit keeps for the scene, to restore it with: MAUI's Window.Backgrounding fills it (as on MAUI's iOS
	/// backend), and it comes back as the window's activation state when the scene reconnects.
	/// </summary>
	[Export("stateRestorationActivityForScene:")]
	public NSUserActivity? GetStateRestorationActivity(UIScene scene)
	{
		if (Host?.Root?.VirtualWindow is not { } window)
			return null;
		var state = new PersistedState();
		window.Backgrounding(state);
		return IosSkiaApplication.CreateWindowActivity(state);
	}

	[Export("sceneDidDisconnect:")]
	public void DidDisconnect(UIScene scene) => Host?.OnSceneDisconnected();

	[Export("sceneDidBecomeActive:")]
	public void DidBecomeActive(UIScene scene) => Host?.OnSceneActivated();

	[Export("sceneWillResignActive:")]
	public void WillResignActive(UIScene scene) => Host?.OnSceneDeactivated();

	[Export("sceneDidEnterBackground:")]
	public void DidEnterBackground(UIScene scene) => Host?.OnSceneEnteredBackground();

	[Export("sceneWillEnterForeground:")]
	public void WillEnterForeground(UIScene scene) => Host?.OnSceneEnteringForeground();
}

internal static class IosTheme
{
	public static AppTheme Current(UITraitCollection traits)
		=> traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? AppTheme.Dark : AppTheme.Light;
}

public static class IosSkiaAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw every window with Skia on iOS. Use instead of <c>UseMauiApp</c>. The app is created by
	/// <paramref name="createApp"/> (no reflection: nothing is activated by type). MAUI's own iOS Essentials stay in
	/// use (they don't depend on MAUI's UIKit handlers), so AppInfo, Preferences, SecureStorage, DeviceInfo and the rest
	/// work as in any MAUI app.
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppSkiaIos<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureSkiaBackend();
		IosEssentials.AddPlatformEssentials(builder.Services);
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new IosDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new IosTicker());
		// AVPlayer and AVCaptureSession for the media adapters (Shiny MediaElement, VideoText, CameraView).
		builder.Services.AddSingleton<Microsoft.Maui.Platform.Skia.Media.ISkiaMediaPlatform>(static _ => new Microsoft.Maui.Platform.Skia.Apple.Media.AppleMediaPlatform());
		return builder;
	}
}

sealed class IosDispatcherProvider : IDispatcherProvider
{
	readonly IosDispatcher _dispatcher = new();

	public IDispatcher? GetForCurrentThread() => NSThread.IsMain ? _dispatcher : null;
}

sealed class IosDispatcher : IDispatcher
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

	public IDispatcherTimer CreateTimer() => new IosDispatcherTimer();

	static void Run(Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("dispatched action", ex);
		}
	}
}

sealed class IosDispatcherTimer : IDispatcherTimer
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

/// <summary>Drives MAUI animations from the display's refresh (CADisplayLink), also while a scroll tracks a touch.</summary>
sealed class IosTicker : SkiaTicker
{
	CADisplayLink? _link;

	public override bool IsRunning => _link is not null;

	public override void Start()
	{
		if (_link is not null)
			return;
		_link = CADisplayLink.Create(() => Fire?.Invoke());
		_link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
	}

	public override void Stop()
	{
		_link?.Invalidate();
		_link = null;
	}
}
