using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Impeller.Handlers;

namespace Shiny;

public static class ImpellerControlsHandlersMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds the Impeller handlers the Shiny controls need beyond what the backend draws from plain MAUI views:
	/// <list type="bullet">
	/// <item><c>StaggeredGrid</c>, <c>VirtualizedGrid</c> and <c>CarouselGallery</c>, drawn with ordinary MAUI views (a
	/// waterfall layout in a ScrollView, a CollectionView with a grid layout, a paging horizontal ScrollView): the
	/// package only ships native handlers for them.</item>
	/// <item><see cref="FrostedGlassView"/>: a real blur of what lies beneath it.</item>
	/// <item>The chat composer's multi-line borderless editor, drawn without the field's own frame.</item>
	/// <item>The Gantt chart's bar drags: its drawing surface lets presses through to the timeline's recognizers.</item>
	/// </list>
	/// Call it after <c>UseShinyControlsImpeller()</c>: the last registration for a view type wins.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsImpellerHandlers(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid>(static _ => new ImpellerStaggeredGridHandler());
			handlers.AddHandler<Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid>(static _ => new ImpellerVirtualizedGridHandler());
			handlers.AddHandler<Shiny.Maui.Controls.CarouselGallery.CarouselGallery>(static _ => new ImpellerCarouselGalleryHandler());
			handlers.AddHandler<FrostedGlassView>(static _ => new ImpellerFrostedGlassHandler());
		});
		ImpellerBorderlessEditors.Install();
		ImpellerGanttTimeline.Install();
		return builder;
	}
}
