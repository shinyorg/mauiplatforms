using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;

namespace SampleGallery;

/// <summary>
/// The verification hooks the mobile heads (iOS, Android) share, driven by environment variables:
/// <list type="bullet">
/// <item>SKIA_SNAPSHOT=/path/to.png: the first window, as Skia drew it, to a PNG once it has settled.</item>
/// <item>SKIA_PAGE="Page title": opens that gallery page at launch.</item>
/// <item>SKIA_TOUR=/path/to/folder: opens every gallery page in turn, writes each to a PNG there and logs backend errors
/// after a "[tour] page" marker, then quits.</item>
/// <item>SKIA_OVERSCROLL=pixels: once the page is up, drags the page's largest vertical scroll view down by that much with
/// a simulated touch and holds it for 4 s (time for <c>xcrun simctl io booted screenshot</c>), then releases and logs
/// the spring back; then flings it into its top and logs the bounce. Lines start with "[overscroll]".</item>
/// <item>SKIA_WINDOWS=/path/to/folder: Application.OpenWindow opens a second window, both windows are written to PNGs
/// there, the first is activated again and the second closed (Application.CloseWindow), then the app quits. Lines start
/// with "[windows]" and log each window's lifecycle events.</item>
/// <item>SKIA_FOCUS=down,down,right: moves focus that way, as a directional remote does (SkiaRoot.MoveFocus; the tvOS
/// host's Siri Remote), one step every half second from 2 s in, logging each "[focus]" step.</item>
/// </list>
/// A relative path is taken from the app's own data folder.
/// </summary>
public static class SkiaVerification
{
	/// <summary>Starts whatever the environment asks for. <paramref name="quit"/> ends the app after a tour.</summary>
	public static void Run(SkiaMauiApplication app, Action quit)
	{
		SkiaDiagnostics.UnhandledException += (_, e) => Console.Error.WriteLine($"[skia] {e.ExceptionObject}");
		var dispatcher = Dispatcher.GetForCurrentThread()!;
		if (Environment.GetEnvironmentVariable("SKIA_TOUR") is { Length: > 0 } tour)
		{
			Tour(app, Resolve(tour), dispatcher, quit);
			return;
		}
		if (Environment.GetEnvironmentVariable("SKIA_WINDOWS") is { Length: > 0 } windows)
		{
			Windows(app, Resolve(windows), dispatcher, quit);
			return;
		}
		if (Environment.GetEnvironmentVariable("SKIA_PAGE") is { Length: > 0 } page)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
		if (double.TryParse(Environment.GetEnvironmentVariable("SKIA_OVERSCROLL"), System.Globalization.CultureInfo.InvariantCulture, out var pull))
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(3.5), () => Overscroll(app, pull, dispatcher));
		var moves = Environment.GetEnvironmentVariable("SKIA_FOCUS") is { Length: > 0 } focus
			? focus.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Direction).ToList()
			: [];
		foreach (var (direction, i) in moves.Select((d, i) => (d, i)))
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2 + i * 0.5), () => MoveFocus(app, direction));
		if (Environment.GetEnvironmentVariable("SKIA_SNAPSHOT") is not { Length: > 0 } path)
			return;
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2.5 + moves.Count * 0.5), () =>
		{
			if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is not SkiaRoot root)
				return;
			var file = Resolve(path);
			Save(root, file);
			Console.WriteLine($"Snapshot written to {file}");
		});
	}

	static SkiaFocusDirection Direction(string name) => name.ToLowerInvariant() switch
	{
		"up" => SkiaFocusDirection.Up,
		"left" => SkiaFocusDirection.Left,
		"right" => SkiaFocusDirection.Right,
		_ => SkiaFocusDirection.Down,
	};

	/// <summary>One SKIA_FOCUS step.</summary>
	static void MoveFocus(SkiaMauiApplication app, SkiaFocusDirection direction)
	{
		if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is not SkiaRoot root)
			return;
		var moved = root.MoveFocus(direction);
		var focused = root.FocusedView;
		Console.WriteLine($"[focus] {direction}: {(moved ? "moved" : "stayed")}, focused {(focused is null ? "nothing" : $"{focused.Semantics.Description ?? "(no description)"} at {focused.BoundsInRoot()}")}");
	}

	/// <summary>The SKIA_OVERSCROLL check: a held pull past the top, its spring back, then a fling's bounce.</summary>
	static void Overscroll(SkiaMauiApplication app, double pull, IDispatcher dispatcher)
	{
		if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is not SkiaRoot root)
			return;
		var scroll = ScrollViews(root)
			.Where(s => s.ContentSize.Height > s.Height + 1)
			.OrderByDescending(s => s.Width * s.Height)
			.FirstOrDefault();
		if (scroll is null)
		{
			Console.WriteLine("[overscroll] no vertical scroll view on this page");
			return;
		}
		var bounds = scroll.BoundsInRoot();
		var x = bounds.Center.X;
		var top = bounds.Top + bounds.Height * 0.3;
		void Touch(int kind, double y)
		{
			var p = new Microsoft.Maui.Graphics.Point(x, y);
			if (kind == 0)
				root.OnPointerPressed(42, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
			else if (kind == 1)
				root.OnPointerMoved(42, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
			else
				root.OnPointerReleased(42, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		}
		var style = SkiaTheme.Current.Controls.EffectiveOverscroll;
		Console.WriteLine($"[overscroll] {scroll.GetType().Name} {bounds.Width:0}x{bounds.Height:0}, content {scroll.ContentSize.Height:0}; style limit {style.Limit}, resistance {style.Resistance}, stiffness {style.Stiffness}");

		scroll.ScrollTo(0, 0, animated: false);
		Touch(0, top);
		for (var i = 1; i <= 20; i++)
			Touch(1, top + pull * i / 20);
		Console.WriteLine($"[overscroll] pulled {pull:0}: content at {scroll.ScrollOffset.Y:0.0} (past the top by {-scroll.ScrollOffset.Y:0.0})");
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(4), () =>
		{
			Touch(2, top + pull);
			Console.WriteLine($"[overscroll] released at {scroll.ScrollOffset.Y:0.0}");
			var t = 0;
			void Watch()
			{
				t += 100;
				Console.WriteLine($"[overscroll] +{t} ms: {scroll.ScrollOffset.Y:0.0}");
				if (t < 800)
				{
					dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), Watch);
					return;
				}
				Fling();
			}
			dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), Watch);
		});

		// A quick flick down from a little way in: the fling reaches the top and bounces past it.
		void Fling()
		{
			scroll.ScrollTo(0, Math.Min(300, scroll.ContentSize.Height - scroll.Height), animated: false);
			var min = 0.0;
			void Track(TimeSpan _)
			{
				min = Math.Min(min, scroll.ScrollOffset.Y);
				if (scroll.IsOverscrolled || scroll.ScrollOffset.Y > 0.5)
					root.RequestAnimationFrame(Track);
				else
					Console.WriteLine($"[overscroll] fling bounced {-min:0.0} past the top and settled at {scroll.ScrollOffset.Y:0.0}");
			}
			// Five moves 16 ms apart, 40 each: about 2500 per second.
			var step = 0;
			void Move()
			{
				step++;
				if (step <= 5)
				{
					Touch(1, top + 40 * step);
					dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(16), Move);
					return;
				}
				Touch(2, top + 200);
				Console.WriteLine($"[overscroll] flung from {scroll.ScrollOffset.Y:0.0}");
				root.RequestAnimationFrame(Track);
			}
			Touch(0, top);
			dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(16), Move);
		}
	}

	/// <summary>The SKIA_WINDOWS check: Application.OpenWindow, ActivateWindow and CloseWindow on the platform's own windows.</summary>
	static void Windows(SkiaMauiApplication app, string folder, IDispatcher dispatcher, Action quit)
	{
		Directory.CreateDirectory(folder);
		void Log(string line) => Console.Error.WriteLine($"[windows] {line}");
		void Watch(Microsoft.Maui.Controls.Window window)
		{
			window.Activated += (_, _) => Log($"{window.Title}: Activated");
			window.Deactivated += (_, _) => Log($"{window.Title}: Deactivated");
			window.Stopped += (_, _) => Log($"{window.Title}: Stopped");
			window.Resumed += (_, _) => Log($"{window.Title}: Resumed");
			window.Destroying += (_, _) => Log($"{window.Title}: Destroying");
		}
		var first = app.Application as Microsoft.Maui.Controls.Application;
		if (first?.Windows.FirstOrDefault() is { } main)
		{
			main.Title = "Gallery";
			Watch(main);
		}
		var second = new Microsoft.Maui.Controls.Window(new Microsoft.Maui.Controls.ContentPage
		{
			BackgroundColor = Microsoft.Maui.Graphics.Colors.Teal,
			Content = new Microsoft.Maui.Controls.Label
			{
				Text = "Second window",
				FontSize = 32,
				TextColor = Microsoft.Maui.Graphics.Colors.White,
				HorizontalOptions = Microsoft.Maui.Controls.LayoutOptions.Center,
				VerticalOptions = Microsoft.Maui.Controls.LayoutOptions.Center,
			},
		}) { Title = "Second" };
		Watch(second);
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2), () =>
		{
			Log("opening a second window");
			first?.OpenWindow(second);
		});
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(6), () =>
		{
			Log($"open windows: {app.Windows.Count()}");
			var index = 0;
			foreach (var root in app.Windows.Select(w => w.Handler?.PlatformView).OfType<SkiaRoot>())
			{
				var file = Path.Combine(folder, $"window-{index++}.png");
				Save(root, file);
				Log($"'{(root.VirtualWindow as Microsoft.Maui.Controls.Window)?.Title}' {root.Width:0}x{root.Height:0} written to {file}");
			}
			if (first?.Windows.FirstOrDefault() is { } main)
				first.ActivateWindow(main);
		});
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(9), () =>
		{
			Log("closing the second window");
			first?.CloseWindow(second);
		});
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(12), () =>
		{
			Log($"open windows: {app.Windows.Count()}");
			Log("done");
			quit();
		});
	}

	static IEnumerable<SkiaScrollView> ScrollViews(SkiaView view)
	{
		if (view is SkiaScrollView scroll)
			yield return scroll;
		foreach (var inner in view.Children.Where(c => c.IsVisible).SelectMany(ScrollViews))
			yield return inner;
	}

	static string Resolve(string path)
		=> Path.IsPathRooted(path) ? path : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), path);

	static void Save(SkiaRoot root, string file)
	{
		if (Path.GetDirectoryName(file) is { Length: > 0 } folder)
			Directory.CreateDirectory(folder);
		using var image = root.Snapshot();
		using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90);
		File.WriteAllBytes(file, data.ToArray());
	}

	static void Tour(SkiaMauiApplication app, string folder, IDispatcher dispatcher, Action quit)
	{
		Directory.CreateDirectory(folder);
		var titles = MainShell.Tabs.SelectMany(t => t.Items).Select(i => i.Title).Distinct().ToList();
		var index = 0;
		void Next()
		{
			if (index >= titles.Count || MainShell.Current is not { } shell)
			{
				Console.Error.WriteLine($"[tour] done: {titles.Count} pages");
				quit();
				return;
			}
			var title = titles[index];
			var file = Path.Combine(folder, $"{index:000}-{new string(title.Where(char.IsLetterOrDigit).ToArray())}.png");
			index++;
			Console.Error.WriteLine($"[tour] {title}");
			try
			{
				shell.Navigate(title);
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine($"[tour] {title} failed to open: {ex}");
			}
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.2), () =>
			{
				if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is SkiaRoot root)
					Save(root, file);
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}
}
