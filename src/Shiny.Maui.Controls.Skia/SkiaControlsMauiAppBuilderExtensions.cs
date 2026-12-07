using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Handlers;
using Shiny.Maui.Controls.Skia;

namespace Shiny;

public static class SkiaControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds what Shiny.Maui.Controls needs from the Skia backend without handlers of its own: the key source for keyboard
	/// shortcuts and frameless drawing for Shiny's borderless text fields. Call it after <c>UseShinyControls()</c>.
	/// </summary>
	/// <remarks>
	/// <c>StaggeredGrid</c>, <c>VirtualizedGrid</c> and <c>CarouselGallery</c> only have native handlers in the package;
	/// until the Skia ones land (docs/skia/shiny-controls-handlers-plan.md) they show the backend's "not supported yet"
	/// placeholder instead of failing to resolve a handler.
	/// </remarks>
	public static MauiAppBuilder UseShinyControlsSkia(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid>(static _ => new UnsupportedViewHandler());
			handlers.AddHandler<Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid>(static _ => new UnsupportedViewHandler());
			handlers.AddHandler<Shiny.Maui.Controls.CarouselGallery.CarouselGallery>(static _ => new UnsupportedViewHandler());
		});
		SkiaKeyboardShortcuts.Install();
		SkiaBorderlessFields.Install();
		return builder;
	}
}
