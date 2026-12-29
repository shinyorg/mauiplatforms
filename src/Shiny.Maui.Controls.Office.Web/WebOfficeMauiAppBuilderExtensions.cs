using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;
using Shiny.Controls.Office.Shell;
using Microsoft.Maui.Platform.Web.Hosting;
using Shiny.Maui.Controls.Office;
using Shiny.Maui.Controls.Office.Web;
using SkiaSharp.Views.Maui.Controls;

namespace Shiny;

public static class WebOfficeMauiAppBuilderExtensions
{
	/// <summary>
	/// Registers the Shiny Office controls for Platform.Maui.Web. Call this <b>instead of</b> both
	/// <c>UseShinyOffice()</c> and <c>UseSkiaSharpWeb()</c>: it calls them in the order they need
	/// (<c>UseSkiaSharpWeb()</c> has to replace the SkiaSharp handlers <c>UseShinyOffice()</c> registers)
	/// and then adds its own handlers over them, so don't call <c>UseSkiaSharpWeb()</c> again afterwards.
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>The editors' hidden <see cref="OfficeTextInput"/> sends the keys a text field can't act on
	/// (Backspace in the empty field, Delete, arrows, Home/End, Tab, Escape and the Ctrl/⌘ shortcuts) to the
	/// document, slide and notebook editors, as the platform handlers do on Android and Apple.</item>
	/// <item>A <see cref="SpreadsheetView"/>'s grid takes the focus when pressed and sends its keys to the
	/// sheet, so typing on a cell edits it and the arrows move the selection. Other canvases are unchanged.</item>
	/// <item>The editors' File menu opens and saves through the browser (<see cref="WebOfficeDocumentStore"/>):
	/// the system file dialogs on Chromium, a file input and downloads elsewhere. An <see cref="IOfficeDocumentStore"/>
	/// the app registered before this call wins, and an editor's own <c>DocumentStore</c> wins over both.</item>
	/// </list>
	/// </remarks>
	public static MauiAppBuilder UseShinyOfficeWeb(this MauiAppBuilder builder)
	{
		builder.UseShinyOffice();
		builder.Services.TryAddSingleton<IOfficeDocumentStore>(static _ => new WebOfficeDocumentStore());
		builder.UseSkiaSharpWeb();
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<OfficeTextInput>(static _ => new WebOfficeTextInputHandler());
			handlers.AddHandler<SKCanvasView>(static _ => new WebOfficeCanvasViewHandler());
		});
		return builder;
	}
}
