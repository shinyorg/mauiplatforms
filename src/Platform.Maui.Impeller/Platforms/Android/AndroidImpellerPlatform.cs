using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Hosting;
using AApplication = Android.App.Application;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// The activity a Impeller-drawn MAUI app runs in. Subclass it as the app's main activity (with
/// <c>[Activity(MainLauncher = true, ConfigurationChanges = ImpellerActivity.HandledConfigurationChanges)]</c>) and return
/// the MauiApp from <see cref="CreateMauiApp"/>. The MAUI app lives as long as the process: when Android recreates the
/// activity, the window moves to the new one.
/// </summary>
public abstract class ImpellerActivity : Activity
{
	/// <summary>Changes the activity handles itself (the window resizes and redraws) instead of being recreated.</summary>
	public const ConfigChanges HandledConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
		| ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden
		| ConfigChanges.Navigation | ConfigChanges.Locale | ConfigChanges.LayoutDirection;

	static AndroidImpellerApplication? s_application;

	/// <summary>The running app, once the first activity has started it.</summary>
	public static AndroidImpellerApplication? ImpellerApplication => s_application;

	internal AndroidImpellerWindowHost? Host { get; set; }

	protected abstract MauiApp CreateMauiApp();

	/// <summary>Called once the MAUI application and its first window are running.</summary>
	protected virtual void OnMauiStarted()
	{
	}

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		// The EGL context is made on a background thread while MAUI builds and lays out the first page (see AndroidGl).
		AndroidGl.Prepare();
		base.OnCreate(savedInstanceState);
		// MAUI's own Android Essentials (kept by the host: they don't depend on MAUI's handlers) track the activity.
		Microsoft.Maui.ApplicationModel.Platform.Init(this, savedInstanceState);
		Window?.SetSoftInputMode(SoftInput.AdjustNothing | SoftInput.StateHidden);
		if (OperatingSystem.IsAndroidVersionAtLeast(33))
			OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackCallback(this));
		try
		{
			if (s_application is null)
			{
				s_application = new AndroidImpellerApplication(this, CreateMauiApp);
				s_application.Start(this);
				OnMauiStarted();
			}
			else
			{
				s_application.AdoptActivity(this);
			}
			if (Host is { } host && UsesSplashTheme())
				SplashScreenHold.Start(this, host);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("Starting the app", ex);
			throw;
		}
	}

	/// <summary>Whether the activity's theme is <c>Maui.SplashTheme</c> (or one derived from it).</summary>
	/// <remarks>
	/// MAUI's theme attributes come with its Android library (maui.aar) in the app, not with the portable MAUI this host
	/// compiles against, so the attribute is found by name in the app's resources (0 when the app has none).
	/// </remarks>
	bool UsesSplashTheme()
	{
		var attribute = Resources?.GetIdentifier("maui_splash", "attr", PackageName) ?? 0;
		if (attribute == 0)
			return false;
		using var value = new global::Android.Util.TypedValue();
		return Theme?.ResolveAttribute(attribute, value, true) == true && value.Data != 0;
	}

	protected override void OnResume()
	{
		base.OnResume();
		Microsoft.Maui.ApplicationModel.Platform.OnResume(this);
		Host?.OnActivityResumed();
	}

	protected override void OnPause()
	{
		Host?.OnActivityPaused();
		base.OnPause();
	}

	protected override void OnStart()
	{
		base.OnStart();
		s_application?.OnResumed();
	}

	protected override void OnStop()
	{
		s_application?.OnStopped();
		base.OnStop();
	}

	protected override void OnDestroy()
	{
		Host?.OnActivityDestroyed(this, IsFinishing);
		base.OnDestroy();
	}

	public override void OnConfigurationChanged(Configuration newConfig)
	{
		base.OnConfigurationChanged(newConfig);
		s_application?.SetSystemTheme(AndroidTheme.Current(newConfig));
		AndroidAccessibilitySettings.OnConfigurationChanged(this, newConfig);
		Host?.OnConfigurationChanged();
	}

	public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
	{
		Microsoft.Maui.ApplicationModel.Platform.OnRequestPermissionsResult(requestCode, permissions, grantResults);
		base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
	}

	protected override void OnNewIntent(Intent? intent)
	{
		base.OnNewIntent(intent);
		Microsoft.Maui.ApplicationModel.Platform.OnNewIntent(intent);
	}

	/// <summary>Back goes to MAUI first (pop a page, close a flyout or a dialog); the activity finishes when nothing took it.</summary>
#pragma warning disable CA1422, CS0618, CS0672 // OnBackPressed: delivered before Android 13 (from 13 on, BackCallback is).
	public override void OnBackPressed()
	{
		if (Host?.OnBackPressed() == true)
			return;
		base.OnBackPressed();
	}
#pragma warning restore CA1422, CS0618, CS0672

	/// <summary>
	/// Android 13+ delivers back to registered callbacks (and with predictive back, never to OnBackPressed). Nothing
	/// taking it does what the system does for a launcher activity: the task goes to the background.
	/// </summary>
	sealed class BackCallback(ImpellerActivity activity) : Java.Lang.Object, global::Android.Window.IOnBackInvokedCallback
	{
		public void OnBackInvoked()
		{
			if (activity.Host?.OnBackPressed() != true)
				activity.MoveTaskToBack(true);
		}
	}
}

/// <summary>The platform application behind <see cref="ImpellerActivity"/>: one per process.</summary>
public sealed class AndroidImpellerApplication : ImpellerMauiApplication
{
	readonly Func<MauiApp> _createMauiApp;
	ImpellerActivity _activity;

	internal AndroidImpellerApplication(ImpellerActivity activity, Func<MauiApp> createMauiApp)
	{
		_activity = activity;
		_createMauiApp = createMauiApp;
	}

	internal ImpellerActivity Activity => _activity;

	internal void Start(ImpellerActivity activity)
	{
		Microsoft.Maui.ApplicationModel.Platform.Init(activity.Application!);
		ConfigureFonts();
		ImpellerImages.SyncAssetLoader = name => OpenAsset(name);
		ImpellerFonts.AssetLoader = name => Task.FromResult(OpenAsset(name));
		// Android's TextView balances word-wrapped paragraphs (BREAK_STRATEGY_HIGH_QUALITY).
		Text.TextLayoutOptions.DefaultBreakStrategy = Text.TextBreakStrategy.HighQuality;
		AndroidAccessibilitySettings.Start(activity);
		StartMaui();
	}

	/// <summary>Android recreated the activity (the app kept running): the window moves into the new one.</summary>
	internal void AdoptActivity(ImpellerActivity activity)
	{
		_activity = activity;
		SetSystemTheme(AndroidTheme.Current(activity.Resources?.Configuration));
		// The previous activity finished (and closed the window with it): the app shows a new one, as MAUI does.
		if (!Windows.Any())
		{
			OpenWindow(null);
			return;
		}
		foreach (var window in Windows)
		{
			if (window.Handler?.PlatformView is ImpellerRoot { Host: AndroidImpellerWindowHost host })
				host.MoveTo(activity);
		}
	}

	protected override MauiApp CreateMauiApp() => _createMauiApp();

	protected override AppTheme InitialSystemTheme => AndroidTheme.Current(_activity.Resources?.Configuration);

	/// <summary>Android has one window per activity: the first MAUI window takes the activity, others aren't supported yet.</summary>
	protected override IImpellerWindowHost CreateWindowHost(IWindow window) => new AndroidImpellerWindowHost(this, _activity);

	/// <summary>Application.CloseWindow closed the last window: the activity goes too (unless it's what closed it).</summary>
	protected override void OnLastWindowClosed()
	{
		if (!_activity.IsFinishing)
			_activity.FinishAndRemoveTask();
	}

	/// <summary>
	/// What the Impeller core asks of the host: the system's fonts (Roboto, the platform's sans-serif, for text that sets
	/// no family), Android's image codecs, color emoji drawn by Android's text stack, and snapshots drawn off screen. The
	/// GL context isn't needed for any of it: it's made when the first window surface (or a snapshot) needs it, the
	/// EGL side on a background thread meanwhile (AndroidGl.Prepare). Images upload to textures on their first draw.
	/// </summary>
	static void ConfigureFonts()
	{
		ImpellerGraphics.Rasterizer ??= static (picture, width, height) =>
		{
			AndroidGl.EnsureContext();
			return ImpellerGraphics.RasterizeOffscreen(picture, width, height);
		};
		ImpellerFonts.DefaultFamily = "sans-serif";
		ImpellerFonts.Provider ??= new AndroidFontProvider();
		ImpellerImaging.Codec ??= new AndroidImageCodec();
		ImpellerFonts.GlyphRasterizer ??= AndroidGlyphRasterizer.Rasterize;
	}

	/// <summary>The app's Android assets (AndroidAsset items: MauiFont, MauiImage and raw files), read into memory so they can seek.</summary>
	Stream? OpenAsset(string name)
	{
		try
		{
			using var asset = _activity.Assets?.Open(name);
			if (asset is null)
				return null;
			var copy = new MemoryStream();
			asset.CopyTo(copy);
			copy.Position = 0;
			return copy;
		}
		catch (Java.IO.FileNotFoundException)
		{
			return null;
		}
	}
}

internal static class AndroidTheme
{
	public static AppTheme Current(Configuration? configuration)
		=> configuration is not null && (configuration.UiMode & UiMode.NightMask) == UiMode.NightYes ? AppTheme.Dark : AppTheme.Light;
}

public static class AndroidImpellerAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw every window with Impeller on Android. Use instead of <c>UseMauiApp</c>. The app is created by
	/// <paramref name="createApp"/> (no reflection: nothing is activated by type). MAUI's own Android Essentials stay in
	/// use (they don't depend on MAUI's handlers), so AppInfo, Preferences, SecureStorage, DeviceInfo and the rest work
	/// as in any MAUI app.
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppImpellerAndroid<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureImpellerBackend();
		AndroidEssentials.AddPlatformEssentials(builder.Services);
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new AndroidDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new AndroidTicker());
		// Video players for the media adapters (Shiny MediaElement, VideoText): MediaPlayer into the scene's GL context.
		builder.Services.TryAddSingleton<Microsoft.Maui.Platform.Impeller.Media.IImpellerMediaPlatform>(static _ => new Media.AndroidMediaPlatform());
		return builder;
	}
}

sealed class AndroidDispatcherProvider : IDispatcherProvider
{
	readonly AndroidDispatcher _dispatcher = new();

	public IDispatcher? GetForCurrentThread() => Looper.MyLooper() == Looper.MainLooper ? _dispatcher : null;
}

sealed class AndroidDispatcher : IDispatcher
{
	internal static readonly Handler Main = new(Looper.MainLooper!);

	public bool IsDispatchRequired => Looper.MyLooper() != Looper.MainLooper;

	public bool Dispatch(Action action) => Main.Post(() => Run(action));

	public bool DispatchDelayed(TimeSpan delay, Action action) => Main.PostDelayed(() => Run(action), (long)delay.TotalMilliseconds);

	public IDispatcherTimer CreateTimer() => new AndroidDispatcherTimer();

	internal static void Run(Action action)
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

sealed class AndroidDispatcherTimer : IDispatcherTimer
{
	int _generation;

	public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(16);
	public bool IsRepeating { get; set; } = true;
	public bool IsRunning { get; private set; }
	public event EventHandler? Tick;

	public void Start()
	{
		Stop();
		IsRunning = true;
		Schedule(++_generation);
	}

	void Schedule(int generation)
		=> AndroidDispatcher.Main.PostDelayed(() =>
		{
			if (!IsRunning || generation != _generation)
				return;
			if (!IsRepeating)
				IsRunning = false;
			AndroidDispatcher.Run(() => Tick?.Invoke(this, EventArgs.Empty));
			if (IsRunning && IsRepeating && generation == _generation)
				Schedule(generation);
		}, Math.Max(1, (long)Interval.TotalMilliseconds));

	public void Stop()
	{
		IsRunning = false;
		_generation++;
	}
}

/// <summary>Drives MAUI animations from the display's vsync (Choreographer).</summary>
sealed class AndroidTicker : ImpellerTicker
{
	readonly FrameCallback _callback;
	bool _running;

	public AndroidTicker() => _callback = new FrameCallback(this);

	public override bool IsRunning => _running;

	public override void Start()
	{
		if (_running)
			return;
		_running = true;
		Choreographer.Instance?.PostFrameCallback(_callback);
	}

	public override void Stop() => _running = false;

	void OnFrame()
	{
		if (!_running)
			return;
		Fire?.Invoke();
		if (_running)
			Choreographer.Instance?.PostFrameCallback(_callback);
	}

	sealed class FrameCallback(AndroidTicker ticker) : Java.Lang.Object, Choreographer.IFrameCallback
	{
		public void DoFrame(long frameTimeNanos) => ticker.OnFrame();
	}
}
