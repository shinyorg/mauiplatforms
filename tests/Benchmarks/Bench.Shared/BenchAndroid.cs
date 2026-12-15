#if ANDROID
namespace Bench;

/// <summary>
/// Settings as intent extras (BENCH_MODE, BENCH_EXIT, BENCH_OUT, and the backends' SKIA_ / IMPELLER_ / MG_ switches),
/// since adb can't set a process's environment.
/// </summary>
public static class BenchAndroid
{
	static readonly string[] Names = ["BENCH_MODE", "BENCH_EXIT", "BENCH_OUT"];

	public static void ReadExtras(Android.Content.Intent? intent)
	{
		foreach (var name in Names.Where(n => intent?.GetStringExtra(n) is { Length: > 0 }))
			BenchDriver.Settings[name] = intent!.GetStringExtra(name)!;
		// The backends' switches (SKIA_PICTURE_CACHE=0, ...) as environment variables, set before the backend reads them.
		var keys = intent?.Extras?.KeySet() ?? [];
		foreach (var key in keys.Where(k => k.StartsWith("SKIA_") || k.StartsWith("IMPELLER_") || k.StartsWith("MG_")))
			Environment.SetEnvironmentVariable(key, intent!.GetStringExtra(key));
	}
}
#endif
