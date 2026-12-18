using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DevFlow.Agent.Core;
using Microsoft.Maui.DevFlow.Logging;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.Platform.Drawn.DevFlow;

/// <summary>
/// The app's DevFlow identity: set by the module initializer the package's build targets generate into the app
/// (project file, target framework, session id and port, as the stock agent reads them from assembly metadata).
/// </summary>
public static class DrawnDevFlowIdentity
{
	public static string? Project { get; private set; }

	public static string? TargetFramework { get; private set; }

	public static string? SessionId { get; private set; }

	public static int? Port { get; private set; }

	public static void Set(string project, string targetFramework, string sessionId, int port)
	{
		Project = string.IsNullOrEmpty(project) ? null : project;
		TargetFramework = string.IsNullOrEmpty(targetFramework) ? null : targetFramework;
		SessionId = string.IsNullOrEmpty(sessionId) ? null : sessionId;
		Port = port > 0 ? port : null;
	}
}

public static class DrawnDevFlowExtensions
{
	/// <summary>
	/// Adds the MAUI DevFlow agent to an app on a drawn backend (call it after the backend's adapter:
	/// <c>UseDrawnSkia()</c>, <c>UseDrawnImpeller()</c> or <c>UseDrawnGraphics()</c>). The agent registers with the
	/// DevFlow broker and starts when the app's first window is up, so <c>maui devflow</c> finds it. Use it in Debug
	/// builds only.
	/// </summary>
	public static MauiAppBuilder AddMauiDevFlowAgent(this MauiAppBuilder builder, Action<AgentOptions>? configure = null)
	{
		var options = new AgentOptions
		{
			// DevFlow's CLI takes a new lease in every process and never gives it back, so with the agent's 10 s lease each
			// command was refused for up to 10 s after the one before ("Another DevFlow session is driving this app").
			// This is the agent's own lease, used when no broker runs; a broker keeps its own (10 s, not configurable).
			// A second (the least DevFlow allows) after a command, the next can take it. `maui devflow batch` runs commands
			// under one lease with no wait either way.
			MutationLeaseTimeoutMs = 1000,
		};
		configure?.Invoke(options);
		// A browser can't listen for the CLI; its agent needs DevFlow's broker tunnel (dotnet/maui-labs#887).
		if (!options.Enabled || OperatingSystem.IsBrowser())
			return builder;

		var appName = AppDomain.CurrentDomain.FriendlyName;
		var project = DrawnDevFlowIdentity.Project ?? appName + ".csproj";
		var tfm = DrawnDevFlowIdentity.TargetFramework ?? "unknown";
		var sessionId = DrawnDevFlowIdentity.SessionId;

		// The broker hands out a port (or keeps the one asked for) and lets `maui devflow` find the app.
		BrokerRegistration? broker = null;
		var customPort = options.Port != AgentOptions.DefaultPort;
		try
		{
			broker = new BrokerRegistration(project, tfm, DrawnAgentService.HostPlatformName, appName, sessionId);
			if (customPort)
				broker.CurrentPort = options.Port;
			var assigned = Task.Run(() => broker.TryRegisterAsync(TimeSpan.FromSeconds(5))).GetAwaiter().GetResult();
			if (assigned is { } port)
			{
				options.Port = port;
				Console.WriteLine($"[Platform.Maui.Drawn.DevFlow] Broker assigned port {port}");
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[Platform.Maui.Drawn.DevFlow] Broker registration failed: {ex.Message}");
			broker?.Dispose();
			broker = null;
		}
		if (!customPort && broker?.AssignedPort is null && DrawnDevFlowIdentity.Port is { } configured)
			options.Port = configured;

		var service = new DrawnAgentService(options);
		service.SetSessionId(sessionId);
		if (broker is not null)
		{
			broker.CurrentPort = options.Port;
			service.SetBrokerRegistration(broker);
		}
		builder.Services.AddSingleton<DevFlowAgentService>(service);
		builder.Services.AddSingleton<MauiDevFlowAgentService>(service);

		if (options.EnableFileLogging)
		{
			var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "mauidevflow-logs");
			var logProvider = new FileLogProvider(logDir, options.MaxLogFileSize, options.MaxLogFiles);
			service.SetLogProvider(logProvider);
			if (options.CaptureILogger)
				builder.Logging.AddProvider(logProvider);
			if (options.CaptureConsole || options.CaptureTrace)
				new ConsoleLogCapture(logProvider.Writer).Install(captureConsole: options.CaptureConsole, captureTrace: options.CaptureTrace);
		}

		if (options.EnableNetworkMonitoring)
		{
			var store = service.NetworkStore;
			var maxBody = options.MaxNetworkBodySize;
			builder.Services.AddSingleton(store);
			builder.Services.ConfigureHttpClientDefaults(http
				=> http.AddHttpMessageHandler(() => new Microsoft.Maui.DevFlow.Agent.Core.Network.DevFlowHttpHandler(store, maxBody)));
		}

		builder.Services.AddSingleton<IMauiInitializeService>(new DrawnAgentStarter(service));
		return builder;
	}

	/// <summary>Starts the registered agent now (<see cref="AddMauiDevFlowAgent"/> starts it by itself once the app has a window).</summary>
	public static void StartDevFlowAgent(this Application app)
	{
		ArgumentNullException.ThrowIfNull(app);
		var services = app.Handler?.MauiContext?.Services
			?? throw new InvalidOperationException("The MAUI application handler is not initialized. Start DevFlow after the first window is created.");
		services.GetRequiredService<MauiDevFlowAgentService>().Start(app, app.Dispatcher);
	}
}

/// <summary>
/// Starts the agent once the app has its first window. Hosts differ in when that is (and none raises a common
/// lifecycle event for it), so it looks every 100 ms from app start, for up to a minute.
/// </summary>
sealed class DrawnAgentStarter(DrawnAgentService service) : IMauiInitializeService
{
	public void Initialize(IServiceProvider services) => _ = WaitAndStartAsync();

	async Task WaitAndStartAsync()
	{
		for (var attempt = 0; attempt < 600; attempt++)
		{
			await Task.Delay(100).ConfigureAwait(false);
			if (Application.Current is { Windows.Count: > 0 } app)
			{
				await app.Dispatcher.DispatchAsync(() => service.Start(app, app.Dispatcher));
				Console.WriteLine($"[Platform.Maui.Drawn.DevFlow] Agent started on {DrawnPlatform.CurrentOrNull?.Backend ?? "?"} ({DrawnAgentService.HostPlatformName})");
				return;
			}
		}
		Console.WriteLine("[Platform.Maui.Drawn.DevFlow] No window appeared within a minute: the agent wasn't started (call app.StartDevFlowAgent()).");
	}
}
