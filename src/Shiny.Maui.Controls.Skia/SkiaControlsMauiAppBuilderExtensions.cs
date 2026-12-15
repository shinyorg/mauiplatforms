using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Drawn.Skia;

namespace Shiny;

public static class SkiaControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Shiny.Maui.Controls on the Skia backend: the drawn controls layer on Skia (<c>UseDrawnSkia()</c>) and the Shiny
	/// controls written once on it (<c>UseShinyControlsDrawn()</c>): StaggeredGrid, VirtualizedGrid, CarouselGallery,
	/// FrostedGlassView's blur, the keyboard shortcut key source, frameless borderless fields and Gantt bar drags.
	/// Call it after <c>UseShinyControls()</c>.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsSkia(this MauiAppBuilder builder)
		=> builder.UseDrawnSkia().UseShinyControlsDrawn();
}
