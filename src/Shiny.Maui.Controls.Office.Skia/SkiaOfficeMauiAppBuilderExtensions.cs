using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.SkiaSharpViews;
using Shiny.Maui.Controls.Office;
using Shiny.Maui.Controls.Office.Skia;
using SkiaSharp.Views.Maui.Controls;
#if BROWSER
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shiny.Controls.Office.Shell;
using Shiny.Maui.Controls.Office.Skia.Browser;
#endif

namespace Shiny;

public static class SkiaOfficeMauiAppBuilderExtensions
{
	/// <summary>
	/// Registers the Shiny Office controls for the Skia backend. Call this <b>instead of</b> both <c>UseShinyOffice()</c>
	/// and <c>UseSkiaSharpSkia()</c>: it calls them in the order they need (<c>UseSkiaSharpSkia()</c> has to replace the
	/// SkiaSharp handlers <c>UseShinyOffice()</c> registers), then adds:
	/// <list type="bullet">
	/// <item>The Office document, slide and notebook editors' keyboard: deleting, the arrows, Home/End, Tab, Escape and
	/// the Ctrl/⌘ shortcuts, routed from their hidden <see cref="OfficeTextInput"/> to the editor.</item>
	/// <item>The Spreadsheet grid's keyboard: it takes the focus when pressed and sends its keys to the sheet.</item>
	/// <item>In a browser: the editors' File menu through the browser's open and save dialogs (the system dialogs on
	/// Chromium, a file input and downloads elsewhere). An <c>IOfficeDocumentStore</c> the app registered first wins.</item>
	/// </list>
	/// </summary>
	public static MauiAppBuilder UseShinyOfficeSkia(this MauiAppBuilder builder)
	{
		builder.UseShinyOffice();
		builder.UseSkiaSharpSkia();
		// After UseSkiaSharpSkia: the last registration for a view type wins, and these extend its SKCanvasView handler.
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<OfficeTextInput>(static _ => new SkiaOfficeTextInputHandler());
			handlers.AddHandler<SKCanvasView>(static _ => new SkiaOfficeCanvasViewHandler());
		});
#if BROWSER
		builder.Services.TryAddSingleton<IOfficeDocumentStore>(static _ => new BrowserOfficeDocumentStore());
#endif
		return builder;
	}
}
