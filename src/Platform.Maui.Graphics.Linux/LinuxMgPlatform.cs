using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Controls;
using Microsoft.Maui.Platform.MauiGraphics.Hosting;

namespace Microsoft.Maui.Platform.MauiGraphics.Linux;

/// <summary>
/// Entry point for a Mg-drawn MAUI app on Linux (GTK 4). Subclass it, return your MauiApp from CreateMauiApp, and call
/// <see cref="Run{TApp}"/> from Main.
/// </summary>
public abstract class LinuxMgApplication : MgMauiApplication
{
	Gtk.Application _gtk = null!;
	readonly List<LinuxMgWindowHost> _hosts = new();

	/// <summary>The thread running the GLib main loop (the UI thread).</summary>
	internal static int MainThreadId { get; private set; } = -1;

	/// <summary>The GTK application (one per process).</summary>
	public Gtk.Application GtkApplication => _gtk;

	/// <summary>The open windows' hosts, oldest first.</summary>
	public IReadOnlyList<LinuxMgWindowHost> WindowHosts => _hosts;

	/// <summary>
	/// The GTK application id (reverse-DNS). Defaults to the app's ApplicationId from the runtime config
	/// (<c>Platform.Maui.Graphics.ApplicationId</c>, written by the host's build targets).
	/// </summary>
	protected virtual string? ApplicationId => LinuxAppInfo.Setting("ApplicationId");

	/// <summary>Starts GTK and MAUI; returns when the app quits (the process exit code is GTK's).</summary>
	public static void Run<TApp>(string[] args) where TApp : LinuxMgApplication, new()
	{
		var app = new TApp();
		app.RunCore(args);
	}

	void RunCore(string[] args)
	{
		MainThreadId = Environment.CurrentManagedThreadId;
		var id = ApplicationId;
		_gtk = Gtk.Application.New(Gio.Application.IdIsValid(id ?? "") ? id : null, Gio.ApplicationFlags.NonUnique);
		_gtk.OnActivate += (_, _) => Launch();
		// Await continuations come back to the main loop, at the dispatcher's priority (see LinuxSynchronizationContext).
		var previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(new LinuxSynchronizationContext());
		try
		{
			Environment.ExitCode = _gtk.Run(args);
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}
	}

	bool _launched;

	void Launch()
	{
		if (_launched)
			return;
		_launched = true;
		try
		{
			ConfigureFonts();
			// TODO(accessibility, Linux wave): feed MgAccessibilitySettings.Update(...) from GtkSettings
			// (gtk-enable-animations for reduce motion, a high-contrast gtk-theme-name or org.gnome.desktop.a11y.interface
			// high-contrast, org.gnome.desktop.interface text-scaling-factor) and again on their notify:: signals.
			StartMaui();
			LinuxTheme.Observe(this);
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("Starting the app", ex);
			Environment.Exit(1);
		}
	}

	protected override AppTheme InitialSystemTheme => LinuxTheme.Current;

	protected override IMgWindowHost CreateWindowHost(IWindow window)
	{
		var host = new LinuxMgWindowHost(this, window);
		_hosts.Add(host);
		return host;
	}

	internal void OnHostClosed(LinuxMgWindowHost host)
	{
		_hosts.Remove(host);
		LinuxTicker.Instance?.OnHostClosed(host);
	}

	protected override void OnLastWindowClosed() => _gtk.Quit();

	/// <summary>
	/// The desktop's UI font (GTK's gtk-font-name, e.g. "Cantarell 11") for text that sets no family, through
	/// fontconfig; Cairo drawing, GdkPixbuf codecs and the offscreen rasterizer for the rest.
	/// </summary>
	static void ConfigureFonts()
	{
		var fonts = new LinuxFontProvider();
		MgFonts.Provider ??= fonts;
		MgImaging.Codec ??= new LinuxImageCodec();
		MgGraphics.Platform ??= new LinuxCanvas();
		MgGraphics.Rasterizer ??= LinuxCanvas.Rasterize;
		MgFonts.GlyphRasterizer ??= LinuxGlyphRasterizer.Rasterize;
		var family = FontFamily(Gtk.Settings.GetDefault()?.GtkFontName);
		var candidates = new[] { family, "Cantarell", "Ubuntu", "Noto Sans", "DejaVu Sans", "Liberation Sans" };
		MgFonts.DefaultFamily = candidates.Where(f => !string.IsNullOrEmpty(f)).FirstOrDefault(f => fonts.MatchFamily(f, 400, false) is not null) ?? "sans-serif";
	}

	/// <summary>"Noto Sans Bold 11" to "Noto Sans": Pango font descriptions end with style words and a size.</summary>
	internal static string? FontFamily(string? description)
	{
		if (string.IsNullOrWhiteSpace(description))
			return null;
		var styles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Bold", "Italic", "Oblique", "Light", "Medium", "Regular", "Semi-Bold", "SemiBold", "Thin", "Heavy", "Book", "Condensed" };
		var words = description.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
		while (words.Count > 1 && (double.TryParse(words[^1], System.Globalization.CultureInfo.InvariantCulture, out _) || styles.Contains(words[^1])))
			words.RemoveAt(words.Count - 1);
		return string.Join(' ', words);
	}
}

/// <summary>The desktop's light/dark preference, from GTK's settings (or GTK_THEME=Name:dark).</summary>
internal static class LinuxTheme
{
	public static AppTheme Current
	{
		get
		{
			var env = Environment.GetEnvironmentVariable("GTK_THEME");
			if (env is { Length: > 0 })
				return env.Contains("dark", StringComparison.OrdinalIgnoreCase) ? AppTheme.Dark : AppTheme.Light;
			var settings = Gtk.Settings.GetDefault();
			if (settings is null)
				return AppTheme.Light;
			var dark = settings.GtkApplicationPreferDarkTheme
				|| (settings.GtkThemeName?.Contains("dark", StringComparison.OrdinalIgnoreCase) ?? false);
			return dark ? AppTheme.Dark : AppTheme.Light;
		}
	}

	public static void Observe(MgMauiApplication app)
	{
		var settings = Gtk.Settings.GetDefault();
		if (settings is null)
			return;
		settings.OnNotify += (_, args) =>
		{
			var name = args.Pspec.GetName();
			if (name is "gtk-application-prefer-dark-theme" or "gtk-theme-name")
				app.SetSystemTheme(Current);
		};
	}
}

public static class LinuxMgAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw every window with Mg on Linux (GTK 4). Use instead of <c>UseMauiApp</c>. The app is
	/// created by <paramref name="createApp"/> (no reflection: nothing is activated by type).
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppMgLinux<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureMgBackend();
		builder.Services.TryAddSingleton<IAppInfo>(static _ => new LinuxAppInfo());
		// Announcements go to the window's accessibility bridge, then to Platform.Maui.Drawn.Essentials' platform
		// implementation when the app uses it (registered under this key).
		builder.Services.TryAddSingleton<Microsoft.Maui.Accessibility.ISemanticScreenReader>(static sp =>
			new Microsoft.Maui.Platform.MauiGraphics.MgSemanticScreenReader(sp.GetKeyedService<Microsoft.Maui.Accessibility.ISemanticScreenReader>("Platform.Maui.Drawn.Essentials")));
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new LinuxDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new LinuxTicker());
		return builder;
	}
}

sealed class LinuxDispatcherProvider : IDispatcherProvider
{
	readonly LinuxDispatcher _dispatcher = new();

	public IDispatcher? GetForCurrentThread() => LinuxDispatcher.IsMainThread ? _dispatcher : null;
}

/// <summary>Runs actions on the GLib main loop (the GTK UI thread).</summary>
sealed class LinuxDispatcher : IDispatcher
{
	internal static bool IsMainThread => Environment.CurrentManagedThreadId == LinuxMgApplication.MainThreadId;

	public bool IsDispatchRequired => !IsMainThread;

	public bool Dispatch(Action action)
	{
		GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT, () =>
		{
			Run(action);
			return false;
		});
		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action)
	{
		GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, (uint)Math.Max(0, delay.TotalMilliseconds), () =>
		{
			Run(action);
			return false;
		});
		return true;
	}

	public IDispatcherTimer CreateTimer() => new LinuxDispatcherTimer();

	internal static void Run(Action action)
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

/// <summary>
/// Runs await continuations (and anything else posted to the UI thread's SynchronizationContext) on the GLib main loop
/// at <c>G_PRIORITY_DEFAULT</c>, like <see cref="LinuxDispatcher"/>. GirCore's MainLoopSynchronizationContext
/// (Application.RunWithSynchronizationContext) posts at <c>G_PRIORITY_DEFAULT_IDLE</c>, below GTK's redraw
/// (<c>GDK_PRIORITY_REDRAW</c>): while an animation's frames take longer to draw than the display's refresh interval (a
/// spinner on a busy page with software GL), the frame clock's paint source is always ready and its continuations
/// never run, so Task.Delay and every other await on the UI thread stall while the page keeps animating.
/// </summary>
sealed class LinuxSynchronizationContext : SynchronizationContext
{
	public override SynchronizationContext CreateCopy() => new LinuxSynchronizationContext();

	public override void Post(SendOrPostCallback d, object? state)
	{
		GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT, () =>
		{
			Invoke(d, state);
			return false;
		});
	}

	public override void Send(SendOrPostCallback d, object? state)
	{
		if (LinuxDispatcher.IsMainThread)
		{
			Invoke(d, state);
			return;
		}
		using var done = new ManualResetEventSlim();
		GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT, () =>
		{
			try
			{
				Invoke(d, state);
			}
			finally
			{
				done.Set();
			}
			return false;
		});
		done.Wait();
	}

	// As GirCore's context does: an exception escaping a continuation (an async void method) goes to GLib's handler,
	// which ends the process unless the app set one.
	static void Invoke(SendOrPostCallback d, object? state)
	{
		try
		{
			d(state);
		}
		catch (Exception ex)
		{
			GLib.UnhandledException.Raise(ex);
		}
	}
}

sealed class LinuxDispatcherTimer : IDispatcherTimer
{
	uint _source;
	// Each start gets a generation, so a callback queued by an earlier start stops itself.
	int _generation;

	public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(16);
	public bool IsRepeating { get; set; } = true;
	public bool IsRunning => _source != 0;
	public event EventHandler? Tick;

	public void Start()
	{
		Stop();
		var generation = ++_generation;
		_source = GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, (uint)Math.Max(1, Interval.TotalMilliseconds), () =>
		{
			if (generation != _generation)
				return false;
			var repeat = IsRepeating;
			if (!repeat)
				_source = 0;
			LinuxDispatcher.Run(() => Tick?.Invoke(this, EventArgs.Empty));
			return repeat && generation == _generation && _source != 0;
		});
	}

	public void Stop()
	{
		_generation++;
		if (_source != 0)
			GLib.Functions.SourceRemove(_source);
		_source = 0;
	}
}

/// <summary>
/// Drives MAUI animations from a window's GDK frame clock (gtk_widget_add_tick_callback), so they step with the
/// display's refresh; with no window on screen yet, a GLib timeout at <see cref="Ticker.MaxFps"/> stands in.
/// </summary>
sealed class LinuxTicker : MgTicker
{
	internal static LinuxTicker? Instance { get; private set; }

	LinuxMgWindowHost? _host;
	uint _tick;
	uint _timeout;

	public LinuxTicker() => Instance = this;

	public override bool IsRunning => _tick != 0 || _timeout != 0;

	public override void Start()
	{
		if (IsRunning)
			return;
		var host = (MgMauiApplication.Current as LinuxMgApplication)?.WindowHosts.FirstOrDefault(h => h.IsMapped);
		if (host is not null)
		{
			_host = host;
			_tick = host.AddTickCallback(() =>
			{
				Fire?.Invoke();
				return _tick != 0;
			});
			return;
		}
		_timeout = GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, (uint)(1000 / Math.Max(1, MaxFps)), () =>
		{
			Fire?.Invoke();
			// Move to a frame clock once a window is on screen.
			if (_timeout != 0 && (MgMauiApplication.Current as LinuxMgApplication)?.WindowHosts.Any(h => h.IsMapped) == true)
			{
				_timeout = 0;
				Start();
				return false;
			}
			return _timeout != 0;
		});
	}

	public override void Stop()
	{
		if (_tick != 0)
			_host?.RemoveTickCallback(_tick);
		_tick = 0;
		_host = null;
		if (_timeout != 0)
			GLib.Functions.SourceRemove(_timeout);
		_timeout = 0;
	}

	/// <summary>The window whose frame clock drove animations closed: carry on with another.</summary>
	internal void OnHostClosed(LinuxMgWindowHost host)
	{
		if (_host != host || _tick == 0)
			return;
		_tick = 0;
		_host = null;
		Start();
	}
}

/// <summary>The app's identity from the runtime config (written by the host's build targets) or the process.</summary>
sealed class LinuxAppInfo : IAppInfo
{
	internal static string? Setting(string name) => AppContext.GetData("Platform.Maui.Graphics." + name) as string is { Length: > 0 } value ? value : null;

	static string ProcessName => System.Diagnostics.Process.GetCurrentProcess().ProcessName;

	public string PackageName => Setting("ApplicationId") ?? ProcessName;
	public string Name => Setting("ApplicationTitle") ?? ProcessName;
	public string VersionString => Setting("ApplicationDisplayVersion") ?? "1.0";
	public Version Version => Version.TryParse(VersionString, out var v) ? v : new Version(1, 0);
	public string BuildString => Setting("ApplicationVersion") ?? "1";
	public AppTheme RequestedTheme => LinuxTheme.Current;
	public AppPackagingModel PackagingModel => AppPackagingModel.Unpackaged;
	public LayoutDirection RequestedLayoutDirection
		=> System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;
	public void ShowSettingsUI()
	{
		// GNOME's Settings, if it is there; other desktops have no common way to open an app's settings.
		try
		{
			System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("gnome-control-center") { UseShellExecute = false });
		}
		catch (Exception)
		{
		}
	}
}
