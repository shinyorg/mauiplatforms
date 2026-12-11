using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Maps;
using Shiny;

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
			// Shiny.Maui.Controls.Graphics: the keyboard shortcut key source and frameless drawing for Shiny's borderless text
			// fields.
			.UseShinyControlsMg()
			// The desktop add-on with the quick entry window, as the controls sample registers it. The tray, hot keys and
			// notch window it also adds report themselves unsupported where the backend has nothing behind them. The
			// dock panels are registered with factories in ConfigureGallery.
			.UseShinyDesktop(cfg => cfg.UseQuickEntryWindow())
			// Shiny.Maui.Controls.Graphics.Handlers: StaggeredGrid, VirtualizedGrid, CarouselGallery, FrostedGlassView's
			// blur, the chat composer's borderless editor and Gantt bar drags.
			.UseShinyControlsMgHandlers()
			.UseShinyGamepad()
			// MediaElement and VideoText, with the video drawn inside the scene from the host's players.
			.UseShinyMediaElementMg()
			.UseShinyCameraMg()
			// Fonts, the Shiny Shell demo and the Shiny pages' services: the same on every backend.
			.ConfigureGallery();
		return builder;
	}
}
