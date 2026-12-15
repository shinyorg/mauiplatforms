using Microsoft.Maui;
using Microsoft.Maui.Hosting;
using UIKit;

namespace Bench;

public static class Program
{
	public static void Main(string[] args)
	{
		BenchHost.Started();
		UIApplication.Main(args, null, typeof(AppDelegate));
	}
}

[Foundation.Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

[Foundation.Register("SceneDelegate")]
public class SceneDelegate : MauiUISceneDelegate
{
}
