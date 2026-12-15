using Android.App;
using Android.Runtime;
using Microsoft.Maui;
using Microsoft.Maui.Hosting;

namespace Bench;

[Application]
public class MainApplication : MauiApplication
{
	public MainApplication(nint handle, JniHandleOwnership ownership) : base(handle, ownership) => BenchHost.Started();

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
