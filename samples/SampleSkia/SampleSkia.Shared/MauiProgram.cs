using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Maps;
using Microsoft.Maui.Platform.Skia.SkiaSharpViews;
using SampleSkia.Pages.ShinyShellDemo;

namespace SampleSkia;

public static class MauiProgram
{
	/// <summary>What every head adds after its UseMauiAppSkia...: the gallery's fonts and the Shiny Shell demo.</summary>
	public static MauiAppBuilder ConfigureSampleSkia(this MauiAppBuilder builder)
	{
		builder
			// MAUI's Map, drawn by Skia from OpenStreetMap / Esri tiles.
			.UseMauiMapsSkia()
			// SkiaSharp's SKCanvasView, painting straight into the window's scene.
			.UseSkiaSharpSkia()
			// The Shiny Shell tab: Shiny.Maui.Shell with its UxDiversDialogs add-on.
			.UseShinyShellDemo()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("BricolageGrotesque.ttf", Theme.Display);
				fonts.AddFont("InstrumentSans.ttf", Theme.Body);
				fonts.AddFont("Lucide.ttf", Theme.Icons);
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});
		return builder;
	}
}
