using CoreAnimation;
using CoreFoundation;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Hosting;
using UIKit;

namespace Microsoft.Maui.Platform.Impeller.iOS;

/// <summary>
/// Entry point for a Impeller-drawn MAUI app on iOS. Subclass it, return your MauiApp from CreateMauiApp, and call
/// <see cref="Run{TApp}"/> from Main. Each connected UIWindowScene shows one MAUI window.
/// </summary>
public abstract class IosImpellerApplication : ImpellerMauiApplication
{
	static Func<IosImpellerApplication>? s_factory;
	static IosImpellerApplication? s_current;
	UIWindowScene? _pendingScene;
	bool _started;

	/// <summary>
	/// Starts UIKit and MAUI; never returns. The app's Info.plist declares the scene delegate (see the sample head's
	/// UIApplicationSceneManifest), which connects each window.
	/// </summary>
	public static void Run<TApp>(string[] args) where TApp : IosImpellerApplication, new()
	{
		s_factory = static () => new TApp();
		UIApplication.Main(args, null, typeof(ImpellerAppDelegate));
	}

	internal static IosImpellerApplication Instance => s_current ??= (s_factory ?? throw new InvalidOperationException("Start the app with IosImpellerApplication.Run<TApp>()."))();

	/// <summary>A scene connected: the first starts MAUI (which opens its first window there), later ones open another window.</summary>
	internal void OnSceneConnected(UIWindowScene scene)
	{
		_pendingScene = scene;
		try
		{
			if (!_started)
			{
				_started = true;
				ConfigureFonts();
				ImpellerImages.SyncAssetLoader = OpenBundleResource;
				ImpellerFonts.AssetLoader = name => Task.FromResult(OpenBundleResource(name));
				IosAccessibilitySettings.Start();
				StartMaui();
			}
			else
			{
				OpenWindow(null);
			}
		}
		finally
		{
			_pendingScene = null;
		}
	}

	protected override AppTheme InitialSystemTheme => IosTheme.Current(UIScreen.MainScreen.TraitCollection);

	protected override IImpellerWindowHost CreateWindowHost(IWindow window)
	{
		var scene = _pendingScene
			?? UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>().FirstOrDefault()
			?? throw new InvalidOperationException("No UIWindowScene to show the window in.");
		return new IosImpellerWindowHost(this, scene, window);
	}

	/// <summary>
	/// The system UI font (San Francisco) for text that sets no family, and CoreText's text metrics: a font's own
	/// size-specific tracking, and a LineHeight's extra space above the text.
	/// </summary>
	static void ConfigureFonts()
	{
		Apple.AppleImpellerGraphics.Configure();
		ImpellerFonts.DefaultFamily = ".AppleSystemUIFont";
		ImpellerFonts.ApplyTrackingTables = true;
		ImpellerFonts.ExtraLineHeightAbove = true;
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
[Register("ImpellerAppDelegate")]
public sealed class ImpellerAppDelegate : UIApplicationDelegate
{
	public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
	{
		_ = IosImpellerApplication.Instance;
		return true;
	}

	public override UISceneConfiguration GetConfiguration(UIApplication application, UISceneSession connectingSceneSession, UISceneConnectionOptions options)
		=> new("Default Configuration", connectingSceneSession.Role) { DelegateType = typeof(ImpellerSceneDelegate) };
}

/// <summary>One window scene: connects a MAUI window and relays the scene's life cycle.</summary>
[Register("ImpellerSceneDelegate")]
public sealed class ImpellerSceneDelegate : UIResponder, IUIWindowSceneDelegate
{
	[Export("window")]
	public UIWindow? Window { get; set; }

	internal IosImpellerWindowHost? Host { get; set; }

	[Export("scene:willConnectToSession:options:")]
	public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
	{
		if (scene is not UIWindowScene windowScene)
			return;
		try
		{
			IosImpellerApplication.Instance.OnSceneConnected(windowScene);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("Starting the app", ex);
			throw;
		}
	}

	// The scene's traits changed (the system's light/dark setting among them). The window's view controller hears of
	// a change only while the window follows the system; with Application.UserAppTheme set, its style is overridden.
	[Export("windowScene:didUpdateCoordinateSpace:interfaceOrientation:traitCollection:")]
	public void DidUpdateCoordinateSpace(UIWindowScene windowScene, IUICoordinateSpace previousCoordinateSpace, UIInterfaceOrientation previousInterfaceOrientation, UITraitCollection previousTraitCollection)
	{
		if (previousTraitCollection.UserInterfaceStyle != windowScene.TraitCollection.UserInterfaceStyle)
			Host?.OnThemeChanged();
	}

	[Export("sceneDidDisconnect:")]
	public void DidDisconnect(UIScene scene) => Host?.OnSceneDisconnected();

	[Export("sceneDidBecomeActive:")]
	public void DidBecomeActive(UIScene scene) => Host?.OnSceneActivated();

	[Export("sceneWillResignActive:")]
	public void WillResignActive(UIScene scene) => Host?.OnSceneDeactivated();

	[Export("sceneDidEnterBackground:")]
	public void DidEnterBackground(UIScene scene)
	{
		Host?.OnSceneEnteredBackground();
		IosImpellerApplication.Instance.OnStopped();
	}

	[Export("sceneWillEnterForeground:")]
	public void WillEnterForeground(UIScene scene)
	{
		Host?.OnSceneEnteringForeground();
		IosImpellerApplication.Instance.OnResumed();
	}
}

internal static class IosTheme
{
	public static AppTheme Current(UITraitCollection traits)
		=> traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? AppTheme.Dark : AppTheme.Light;
}

public static class IosImpellerAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw every window with Impeller on iOS. Use instead of <c>UseMauiApp</c>. The app is created by
	/// <paramref name="createApp"/> (no reflection: nothing is activated by type). MAUI's own iOS Essentials stay in
	/// use (they don't depend on MAUI's UIKit handlers), so AppInfo, Preferences, SecureStorage, DeviceInfo and the rest
	/// work as in any MAUI app.
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppImpellerIos<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureImpellerBackend();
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
		builder.Services.AddSingleton<Microsoft.Maui.Platform.Impeller.Media.IImpellerMediaPlatform>(static _ => new Microsoft.Maui.Platform.Impeller.Apple.Media.AppleMediaPlatform());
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
			ImpellerDiagnostics.ReportUnhandled("dispatched action", ex);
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
sealed class IosTicker : ImpellerTicker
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
