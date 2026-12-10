using Android.App;
using ImpellerSmoke;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Android;

[Activity(Label = "Impeller Smoke", MainLauncher = true, Exported = true, ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : ImpellerActivity
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiAppImpellerAndroid(_ => new SmokeApp()).Build();
}
