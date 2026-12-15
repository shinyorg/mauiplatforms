using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Drawn;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Drawn;

namespace Shiny;

public static class ShinyControlsDrawnExtensions
{
	/// <summary>
	/// Shiny.Maui.Controls on a drawn backend, once for all of them:
	/// <list type="bullet">
	/// <item><c>StaggeredGrid</c>, <c>VirtualizedGrid</c> and <c>CarouselGallery</c>, drawn with ordinary MAUI views (a
	/// waterfall layout in a ScrollView, a CollectionView with a grid layout, a paging horizontal ScrollView): the
	/// package only ships native handlers for them.</item>
	/// <item><see cref="FrostedGlassView"/>: a real blur of what lies beneath it.</item>
	/// <item>The key source for keyboard shortcuts.</item>
	/// <item>Shiny's borderless text fields and the chat composer's editor, drawn without the field's own frame.</item>
	/// <item>The Gantt chart's bar drags: its drawing surface lets presses through to the timeline's recognizers.</item>
	/// </list>
	/// Call it after <c>UseShinyControls()</c> and the backend's drawn adapter (<c>UseDrawnSkia()</c>,
	/// <c>UseDrawnImpeller()</c> or <c>UseDrawnGraphics()</c>): the last registration for a view type wins.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsDrawn(this MauiAppBuilder builder)
	{
		builder
			.AddDrawnRenderer<Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid>(static () => new StaggeredGridRenderer())
			.AddDrawnRenderer<Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid>(static () => new VirtualizedGridRenderer())
			.AddDrawnRenderer<Shiny.Maui.Controls.CarouselGallery.CarouselGallery>(static () => new CarouselGalleryRenderer())
			.AddDrawnDecorator<FrostedGlassView>(static () => new FrostedGlassDecorator());
		DrawnKeyboardShortcuts.Install();
		BorderlessFields.Install();
		BorderlessEditors.Install();
		GanttTimeline.Install();
		return builder;
	}
}
