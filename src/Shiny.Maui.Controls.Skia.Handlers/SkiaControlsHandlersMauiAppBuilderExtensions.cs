using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Office;
using Shiny.Maui.Controls.Skia.Handlers;
using SkiaSharp.Views.Maui.Controls;

namespace Shiny;

public static class SkiaControlsHandlersMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds the Skia handlers the Shiny controls need beyond what the backend draws from plain MAUI views:
	/// <list type="bullet">
	/// <item><c>StaggeredGrid</c>, <c>VirtualizedGrid</c> and <c>CarouselGallery</c>, drawn with ordinary MAUI views (a
	/// waterfall layout in a ScrollView, a CollectionView with a grid layout, a paging horizontal ScrollView): the
	/// package only ships native handlers for them.</item>
	/// <item>The Office document, slide and notebook editors' keyboard: deleting, the arrows, Home/End, Tab, Escape and
	/// the Ctrl/⌘ shortcuts, routed from their hidden <see cref="OfficeTextInput"/> to the editor.</item>
	/// <item>The Spreadsheet grid's keyboard: it takes the focus when pressed and sends its keys to the sheet.</item>
	/// <item><see cref="FrostedGlassView"/>: a real blur of what lies beneath it.</item>
	/// <item>The chat composer's multi-line borderless editor, drawn without the field's own frame.</item>
	/// <item>The Gantt chart's bar drags: its drawing surface lets presses through to the timeline's recognizers.</item>
	/// </list>
	/// Call it after <c>UseShinyControlsSkia()</c> and <c>UseShinyOfficeSkia()</c>: the last registration for a view type
	/// wins, and this one replaces the SKCanvasView and OfficeTextInput handlers those register.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsSkiaHandlers(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid>(static _ => new SkiaStaggeredGridHandler());
			handlers.AddHandler<Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid>(static _ => new SkiaVirtualizedGridHandler());
			handlers.AddHandler<Shiny.Maui.Controls.CarouselGallery.CarouselGallery>(static _ => new SkiaCarouselGalleryHandler());
			handlers.AddHandler<OfficeTextInput>(static _ => new SkiaOfficeTextInputHandler());
			handlers.AddHandler<SKCanvasView>(static _ => new SkiaOfficeCanvasViewHandler());
			handlers.AddHandler<FrostedGlassView>(static _ => new SkiaFrostedGlassHandler());
		});
		SkiaBorderlessEditors.Install();
		SkiaGanttTimeline.Install();
		return builder;
	}
}
