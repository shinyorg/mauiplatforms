using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Skia;

namespace Shiny;

public static class SkiaControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds what Shiny.Maui.Controls needs from the Skia backend without handlers of its own: the key source for keyboard
	/// shortcuts and frameless drawing for Shiny's borderless text fields. Call it after <c>UseShinyControls()</c>.
	/// </summary>
	/// <remarks>
	/// The controls that need handlers of their own (<c>StaggeredGrid</c>, <c>VirtualizedGrid</c>, <c>CarouselGallery</c>,
	/// <c>FrostedGlassView</c>, the Office editors' keyboard) get them from <c>UseShinyControlsSkiaHandlers()</c> in
	/// Shiny.Maui.Controls.Skia.Handlers.
	/// </remarks>
	public static MauiAppBuilder UseShinyControlsSkia(this MauiAppBuilder builder)
	{
		SkiaKeyboardShortcuts.Install();
		SkiaBorderlessFields.Install();
		return builder;
	}
}
