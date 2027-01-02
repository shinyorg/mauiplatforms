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
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Hosting;
using AApplication = Android.App.Application;

namespace Microsoft.Maui.Platform.Skia.Android;

/// <summary>
/// The activity a Skia-drawn MAUI app runs in. Subclass it as the app's main activity (with
/// <c>[Activity(MainLauncher = true, ConfigurationChanges = SkiaActivity.HandledConfigurationChanges)]</c>) and return
/// the MauiApp from <see cref="CreateMauiApp"/>. The MAUI app lives as long as the process: when Android recreates the
/// activity, the window moves to the new one.
/// </summary>
public abstract class SkiaActivity : Activity
{
	/// <summary>Changes the activity handles itself (the window resizes and redraws) instead of being recreated.</summary>
	public const ConfigChanges HandledConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
		| ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden
		| ConfigChanges.Navigation | ConfigChanges.Locale | ConfigChanges.LayoutDirection;

	/// <summary>The intent extra (a Bundle of strings) carrying a window's state: Application.OpenWindow's request.</summary>
	public const string WindowStateExtra = "org.shiny.maui.skia.window.state";

	/// <summary>The saved-instance key naming the window an activity showed, so a recreated activity shows it again.</summary>
	const string SavedWindowIdKey = "org.shiny.maui.skia.window.id";

	static AndroidSkiaApplication? s_application;

	/// <summary>The running app, once the first activity has started it.</summary>
	public static AndroidSkiaApplication? SkiaApplication => s_application;

	internal AndroidSkiaWindowHost? Host { get; set; }

	protected abstract MauiApp CreateMauiApp();

	/// <summary>Called once the MAUI application and its first window are running.</summary>
	protected virtual void OnMauiStarted()
	{
	}

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);
		// MAUI's own Android Essentials (kept by the host: they don't depend on MAUI's handlers) track the activity.
		Microsoft.Maui.ApplicationModel.Platform.Init(this, savedInstanceState);
		Window?.SetSoftInputMode(SoftInput.AdjustNothing | SoftInput.StateHidden);
		if (OperatingSystem.IsAndroidVersionAtLeast(33))
			OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackCallback(this));
		try
		{
			// The window's state: what the activity saved (it's being restored), else Application.OpenWindow's request.
			var request = WindowRequest(savedInstanceState?.GetBundle(WindowStateExtra)) ?? WindowRequest(Intent?.GetBundleExtra(WindowStateExtra));
			if (s_application is null)
			{
				s_application = new AndroidSkiaApplication(this, CreateMauiApp);
				s_application.Start(this, request);
				OnMauiStarted();
			}
			else
			{
				s_application.AttachActivity(this, savedInstanceState?.GetString(SavedWindowIdKey), savedInstanceState is null ? request : null);
			}
			if (Host is { } host && UsesSplashTheme())
				SplashScreenHold.Start(this, host);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("Starting the app", ex);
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
		Host?.OnActivityStarted();
	}

	protected override void OnStop()
	{
		Host?.OnActivityStopped();
		base.OnStop();
	}

	/// <summary>
	/// Keeps which window the activity shows (a recreated activity shows it again) and the state MAUI's
	/// Window.Backgrounding fills, which comes back as the window's activation state if the process was ended meanwhile.
	/// </summary>
	protected override void OnSaveInstanceState(Bundle outState)
	{
		base.OnSaveInstanceState(outState);
		if (Host is not { } host)
			return;
		outState.PutString(SavedWindowIdKey, host.WindowId);
		if (host.Root?.VirtualWindow is { } window)
		{
			var state = new PersistedState();
			window.Backgrounding(state);
			outState.PutBundle(WindowStateExtra, ToBundle(state));
		}
	}

	/// <summary>A window's state as a Bundle of strings (as MAUI's Android backend passes it).</summary>
	internal static Bundle ToBundle(IPersistedState? state)
	{
		var bundle = new Bundle();
		foreach (var entry in state ?? new PersistedState())
			bundle.PutString(entry.Key, entry.Value);
		return bundle;
	}

	static Microsoft.Maui.Handlers.OpenWindowRequest? WindowRequest(Bundle? bundle)
	{
		if (bundle?.KeySet() is not { } keys)
			return null;
		var state = new PersistedState();
		foreach (var key in keys)
			state[key] = bundle.GetString(key);
		return new Microsoft.Maui.Handlers.OpenWindowRequest(state);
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
	sealed class BackCallback(SkiaActivity activity) : Java.Lang.Object, global::Android.Window.IOnBackInvokedCallback
	{
		public void OnBackInvoked()
		{
			if (activity.Host?.OnBackPressed() != true)
				activity.MoveTaskToBack(true);
		}
	}
}

/// <summary>The platform application behind <see cref="SkiaActivity"/>: one per process.</summary>
public sealed class AndroidSkiaApplication : SkiaMauiApplication
{
	readonly Func<MauiApp> _createMauiApp;
	SkiaActivity _activity;
	SkiaActivity? _pendingActivity;

	internal AndroidSkiaApplication(SkiaActivity activity, Func<MauiApp> createMauiApp)
	{
		_activity = activity;
		_createMauiApp = createMauiApp;
	}

	internal SkiaActivity Activity => _activity;

	internal void Start(SkiaActivity activity, Microsoft.Maui.Handlers.OpenWindowRequest? request)
	{
		Microsoft.Maui.ApplicationModel.Platform.Init(activity.Application!);
		ConfigureFonts();
		SkiaImages.SyncAssetLoader = name => OpenAsset(name);
		SkiaFonts.AssetLoader = name => Task.FromResult(OpenAsset(name));
		// Android's TextView balances word-wrapped paragraphs (BREAK_STRATEGY_HIGH_QUALITY).
		Text.TextLayoutOptions.DefaultBreakStrategy = Text.TextBreakStrategy.HighQuality;
		AndroidAccessibilitySettings.Start(activity);
		_pendingActivity = activity;
		try
		{
			StartMaui(request);
		}
		finally
		{
			_pendingActivity = null;
		}
	}

	/// <summary>
	/// Another activity started while the app runs. A recreated activity (<paramref name="savedWindowId"/>, or the one
	/// whose activity Android destroyed) takes its window back; an activity started by Application.OpenWindow
	/// (<paramref name="request"/>), or one started after the previous finished, opens a new window, as MAUI does.
	/// </summary>
	internal void AttachActivity(SkiaActivity activity, string? savedWindowId, Microsoft.Maui.Handlers.OpenWindowRequest? request)
	{
		_activity = activity;
		SetSystemTheme(AndroidTheme.Current(activity.Resources?.Configuration));
		var hosts = Windows.Select(w => (w.Handler?.PlatformView as SkiaRoot)?.Host).OfType<AndroidSkiaWindowHost>().ToList();
		var host = hosts.FirstOrDefault(h => savedWindowId is not null && h.WindowId == savedWindowId)
			?? (request is null ? hosts.FirstOrDefault(h => h.IsDetached) : null);
		if (host is not null)
		{
			host.MoveTo(activity);
			return;
		}
		_pendingActivity = activity;
		try
		{
			OpenWindow(request);
		}
		finally
		{
			_pendingActivity = null;
		}
	}

	/// <summary>
	/// Application.OpenWindow: each window is an activity of its own, in a task of its own (a separate entry in recents,
	/// beside the current window in split screen or desktop windowing), as on MAUI's Android backend. The window opens
	/// when the activity starts (<see cref="AttachActivity"/>).
	/// </summary>
	public override void RequestOpenWindow(Microsoft.Maui.Handlers.OpenWindowRequest? request)
	{
		if (_pendingActivity is not null)
		{
			base.RequestOpenWindow(request);
			return;
		}
		var intent = new Intent();
		intent.SetComponent(_activity.ComponentName);
		intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.NewDocument | ActivityFlags.MultipleTask);
		if (OperatingSystem.IsAndroidVersionAtLeast(24))
			intent.AddFlags(ActivityFlags.LaunchAdjacent);
		intent.PutExtra(SkiaActivity.WindowStateExtra, SkiaActivity.ToBundle(request?.State));
		_activity.StartActivity(intent);
	}

	protected override MauiApp CreateMauiApp() => _createMauiApp();

	protected override AppTheme InitialSystemTheme => AndroidTheme.Current(_activity.Resources?.Configuration);

	/// <summary>Android has one window per activity: the window takes the activity that is starting.</summary>
	protected override ISkiaWindowHost CreateWindowHost(IWindow window) => new AndroidSkiaWindowHost(this, _pendingActivity ?? _activity);

	/// <summary>Application.CloseWindow closed the last window: the activity goes too (unless it's what closed it).</summary>
	protected override void OnLastWindowClosed()
	{
		if (!_activity.IsFinishing)
			_activity.FinishAndRemoveTask();
	}

	/// <summary>
	/// Roboto (the platform's sans-serif, which every Android has) for text that sets no family. Skia's font manager
	/// reads the system font configuration when it's first used: that happens on a worker thread while MAUI starts on
	/// the UI thread, instead of in front of it.
	/// </summary>
	static void ConfigureFonts()
	{
		SkiaFonts.DefaultFamily = "sans-serif";
		// Not disposed: the UI thread may be handed the same typeface wrapper meanwhile.
		Task.Run(static () => SkiaSharp.SKFontManager.Default.MatchFamily("sans-serif"));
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

public static class AndroidSkiaAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw every window with Skia on Android. Use instead of <c>UseMauiApp</c>. The app is created by
	/// <paramref name="createApp"/> (no reflection: nothing is activated by type). MAUI's own Android Essentials stay in
	/// use (they don't depend on MAUI's handlers), so AppInfo, Preferences, SecureStorage, DeviceInfo and the rest work
	/// as in any MAUI app.
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppSkiaAndroid<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureSkiaBackend();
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
		builder.Services.TryAddSingleton<Microsoft.Maui.Platform.Skia.Media.ISkiaMediaPlatform>(static _ => new Media.AndroidMediaPlatform());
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
			SkiaDiagnostics.ReportUnhandled("dispatched action", ex);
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
sealed class AndroidTicker : SkiaTicker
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
