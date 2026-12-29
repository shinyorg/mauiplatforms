using Microsoft.Maui.Hosting;
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Platform.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Shiny;
using Shiny.Maui.Controls.FloorPlan;
using Shiny.Maui.Controls.Office;
using SampleGallery.Pages.Shiny;

namespace SampleGallery;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppWeb(_ => new App())
			.UseWebEssentials()
			.UseMauiMapsWeb()
			// The Shiny Controls tab: the core controls plus the browser backends from this repo.
			.UseShinyControls()
			// Shiny.Maui.Controls.Web: the grids and carousel the package only has native handlers for,
			// the keyboard shortcut key source and window file drop.
			.UseShinyControlsWeb()
			// Shiny's borderless text fields: no native <input> border inside the control's own.
			.UseShinyBorderlessWeb()
			.UseShinyCameraWeb()
			.UseShinyMediaElementWeb()
			// The desktop add-on with the quick entry window. The tray, hot keys and notch window it also
			// adds report themselves unsupported in the browser. The dock panels are registered with
			// factories in ConfigureGallery.
			.UseShinyDesktop(cfg => cfg.UseQuickEntryWindow())
			// The Office controls draw on SKCanvasView. UseShinyOfficeWeb is UseShinyOffice + UseSkiaSharpWeb
			// (in that order: the last registration for a view type wins) plus the keyboard handlers for the
			// editors and the Spreadsheet grid, and the browser's file dialogs and downloads for File ▸ Open /
			// Save / Save As / Export / Print. It replaces UseSkiaSharpWeb for the whole app.
			// FloorPlanView is an SKCanvasView and UseShinyFloorPlan calls UseSkiaSharp, whose stock net11.0
			// canvas handler throws. It goes before UseShinyOfficeWeb so the web canvas handler wins.
			.UseShinyFloorPlan()
			.UseShinyOfficeWeb()
			.UseShinyGamepad()
			// Fonts, the Shiny Shell demo and the Shiny pages' services: the same on every backend.
			.ConfigureGallery();
		// Span has no underline colour; the FormattedText page sets one with an attached property, and
		// this hook turns it into CSS on each span element.
		Microsoft.Maui.Platform.Web.Handlers.LabelHandler.SpanCreated += (_, span, element) =>
		{
			if (Pages.FormattedTextPage.GetUnderlineColor(span) is { } color)
			{
				element.SetStyle("text-decoration-color", color.ToRgbaHex(true));
				element.SetStyle("text-decoration-thickness", "2px");
				element.SetStyle("text-underline-offset", "3px");
			}
		};
		return builder.Build();
	}
}
