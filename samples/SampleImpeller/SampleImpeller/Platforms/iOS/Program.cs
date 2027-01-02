using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.iOS;

using SampleGallery;

namespace SampleImpeller.iOS;

/// <summary>
/// The MAUI Impeller gallery on iOS. IMPELLER_PAGE (passed to the simulator as SIMCTL_CHILD_IMPELLER_PAGE) opens a page
/// at launch; screenshots come from <c>xcrun simctl io booted screenshot</c>.
/// </summary>
public class SampleApp : IosImpellerApplication
{
	protected override void OnStarted()
	{
		if (Environment.GetEnvironmentVariable("IMPELLER_PAGE") is { Length: > 0 } page)
			Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()!.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
	}

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppImpellerIos(_ => new App())
			.ConfigureSampleImpeller();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => IosImpellerApplication.Run<SampleApp>(args);
}
