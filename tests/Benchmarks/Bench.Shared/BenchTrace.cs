using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Bench;

/// <summary>
/// Startup marks, in milliseconds from the OS process start (so they include what happens before managed code: the
/// loader, the runtime's start), as in the telepathy startup benchmark. The marks are compiled into every head, native
/// and drawn, from the same source.
/// </summary>
/// <remarks>
/// The process start comes from the OS: sysctl(KERN_PROC_PID) on Apple platforms, Process.StartRequestedElapsedRealtime
/// (API 33+, else StartElapsedRealtime) on Android, and the page's navigation start (performance.now()) in a browser.
/// </remarks>
public static partial class BenchTrace
{
	static readonly List<(string Name, double Ms)> s_marks = [];

	/// <summary>The head's name: backend and platform ("skia-ios", "native-android", "dom-web").</summary>
	public static string Head { get; set; } = "unknown";

	public static IReadOnlyList<(string Name, double Ms)> Marks => s_marks;

	/// <summary>Records <paramref name="name"/> at the current time since the process started. Only the first one of a name counts.</summary>
	public static void Mark(string name)
	{
		var now = SinceProcessStart();
		if (s_marks.All(m => m.Name != name))
		{
			s_marks.Add((name, now));
			// BENCH_VERBOSE=1: each mark as it happens, for finding where a head stops.
			if (Environment.GetEnvironmentVariable("BENCH_VERBOSE") == "1")
				Console.Error.WriteLine($"[bench] {name} {now:F1}");
		}
	}

	/// <summary>With BENCH_VERBOSE=1, notes a test phase starting.</summary>
	public static void Phase(string name)
	{
		if (Environment.GetEnvironmentVariable("BENCH_VERBOSE") == "1")
			Console.Error.WriteLine($"[bench] phase {name} {SinceProcessStart():F1}");
	}

	public static double? Get(string name) => s_marks.Where(m => m.Name == name).Select(m => (double?)m.Ms).FirstOrDefault();

	/// <summary>Milliseconds since the OS started the process (the page navigation in a browser).</summary>
	public static double SinceProcessStart()
	{
#if ANDROID
		var start = OperatingSystem.IsAndroidVersionAtLeast(33)
			? Android.OS.Process.StartRequestedElapsedRealtime
			: Android.OS.Process.StartElapsedRealtime;
		return Android.OS.SystemClock.ElapsedRealtime() - start + FractionOfMillisecond();
#elif BROWSER
		return PerformanceNow();
#else
		if (OperatingSystem.IsIOS() || OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS())
			return (DateTimeOffset.UtcNow - AppleProcessStart.Value).TotalMilliseconds;
		return (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
#endif
	}

#if ANDROID
	// ElapsedRealtime is whole milliseconds: spread a mark over the millisecond with the high-resolution clock.
	static double FractionOfMillisecond() => Stopwatch.GetTimestamp() % Stopwatch.Frequency * 1000.0 / Stopwatch.Frequency % 1;
#endif

#if BROWSER
	[System.Runtime.InteropServices.JavaScript.JSImport("globalThis.performance.now")]
	private static partial double PerformanceNow();
#endif

	/// <summary>The process start time on Apple platforms: kinfo_proc.kp_proc.p_starttime from sysctl.</summary>
	static readonly Lazy<DateTimeOffset> AppleProcessStart = new(static () =>
	{
		const int CTL_KERN = 1, KERN_PROC = 14, KERN_PROC_PID = 1;
		int[] mib = [CTL_KERN, KERN_PROC, KERN_PROC_PID, Environment.ProcessId];
		var size = (nint)1024;
		var buffer = Marshal.AllocHGlobal(size);
		try
		{
			if (sysctl(mib, (uint)mib.Length, buffer, ref size, 0, 0) != 0)
				return DateTimeOffset.UtcNow;
			// struct extern_proc starts with a union whose second member is struct timeval p_starttime.
			var seconds = Marshal.ReadInt64(buffer, 0);
			var micros = Marshal.ReadInt32(buffer, 8);
			return DateTimeOffset.FromUnixTimeSeconds(seconds).AddTicks(micros * 10L);
		}
		finally
		{
			Marshal.FreeHGlobal(buffer);
		}
	});

	[DllImport("/usr/lib/libSystem.dylib")]
	static extern int sysctl(int[] name, uint namelen, nint oldp, ref nint oldlenp, nint newp, nint newlen);

	/// <summary>The marks as a JSON object: {"main":45.1,...}.</summary>
	public static string MarksJson()
	{
		var sb = new StringBuilder("{");
		for (var i = 0; i < s_marks.Count; i++)
			sb.Append(i == 0 ? "" : ",").Append('"').Append(s_marks[i].Name).Append("\":").Append(Json(s_marks[i].Ms));
		return sb.Append('}').ToString();
	}

	public static string Json(double value) => double.IsFinite(value) ? value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "null";
}
