using System.Runtime.InteropServices.JavaScript;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using Microsoft.Maui.Platform.Web.Handlers;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Entry point for a MAUI app running in the browser on WebAssembly. Subclass it, return
/// your <see cref="MauiApp"/> from <see cref="CreateMauiApp"/>, and await <see cref="RunAsync"/> from Main.
/// </summary>
public abstract class WebMauiApplication : IPlatformApplication
{
	/// <summary>Where the backend's static web assets are served from.</summary>
	public static string ContentPath => MauiWebAssets.ContentPath;

	readonly Dictionary<IWindow, WebWindow> _windows = new();
	WebMauiContext _applicationContext = null!;
	IApplication _application = null!;

	public static WebMauiApplication Current =>
		IPlatformApplication.Current as WebMauiApplication ?? throw new InvalidOperationException("No web platform application is running.");

	public IServiceProvider Services { get; protected set; } = null!;

	public IApplication Application => _application;

	/// <summary>The document's base URI, which relative app resources resolve against.</summary>
	public static string BaseUri { get; private set; } = "/";

	/// <summary>
	/// CSS selector of the element to host the app in. Defaults to the document body.
	/// </summary>
	protected virtual string? HostElementSelector => null;

	protected abstract MauiApp CreateMauiApp();

	/// <summary>
	/// Raised for an exception that nothing caught: from an <c>async void</c> event handler, a dispatched action,
	/// a timer or an animation frame. It has already been written to the browser console. The app keeps running
	/// (<see cref="UnhandledExceptionEventArgs.IsTerminating"/> is false), since on WebAssembly letting it through
	/// would end the .NET runtime for the whole page.
	/// </summary>
	public static event EventHandler<UnhandledExceptionEventArgs>? UnhandledException;

	internal static void ReportUnhandledException(string context, Exception exception)
	{
		Console.Error.WriteLine($"[maui-web] {context} failed: {exception}");
		try
		{
			UnhandledException?.Invoke(null, new UnhandledExceptionEventArgs(exception, isTerminating: false));
		}
		catch (Exception handlerException)
		{
			Console.Error.WriteLine($"[maui-web] UnhandledException handler failed: {handlerException}");
		}
	}

	/// <summary>Starts MAUI. The returned task completes once the first window is displayed.</summary>
	public async Task RunAsync()
	{
		var baseUri = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsString("baseURI") ?? "/";
		await JSHost.ImportAsync(Dom.Module, new Uri(new Uri(baseUri), MauiWebAssets.MauiWebJs).ToString());
		BaseUri = Dom.Init();
		WebSplashScreen.OnModuleLoaded();

		// Like the native platforms' UI threads: continuations and async void failures go through the dispatcher.
		WebSynchronizationContext.Install();

		IPlatformApplication.Current = this;

		var mauiApp = CreateMauiApp();
		if (mauiApp.Services.GetService<IDispatcherProvider>() is not WebDispatcherProvider)
			throw new InvalidOperationException(
				"The MauiApp wasn't built for the browser: call builder.UseMauiAppWeb(_ => new App()) instead of UseMauiApp<App>() " +
				"(in a single project, inside #if BROWSER).");
		var rootContext = new WebMauiContext(mauiApp.Services);
		_applicationContext = rootContext.MakeApplicationScope(this);
		Services = _applicationContext.Services;

		WebTheme.Start();
		_application = Services.GetRequiredService<IApplication>();
		InvokeLifecycleEvents<WebLifecycle.OnMauiApplicationCreated>(nameof(WebLifecycle.OnMauiApplicationCreated), del => del(_application));

		var appHandler = new ApplicationHandler();
		appHandler.SetMauiContext(_applicationContext);
		appHandler.SetVirtualView(_application);

		CreateWindow(null);
		WebSplashScreen.OnFirstWindowShown();
		WebPageVisibility.Start(this);
		OnStarted();
	}

	/// <summary>Called once the application and its first window are running.</summary>
	protected virtual void OnStarted()
	{
	}

	internal IEnumerable<IWindow> Windows => _windows.Keys;

	internal void CreateWindow(Microsoft.Maui.Handlers.OpenWindowRequest? request)
	{
		var activationState = request?.State is { } state
			? new ActivationState(_applicationContext, state)
			: new ActivationState(_applicationContext);
		var virtualWindow = _application.CreateWindow(activationState);

		var host = HostElementSelector is { } selector
			? new WebElement(Dom.QuerySelector(selector) ?? throw new InvalidOperationException($"No element matches '{selector}'."))
			: new WebElement(Dom.GetBody());

		// The first window fills the page; windows opened after it float above it in frames of their own.
		WebWindowFrame? frame = null;
		if (_windows.Count > 0)
		{
			frame = new WebWindowFrame(host, virtualWindow, () => _application.CloseWindow(virtualWindow), () => Activate(virtualWindow));
			host = frame.Body;
		}

		var platformWindow = new WebWindow(host) { Frame = frame };
		if (frame is null)
			platformWindow.Root.OnPointer("pointerdown", (_, _, _) => Activate(virtualWindow));

		var windowContext = _applicationContext.MakeWindowScope(platformWindow);
		windowContext.AddSpecific(platformWindow);

		var windowHandler = new WindowHandler();
		windowHandler.SetMauiContext(windowContext);
		windowHandler.SetVirtualView(virtualWindow);

		_windows[virtualWindow] = platformWindow;
		frame?.Report();
		InvokeLifecycleEvents<WebLifecycle.OnWindowCreated>(nameof(WebLifecycle.OnWindowCreated), del => del(platformWindow));

		virtualWindow.Created();
		Activate(virtualWindow);
	}

	IWindow? _activeWindow;

	/// <summary>The window the user last clicked into.</summary>
	internal IWindow? ActiveWindow => _activeWindow;

	/// <summary>Brings a framed window to the front and makes it the active window (Application.ActivateWindow).</summary>
	internal void ActivateWindow(IWindow window)
	{
		if (_windows.TryGetValue(window, out var platformWindow))
			platformWindow.Frame?.BringToFront();
		Activate(window);
	}

	/// <summary>Makes <paramref name="window"/> the active window, as clicking into it does on a desktop.</summary>
	void Activate(IWindow window)
	{
		if (_activeWindow == window || !_windows.ContainsKey(window))
			return;
		var previous = _activeWindow;
		_activeWindow = window;
		previous?.Deactivated();
		window.Activated();
	}

	internal void CloseWindow(IWindow virtualWindow)
	{
		if (!_windows.Remove(virtualWindow, out var platformWindow))
			return;
		if (_activeWindow == virtualWindow)
		{
			_activeWindow = null;
			virtualWindow.Deactivated();
		}
		virtualWindow.Destroying();
		platformWindow.Close();
		// The window below becomes the active one, as on a desktop.
		if (_windows.Keys.LastOrDefault() is { } next)
			Activate(next);
	}

	internal void InvokeLifecycleEvents<TDelegate>(string eventName, Action<TDelegate> action)
		where TDelegate : Delegate
	{
		Services?.GetService<ILifecycleEventService>()?.InvokeEvents(eventName, action);
	}
}
