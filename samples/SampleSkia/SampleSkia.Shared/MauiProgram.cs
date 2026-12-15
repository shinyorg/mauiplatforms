using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Maps;
using Shiny;
using Shiny.Maui.Controls.FloorPlan;

namespace SampleGallery;

public static class MauiProgram
{
	/// <summary>What every head adds after its UseMauiAppSkia...: the gallery's fonts, the Shiny Controls tab and the Shiny Shell demo.</summary>
	public static MauiAppBuilder ConfigureSampleSkia(this MauiAppBuilder builder)
	{
		builder
			// MAUI's Map, drawn by Skia from OpenStreetMap / Esri tiles.
			.UseMauiMapsSkia()
			// The Shiny Controls tab: the core controls plus the Skia pieces from this repo.
			.UseShinyControls()
			// Shiny.Maui.Controls.Skia: the drawn controls layer on this backend plus the Shiny controls written once on it
			// (Shiny.Maui.Controls.Drawn): StaggeredGrid, VirtualizedGrid, CarouselGallery, FrostedGlassView's blur, keyboard
			// shortcuts, borderless fields and Gantt bar drags.
			.UseShinyControlsSkia()
			// The desktop add-on with the quick entry window, as the controls sample registers it. The tray, hot keys and
			// notch window it also adds report themselves unsupported where the backend has nothing behind them. The
			// dock panels are registered with factories in ConfigureGallery.
			.UseShinyDesktop(cfg => cfg.UseQuickEntryWindow())
			// FloorPlanView is an SKCanvasView and UseShinyFloorPlan calls UseSkiaSharp, whose stock canvas handler
			// doesn't draw here. It goes before UseShinyOfficeSkia so the Skia canvas handler wins.
			.UseShinyFloorPlan()
			// The Office controls draw on SKCanvasView. UseShinyOfficeSkia is UseShinyOffice + UseSkiaSharpSkia (in that
			// order: the last registration for a view type wins). It replaces UseSkiaSharpSkia for the whole app, so
			// SKCanvasView everywhere is drawn by it.
			.UseShinyOfficeSkia()
			// Shiny.Maui.Controls.Skia.Handlers: the Office editors' and the Spreadsheet's keyboard (Skia only). After
			// UseShinyOfficeSkia, whose SKCanvasView handler it extends.
			.UseShinyControlsSkiaHandlers()
			.UseShinyGamepad()
			// MediaElement and VideoText, with the video drawn inside the scene from the host's players.
			.UseShinyMediaElementSkia()
			.UseShinyCameraSkia()
			// Fonts, the Shiny Shell demo and the Shiny pages' services: the same on every backend.
			.ConfigureGallery();
		return builder;
	}
}
