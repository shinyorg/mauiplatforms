using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Bench.Pages;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;

namespace Bench;

/// <summary>
/// Runs after the main page's first frame. BENCH_MODE (an environment variable; an intent extra on Android, set before
/// the app starts; ?bench= in a browser) picks what to measure:
/// <list type="bullet">
/// <item><c>startup</c> (default): the startup marks and the memory at the first frame.</item>
/// <item><c>full</c>: startup, then warm page navigation (push/pop, 10 times) and scrolling (a ScrollView and a
/// CollectionView, frame times from the platform's display clock).</item>
/// <item><c>shot</c>: no measuring: opens the ScrollView page, scrolls it 60 frames (one step each), holds still and logs
/// <c>[bench-shot-ready]</c>, for screenshots that compare builds or backend switches at the same place.</item>
/// </list>
/// The result is one line on stdout (logcat on Android, the console in a browser), <c>[bench-result] {json}</c>, also
/// written to BENCH_OUT when it's set. BENCH_EXIT=1 quits the app afterwards.
/// </summary>
public static class BenchDriver
{
	public const string ResultPrefix = "[bench-result] ";

	/// <summary>Android: the result's leading parts, as logcat cuts long lines (bench.py joins them).</summary>
	public const string PartPrefix = "[bench-part] ";

	static bool s_started;

	/// <summary>Settings from the head (Android intent extras, the browser's query string), before the environment.</summary>
	public static Dictionary<string, string> Settings { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Quits the app: set by the head (Environment.Exit by default).</summary>
	public static Action Exit { get; set; } = static () => Environment.Exit(0);

	public static string? Setting(string name) =>
		Settings.TryGetValue(name, out var value) && value.Length > 0 ? value : Environment.GetEnvironmentVariable(name) is { Length: > 0 } env ? env : null;

	internal static void OnFirstFrame()
	{
		BenchTrace.Mark("first-frame");
		if (s_started)
			return;
		s_started = true;
		_ = RunAsync();
	}

	static async Task RunAsync()
	{
		var json = new StringBuilder();
		json.Append("{\"head\":\"").Append(BenchTrace.Head).Append('"');
		json.Append(",\"marks\":").Append(BenchTrace.MarksJson());
		json.Append(",\"memory\":").Append(BenchMemory.SnapshotJson());
		try
		{
			if (Setting("BENCH_MODE") is "shot")
			{
				await ShotAsync();
				return;
			}
			if (Setting("BENCH_MODE") is "full")
			{
				// Let the startup work settle: the first frames, deferred loads.
				await Task.Delay(1500);
				BenchTrace.Phase("nav");
				json.Append(",\"nav\":").Append(await NavigationAsync(10));
				BenchTrace.Phase("scroll");
				json.Append(",\"scroll\":").Append(await ScrollAsync(new ScrollViewPage(), 240));
				BenchTrace.Phase("collection");
				json.Append(",\"collection\":").Append(await ScrollAsync(new CollectionPage(), 240));
				json.Append(",\"memoryAfter\":").Append(BenchMemory.SnapshotJson());
			}
		}
		catch (Exception ex)
		{
			json.Append(",\"error\":\"").Append(ex.Message.Replace("\"", "'").Replace("\n", " ")).Append('"');
		}
		json.Append('}');
		Report(json.ToString());
	}

	static void Report(string json)
	{
		// Logcat splits a long line: on Android the JSON goes out in parts, the last one with the result prefix.
		const int Part = 600;
		var tail = json;
		while (OperatingSystem.IsAndroid() && tail.Length > Part)
		{
			Console.WriteLine(PartPrefix + tail[..Part]);
			tail = tail[Part..];
		}
		Console.WriteLine(ResultPrefix + tail);
		if (Setting("BENCH_OUT") is { } path)
		{
			try
			{
				File.WriteAllText(path, json);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[bench] can't write {path}: {ex.Message}");
			}
		}
		if (Setting("BENCH_EXIT") is "1")
			Application.Current?.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(200), Exit);
	}

	static INavigation Navigation => Application.Current!.Windows[0].Page!.Navigation;

	/// <summary>Pushes a detail page and times it to its first sized layout plus a dispatcher turn, then pops it.</summary>
	static async Task<string> NavigationAsync(int count)
	{
		var times = new List<double>();
		var tasks = BenchData.Tasks(count + 1);
		// One untimed push first: the first one also loads the page's types.
		for (var i = 0; i <= count; i++)
		{
			var page = new DetailPage(tasks[i]);
			var start = BenchTrace.SinceProcessStart();
			await Navigation.PushAsync(page, false);
			await page.Shown.Task.WaitAsync(TimeSpan.FromSeconds(10));
			var elapsed = BenchTrace.SinceProcessStart() - start;
			if (i > 0)
				times.Add(elapsed);
			await Task.Delay(150);
			await Navigation.PopAsync(false);
			await Task.Delay(150);
		}
		return Stats(times);
	}

	/// <summary>The <c>shot</c> mode: the ScrollView page scrolled 60 steps, one a frame (cached subtrees in use), then still.</summary>
	static async Task ShotAsync()
	{
		var page = new ScrollViewPage();
		await Navigation.PushAsync(page, false);
		await Task.Delay(1200);
		var step = 0;
		await FrameClock.CollectAsync(60, () => _ = page.Scroller.ScrollToAsync(0, ++step * 14, false));
		await Task.Delay(1000);
		Console.WriteLine("[bench-shot-ready]");
	}

	/// <summary>
	/// Opens <paramref name="page"/>, waits, measures the idle frame interval, then scrolls one step each display frame for
	/// <paramref name="frames"/> frames and records the intervals between frames.
	/// </summary>
	static async Task<string> ScrollAsync(ContentPage page, int frames)
	{
		await Navigation.PushAsync(page, false);
		await Task.Delay(1200);

		var idle = await FrameClock.CollectAsync(60, null);
		if (idle.Count == 0)
		{
			await Navigation.PopAsync(false);
			return "{\"error\":\"no display frames (display asleep?)\"}";
		}
		var step = 0;
		Action scrollStep = page switch
		{
			ScrollViewPage scroll => () => _ = scroll.Scroller.ScrollToAsync(0, ++step * 14, false),
			CollectionPage list => () => list.List.ScrollTo(Math.Min(++step, list.Items.Count - 1), position: ScrollToPosition.Start, animate: false),
			_ => static () => { },
		};
		FrameCost.Start();
		var busy = await FrameClock.CollectAsync(frames, scrollStep);
		var (scene, host, present) = FrameCost.Stop();
		// The host's own work: its frame without the wait in present (the two come from the same call, in order).
		var work = host.Count == present.Count ? host.Select((ms, i) => ms - present[i]).ToList() : [];
		await Navigation.PopAsync(false);
		await Task.Delay(300);

		var refresh = Percentile(idle, 0.5);
		var dropped = busy.Count(t => t > refresh * 1.5);
		return string.Create(CultureInfo.InvariantCulture,
			$"{{\"refresh\":{BenchTrace.Json(refresh)},\"frames\":{busy.Count},\"p50\":{BenchTrace.Json(Percentile(busy, 0.5))},\"p95\":{BenchTrace.Json(Percentile(busy, 0.95))},\"p99\":{BenchTrace.Json(Percentile(busy, 0.99))},\"max\":{BenchTrace.Json(busy.DefaultIfEmpty(double.NaN).Max())},\"dropped\":{dropped},\"seconds\":{BenchTrace.Json(busy.Sum() / 1000)}{Cost("scene", scene)}{Cost("host", host)}{Cost("present", present)}{Cost("work", work)}}}");
	}

	/// <summary>A frame-cost entry (<see cref="FrameCost"/>): nothing when the backend doesn't report it.</summary>
	static string Cost(string name, List<double> times) => times.Count == 0 ? "" : string.Create(CultureInfo.InvariantCulture,
		$",\"{name}\":{{\"frames\":{times.Count},\"p50\":{BenchTrace.Json(Percentile(times, 0.5))},\"p95\":{BenchTrace.Json(Percentile(times, 0.95))},\"max\":{BenchTrace.Json(times.Max())},\"mean\":{BenchTrace.Json(times.Average())}}}");

	static string Stats(List<double> times) => string.Create(CultureInfo.InvariantCulture,
		$"{{\"runs\":{times.Count},\"median\":{BenchTrace.Json(Percentile(times, 0.5))},\"min\":{BenchTrace.Json(times.DefaultIfEmpty(double.NaN).Min())},\"max\":{BenchTrace.Json(times.DefaultIfEmpty(double.NaN).Max())}}}");

	static double Percentile(IReadOnlyCollection<double> values, double p)
	{
		if (values.Count == 0)
			return double.NaN;
		var sorted = values.Order().ToArray();
		var index = Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1);
		return sorted[index];
	}
}
