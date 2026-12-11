using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.iOS;

using SampleGallery;

namespace SampleGraphics.iOS;

/// <summary>
/// The MAUI Graphics gallery on iOS. The verification hooks (<see cref="MgVerification"/>) take environment variables,
/// passed to the simulator as SIMCTL_CHILD_MG_PAGE, SIMCTL_CHILD_MG_SNAPSHOT and SIMCTL_CHILD_MG_TOUR.
/// </summary>
public class SampleApp : IosMgApplication
{
	protected override void OnStarted() => MgVerification.Run(this, static () => Environment.Exit(0));

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppMgIos(_ => new App())
			.ConfigureSampleGraphics();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => IosMgApplication.Run<SampleApp>(args);
}
