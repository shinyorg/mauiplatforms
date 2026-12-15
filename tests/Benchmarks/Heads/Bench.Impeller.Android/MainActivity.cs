using Android.App;
using Android.Runtime;
using Android.OS;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Android;

namespace Bench;

/// <summary>First managed code on Android, as MAUI's MainApplication constructor is in the native head.</summary>
[Application]
public class BenchApplication(nint handle, JniHandleOwnership ownership) : Android.App.Application(handle, ownership)
{
	static BenchApplication() => BenchHost.Started();
}

/// <summary>Settings come as intent extras: <c>adb shell am start -n org.shiny.bench.impeller/bench.MainActivity -e BENCH_MODE full</c>.</summary>
[Activity(Label = "Bench Impeller", MainLauncher = true, Exported = true, Name = "bench.MainActivity",
	Theme = "@style/Maui.SplashTheme", ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : ImpellerActivity
{
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		BenchAndroid.ReadExtras(Intent);
		base.OnCreate(savedInstanceState);
	}

	protected override MauiApp CreateMauiApp() =>
		BenchHost.Build(static builder => builder.UseMauiAppImpellerAndroid(_ => new BenchApp()));
}
