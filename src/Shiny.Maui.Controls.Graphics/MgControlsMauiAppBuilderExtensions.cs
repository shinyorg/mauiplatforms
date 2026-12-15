using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Drawn.Graphics;

namespace Shiny;

public static class MgControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Shiny.Maui.Controls on the Maui.Graphics backend: the drawn controls layer on Maui.Graphics (<c>UseDrawnGraphics()</c>) and the Shiny
	/// controls written once on it (<c>UseShinyControlsDrawn()</c>): StaggeredGrid, VirtualizedGrid, CarouselGallery,
	/// FrostedGlassView's blur, the keyboard shortcut key source, frameless borderless fields and Gantt bar drags.
	/// Call it after <c>UseShinyControls()</c>.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsMg(this MauiAppBuilder builder)
		=> builder.UseDrawnGraphics().UseShinyControlsDrawn();
}
