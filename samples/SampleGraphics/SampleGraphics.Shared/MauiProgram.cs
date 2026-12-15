using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Maps;
using Shiny;
using Microsoft.Maui.Platform.Drawn.Graphics;
#if DEBUG
using Microsoft.Maui.Platform.Drawn.DevFlow;
#endif

namespace SampleGallery;

public static class MauiProgram
{
	/// <summary>What every head adds after its UseMauiAppMg...: the gallery's fonts, the Shiny Controls tab and the Shiny Shell demo.</summary>
	public static MauiAppBuilder ConfigureSampleGraphics(this MauiAppBuilder builder)
	{
		builder
			// MAUI's Map, drawn by Microsoft.Maui.Graphics from OpenStreetMap / Esri tiles.
			.UseMauiMapsMg()
			// The Shiny Controls tab: the core controls plus the Mg pieces from this repo.
			.UseShinyControls()
			// The drawn controls layer on this backend, and the Shiny controls written once on it
			// (Shiny.Maui.Controls.Drawn): StaggeredGrid, VirtualizedGrid, CarouselGallery, FrostedGlassView's blur, keyboard
			// shortcuts, borderless fields, Gantt bar drags, and window file drop in a browser.
			.UseDrawnGraphics()
			.UseShinyControlsDrawn()
			// The desktop add-on with the quick entry window, as the controls sample registers it. The tray, hot keys and
			// notch window it also adds report themselves unsupported where the backend has nothing behind them. The
			// dock panels are registered with factories in ConfigureGallery.
			.UseShinyDesktop(cfg => cfg.UseQuickEntryWindow())
			.UseShinyGamepad()
			// MediaElement and VideoText, with the video drawn inside the scene from the host's players.
			.UseShinyMediaElementDrawn()
			.UseShinyCameraDrawn()
			// Fonts, the Shiny Shell demo and the Shiny pages' services: the same on every backend.
			.ConfigureGallery();
#if DEBUG
		// MAUI DevFlow (`maui devflow`): the tree, screenshots and input, sent into the drawn scene.
		builder.AddMauiDevFlowAgent();
#endif
		return builder;
	}
}
