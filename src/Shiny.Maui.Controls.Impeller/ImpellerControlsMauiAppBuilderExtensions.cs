using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Drawn.Impeller;

namespace Shiny;

public static class ImpellerControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Shiny.Maui.Controls on the Impeller backend: the drawn controls layer on Impeller (<c>UseDrawnImpeller()</c>) and the Shiny
	/// controls written once on it (<c>UseShinyControlsDrawn()</c>): StaggeredGrid, VirtualizedGrid, CarouselGallery,
	/// FrostedGlassView's blur, the keyboard shortcut key source, frameless borderless fields and Gantt bar drags.
	/// Call it after <c>UseShinyControls()</c>.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsImpeller(this MauiAppBuilder builder)
		=> builder.UseDrawnImpeller().UseShinyControlsDrawn();
}
