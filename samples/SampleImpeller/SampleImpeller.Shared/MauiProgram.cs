using Microsoft.Maui.Hosting;

namespace SampleImpeller;

public static class MauiProgram
{
	/// <summary>What every head adds after its UseMauiAppImpeller...: the gallery's fonts.</summary>
	public static MauiAppBuilder ConfigureSampleImpeller(this MauiAppBuilder builder)
	{
		builder.ConfigureFonts(fonts =>
		{
			fonts.AddFont("BricolageGrotesque.ttf", Theme.Display);
			fonts.AddFont("InstrumentSans.ttf", Theme.Body);
			fonts.AddFont("Lucide.ttf", Theme.Icons);
			fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
		});
		return builder;
	}
}
