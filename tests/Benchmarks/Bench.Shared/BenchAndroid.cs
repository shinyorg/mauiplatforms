#if ANDROID
namespace Bench;

/// <summary>Settings as intent extras (BENCH_MODE, BENCH_EXIT, BENCH_OUT), since adb can't set a process's environment.</summary>
public static class BenchAndroid
{
	static readonly string[] Names = ["BENCH_MODE", "BENCH_EXIT", "BENCH_OUT"];

	public static void ReadExtras(Android.Content.Intent? intent)
	{
		foreach (var name in Names.Where(n => intent?.GetStringExtra(n) is { Length: > 0 }))
			BenchDriver.Settings[name] = intent!.GetStringExtra(name)!;
	}
}
#endif
