using Android.App;
using Android.Content.PM;
using Android.OS;
using Microsoft.Maui;

namespace Bench;

/// <summary>Settings come as intent extras: <c>adb shell am start -n org.shiny.bench.maui/bench.MainActivity -e BENCH_MODE full</c>.</summary>
[Activity(Label = "Bench Native", MainLauncher = true, Exported = true, Name = "bench.MainActivity", Theme = "@style/Maui.SplashTheme",
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		BenchAndroid.ReadExtras(Intent);
		base.OnCreate(savedInstanceState);
	}
}
