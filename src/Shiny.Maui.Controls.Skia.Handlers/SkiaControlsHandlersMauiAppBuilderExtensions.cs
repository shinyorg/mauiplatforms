using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Office;
using Shiny.Maui.Controls.Skia.Handlers;
using SkiaSharp.Views.Maui.Controls;

namespace Shiny;

public static class SkiaControlsHandlersMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds the Skia-only handlers of the Shiny controls, for the controls drawn with SkiaSharp itself:
	/// <list type="bullet">
	/// <item>The Office document, slide and notebook editors' keyboard: deleting, the arrows, Home/End, Tab, Escape and
	/// the Ctrl/⌘ shortcuts, routed from their hidden <see cref="OfficeTextInput"/> to the editor.</item>
	/// <item>The Spreadsheet grid's keyboard: it takes the focus when pressed and sends its keys to the sheet.</item>
	/// </list>
	/// Everything the Shiny controls need on every drawn backend (the grids, the carousel, FrostedGlassView, the
	/// borderless fields, Gantt drags, keyboard shortcuts) comes from <c>UseShinyControlsSkia()</c>, through
	/// Shiny.Maui.Controls.Drawn. Call this after <c>UseShinyOfficeSkia()</c>: the last registration for a view type wins,
	/// and this one replaces the SKCanvasView and OfficeTextInput handlers that registers.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsSkiaHandlers(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<OfficeTextInput>(static _ => new SkiaOfficeTextInputHandler());
			handlers.AddHandler<SKCanvasView>(static _ => new SkiaOfficeCanvasViewHandler());
		});
		return builder;
	}
}
