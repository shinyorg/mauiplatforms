using Microsoft.Maui.Essentials.TvOS;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.iOS;

using SampleGallery;

namespace SampleSkia.TvOS;

/// <summary>
/// The gallery on Apple TV (preview): the iOS host built for tvOS, navigated with the Siri Remote. Essentials come from
/// Platform.Maui.Essentials.TvOS (MAUI's own has no tvOS build). The verification hooks (<see cref="SkiaVerification"/>)
/// take environment variables, passed to the simulator with the SIMCTL_CHILD_ prefix, e.g.
/// <c>SIMCTL_CHILD_SKIA_SNAPSHOT=/tmp/shot.png xcrun simctl launch booted org.shiny.skia.sample</c>.
/// </summary>
public class SampleApp : IosSkiaApplication
{
	protected override void OnStarted() => SkiaVerification.Run(this, static () => Environment.Exit(0));

	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppSkiaIos(_ => new App())
			.UseTvOSEssentials()
			.ConfigureSampleSkia();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => IosSkiaApplication.Run<SampleApp>(args);
}
