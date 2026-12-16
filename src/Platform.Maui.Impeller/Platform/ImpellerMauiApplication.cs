using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Handlers;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// The platform-neutral part of a Impeller-drawn MAUI app: builds the MauiApp, creates windows (each a
/// <see cref="ImpellerRoot"/> on a host surface) and relays window lifecycle and the system theme to MAUI. Each host
/// subclasses it (the browser's, the AppKit one, ...) to supply native windows and start the run loop.
/// </summary>
public abstract class ImpellerMauiApplication : IPlatformApplication
{
	readonly Dictionary<IWindow, (ImpellerRoot Root, IImpellerWindowHost Host)> _windows = new();
	ImpellerMauiContext _applicationContext = null!;
	IApplication _application = null!;
	IWindow? _activeWindow;

	public static ImpellerMauiApplication Current =>
		IPlatformApplication.Current as ImpellerMauiApplication ?? throw new InvalidOperationException("No Impeller platform application is running.");

	public IServiceProvider Services { get; protected set; } = null!;

	public IApplication Application => _application;

	public IEnumerable<IWindow> Windows => _windows.Keys;

	/// <summary>The roots of the open windows.</summary>
	internal IEnumerable<ImpellerRoot> Roots => _windows.Values.Select(entry => entry.Root);

	public IWindow? ActiveWindow => _activeWindow;

	protected abstract MauiApp CreateMauiApp();

	/// <summary>Creates the platform window (and its GPU surface) that will show <paramref name="window"/>.</summary>
	protected abstract IImpellerWindowHost CreateWindowHost(IWindow window);

	/// <summary>The theme the platform reports at startup.</summary>
	protected virtual AppTheme InitialSystemTheme => AppTheme.Light;

	/// <summary>Builds MAUI and opens the first window. Call on the UI thread once the platform is ready.</summary>
	protected void StartMaui()
	{
		IPlatformApplication.Current = this;
		ImpellerTheme.SystemTheme = InitialSystemTheme;

		var mauiApp = CreateMauiApp();
		if (mauiApp.Services.GetService<ImpellerBackendMarker>() is null)
			throw new InvalidOperationException("The MauiApp wasn't built for the Impeller backend: call the host's UseMauiAppImpeller...<App>() instead of UseMauiApp<App>().");

		var rootContext = new ImpellerMauiContext(mauiApp.Services);
		_applicationContext = rootContext.MakeApplicationScope(this);
		Services = _applicationContext.Services;

		_application = Services.GetRequiredService<IApplication>();
		ImpellerTheme.UserTheme = _application.UserAppTheme;

		var appHandler = new ApplicationHandler();
		appHandler.SetMauiContext(_applicationContext);
		appHandler.SetVirtualView(_application);

		OpenWindow(null);
		OnStarted();
	}

	/// <summary>Called once the application and its first window are running.</summary>
	protected virtual void OnStarted()
	{
	}

	/// <summary>Opens a window for the app (the first at startup, others for Application.OpenWindow).</summary>
	public void OpenWindow(Microsoft.Maui.Handlers.OpenWindowRequest? request)
	{
		var activationState = request?.State is { } state
			? new ActivationState(_applicationContext, state)
			: new ActivationState(_applicationContext);
		var virtualWindow = _application.CreateWindow(activationState);

		var host = CreateWindowHost(virtualWindow);
		var root = new ImpellerRoot(host) { VirtualWindow = virtualWindow };
		host.Attach(root);

		var windowContext = _applicationContext.MakeWindowScope(root);
		windowContext.AddSpecific(host);

		var windowHandler = new WindowHandler();
		windowHandler.SetMauiContext(windowContext);
		windowHandler.SetVirtualView(virtualWindow);

		_windows[virtualWindow] = (root, host);
		ImpellerAccessibilityDump.AttachIfRequested(root, _windows.Count - 1);
		root.OnHostResized();
		virtualWindow.Created();
		OnWindowActivated(root);
	}

	/// <summary>Application.CloseWindow: closes the platform window, which then reports <see cref="OnWindowClosed"/>.</summary>
	public void CloseWindow(IWindow window)
	{
		if (_windows.TryGetValue(window, out var entry))
		{
			entry.Host.Close();
			OnWindowClosed(entry.Root);
		}
	}

	public void ActivateWindow(IWindow window)
	{
		if (_windows.TryGetValue(window, out var entry))
			OnWindowActivated(entry.Root);
	}

	/// <summary>The host's platform window was closed (by the user or by <see cref="CloseWindow"/>).</summary>
	public void OnWindowClosed(ImpellerRoot root)
	{
		if (root.VirtualWindow is not { } window || !_windows.Remove(window))
			return;
		if (_activeWindow == window)
		{
			_activeWindow = null;
			window.Deactivated();
		}
		window.Destroying();
		root.Dispose();
		if (_windows.Count == 0)
			OnLastWindowClosed();
	}

	/// <summary>Every window has closed. Desktop hosts quit here by default.</summary>
	protected virtual void OnLastWindowClosed()
	{
	}

	public void OnWindowActivated(ImpellerRoot root)
	{
		var window = root.VirtualWindow;
		if (window is null || _activeWindow == window)
			return;
		var previous = _activeWindow;
		_activeWindow = window;
		previous?.Deactivated();
		window.Activated();
	}

	public void OnWindowDeactivated(ImpellerRoot root)
	{
		root.OnHostDeactivated();
		if (root.VirtualWindow is { } window && _activeWindow == window)
		{
			_activeWindow = null;
			window.Deactivated();
		}
	}

	/// <summary>The app went to the background (or a browser tab was hidden): MAUI's Stopped.</summary>
	public void OnStopped()
	{
		foreach (var window in _windows.Keys)
			window.Stopped();
	}

	/// <summary>The app came back to the foreground: MAUI's Resumed.</summary>
	public void OnResumed()
	{
		foreach (var window in _windows.Keys)
			window.Resumed();
	}

	/// <summary>The platform's light/dark setting changed.</summary>
	public void SetSystemTheme(AppTheme theme)
	{
		if (ImpellerTheme.SystemTheme == theme)
			return;
		ImpellerTheme.SystemTheme = theme;
		ImpellerTheme.RaiseChanged();
		_application?.ThemeChanged();
	}
}

/// <summary>Registered by UseMauiAppImpeller so the application can tell the MauiApp was built for this backend.</summary>
public sealed class ImpellerBackendMarker
{
}

public class ImpellerMauiContext : IMauiContext
{
	readonly WrappedServiceProvider _services;
	readonly Lazy<IMauiHandlersFactory> _handlers;

	public ImpellerMauiContext(IServiceProvider services)
	{
		_services = new WrappedServiceProvider(services ?? throw new ArgumentNullException(nameof(services)));
		_handlers = new Lazy<IMauiHandlersFactory>(() => _services.GetRequiredService<IMauiHandlersFactory>());
	}

	public IServiceProvider Services => _services;

	public IMauiHandlersFactory Handlers => _handlers.Value;

	public void AddSpecific<TService>(TService instance) where TService : class
		=> _services.AddSpecific(typeof(TService), static state => state, instance);

	public void AddWeakSpecific<TService>(TService instance) where TService : class
		=> _services.AddSpecific(typeof(TService), static state => ((WeakReference)state).Target, new WeakReference(instance));

	public ImpellerMauiContext MakeApplicationScope(IPlatformApplication platformApp)
	{
		var appContext = new ImpellerMauiContext(Services);
		appContext.AddSpecific(platformApp);
		return appContext;
	}

	public ImpellerMauiContext MakeWindowScope(ImpellerRoot root)
	{
		var windowContext = new ImpellerMauiContext(Services);
		windowContext.AddWeakSpecific(root);
		return windowContext;
	}

	/// <summary>
	/// Adds the application and window to the app's services. Keyed lookups pass through: MAUI's AlertManager finds the
	/// backend's dialogs as keyed delegates, so the provider must stay an <see cref="IKeyedServiceProvider"/>.
	/// </summary>
	sealed class WrappedServiceProvider(IServiceProvider inner) : IKeyedServiceProvider
	{
		readonly ConcurrentDictionary<Type, (object State, Func<object, object?> Getter)> _scopeStatic = new();

		public object? GetService(Type serviceType)
			=> _scopeStatic.TryGetValue(serviceType, out var scope) ? scope.Getter(scope.State) : inner.GetService(serviceType);

		public object? GetKeyedService(Type serviceType, object? serviceKey)
			=> (inner as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey);

		public object GetRequiredKeyedService(Type serviceType, object? serviceKey)
			=> (inner as IKeyedServiceProvider)?.GetRequiredKeyedService(serviceType, serviceKey)
				?? throw new InvalidOperationException($"No keyed service is registered for the key '{serviceKey}'.");

		public void AddSpecific(Type type, Func<object, object?> getter, object state) => _scopeStatic[type] = (state, getter);
	}
}
