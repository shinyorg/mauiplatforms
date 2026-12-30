using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui;
using Microsoft.Maui.Animations;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Hosting;
using Platform.Maui.Impeller.Tests.Text;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Platform.Maui.Impeller.Tests.Accessibility;

/// <summary>A window with no surface: the scene lays out and reads its accessibility tree, nothing is drawn on screen.</summary>
sealed class TestWindowHost(double width = 400, double height = 800) : IImpellerWindowHost
{
	public ImpellerRoot? Root { get; private set; }

	public void Attach(ImpellerRoot root) => Root = root;

	public Size Size { get; set; } = new(width, height);

	/// <summary>A phone's status bar, notch and home indicator, when a test sets them.</summary>
	public Thickness SafeAreaInsets { get; set; }

	public double Scale => 1;

	public int FrameRequests { get; private set; }

	public void RequestFrame() => FrameRequests++;

	public void SetCursor(ImpellerCursor cursor)
	{
	}

	public void SetTitle(string? title)
	{
	}

	/// <summary>What the scene last told the host about the focused text field.</summary>
	public ImpellerTextInputState? TextInput { get; private set; }

	public void UpdateTextInput(ImpellerTextInputState? state) => TextInput = state;

	public IImpellerClipboard Clipboard { get; } = new InProcessClipboard();

	public void Close()
	{
	}
}

/// <summary>Runs posted work when the test pumps it (no thread of its own), so tests stay deterministic.</summary>
sealed class TestDispatcher : IDispatcher
{
	readonly Queue<Action> _queue = new();

	public bool IsDispatchRequired => false;

	public bool Dispatch(Action action)
	{
		_queue.Enqueue(action);
		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action)
	{
		_queue.Enqueue(action);
		return true;
	}

	public IDispatcherTimer CreateTimer() => new TestTimer();

	/// <summary>Runs everything posted so far (and what that posts), up to a bound.</summary>
	public void Pump()
	{
		for (var i = 0; i < 1000 && _queue.Count > 0; i++)
			_queue.Dequeue()();
	}

	sealed class TestTimer : IDispatcherTimer
	{
		public TimeSpan Interval { get; set; }
		public bool IsRepeating { get; set; }
		public bool IsRunning { get; private set; }
		public event EventHandler? Tick;
		public void Start() => IsRunning = true;
		public void Stop() => IsRunning = false;
		internal void Fire() => Tick?.Invoke(this, EventArgs.Empty);
	}
}

sealed class TestDispatcherProvider : IDispatcherProvider
{
	public static readonly TestDispatcher Dispatcher = new();

	public IDispatcher? GetForCurrentThread() => Dispatcher;
}

sealed class TestTicker : ImpellerTicker
{
	public bool IsSystemEnabled => SystemEnabled;
}

/// <summary>The test app: each window shows the page the test asks for.</summary>
sealed class TestApp : Application
{
	internal static Func<Page> NextPage { get; set; } = () => new ContentPage();

	protected override Window CreateWindow(IActivationState? activationState) => new(NextPage());
}

/// <summary>
/// A headless Impeller platform application: MAUI with the drawn handlers, a dispatcher the tests pump, and windows on
/// <see cref="TestWindowHost"/>. One per test process (MAUI's IPlatformApplication.Current is static).
/// </summary>
sealed class TestImpellerApplication : ImpellerMauiApplication
{
	static TestImpellerApplication? s_current;
	static readonly object s_lock = new();

	public static TestImpellerApplication Instance
	{
		get
		{
			lock (s_lock)
			{
				if (s_current is null)
				{
					DispatcherProvider.SetCurrent(new TestDispatcherProvider());
					s_current = new TestImpellerApplication();
					s_current.Start();
				}
				return s_current;
			}
		}
	}

	TestWindowHost? _lastHost;

	void Start()
	{
		// No host font provider: every view without a family measures with the test font.
		_ = TestFonts.OpenSansFace;
		TestApp.NextPage = () => new ContentPage();
		StartMaui();
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp(static _ => new TestApp());
		builder.ConfigureImpellerBackend();
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new TestDispatcherProvider());
		builder.Services.AddScoped(static svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new TestTicker());
		return builder.Build();
	}

	protected override IImpellerWindowHost CreateWindowHost(IWindow window) => _lastHost = new TestWindowHost();

	/// <summary>Opens a window showing <paramref name="page"/>, laid out, and returns its scene.</summary>
	public ImpellerRoot Open(Func<Page> page, double width = 400, double height = 800, Thickness safeArea = default)
	{
		TestApp.NextPage = page;
		OpenWindow(null);
		var host = _lastHost!;
		host.Size = new Size(width, height);
		host.SafeAreaInsets = safeArea;
		var root = host.Root!;
		root.OnHostResized();
		Settle(root);
		return root;
	}

	/// <summary>Lays the scene out until it stops asking for more (realized list items lay out on a second pass).</summary>
	public static void Settle(ImpellerRoot root)
	{
		for (var i = 0; i < 6; i++)
		{
			TestDispatcherProvider.Dispatcher.Pump();
			root.InvalidateLayout();
			root.UpdateLayout();
		}
		TestDispatcherProvider.Dispatcher.Pump();
	}
}

[CollectionDefinition("Impeller app", DisableParallelization = true)]
public sealed class ImpellerAppCollection
{
}
