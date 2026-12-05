using Microsoft.Maui.Hosting;
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Platform.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Shiny;
using Shiny.Maui.Controls.FloorPlan;
using Shiny.Maui.Controls.Office;
using SampleWeb.Pages.Shiny;
using SampleWeb.Pages.ShinyShellDemo;

namespace SampleWeb;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppWeb<App>()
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
			// Docking, as the controls sample registers its panels. The tray, hot keys and notch
			// window it also adds report themselves unsupported in the browser.
			.UseShinyDesktop(cfg => cfg
				.UseQuickEntryWindow()
				.AddDockPanel<Sample.Features.Docking.SolutionExplorerPanel>("solution-explorer", "Solution Explorer", "📁")
				.AddDockPanel<Sample.Features.Docking.OutputPanel>("output", "Output", "🖥️")
				.AddDockPanel<Sample.Features.Docking.PropertiesPanel>("properties", "Properties", "🔧")
				.AddDockPanel<Sample.Features.Docking.EditorPanel>("editor", icon: "📄")
			)
			// The Office controls draw on SKCanvasView. UseShinyOfficeWeb is UseShinyOffice + UseSkiaSharpWeb
			// (in that order: the last registration for a view type wins) plus the keyboard handlers for the
			// editors and the Spreadsheet grid, and the browser's file dialogs and downloads for File ▸ Open /
			// Save / Save As / Export / Print. It replaces UseSkiaSharpWeb for the whole app.
			// FloorPlanView is an SKCanvasView and UseShinyFloorPlan calls UseSkiaSharp, whose stock net11.0
			// canvas handler throws. It goes before UseShinyOfficeWeb so the web canvas handler wins.
			.UseShinyFloorPlan()
			.UseShinyOfficeWeb()
			.UseShinyGamepad()
			// The Shiny Shell tab: Shiny.Maui.Shell with its ShinyDialogs and UxDiversDialogs add-ons.
			.UseShinyShellDemo()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("BricolageGrotesque.ttf", Theme.Display);
				fonts.AddFont("InstrumentSans.ttf", Theme.Body);
				fonts.AddFont("Lucide.ttf", Theme.Icons);
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});
		// The chat demo's canned conversation, as the controls sample registers it.
		builder.Services.AddSingleton<Sample.Features.Chat.InMemoryChatSessionProvider>();
		// The Security PIN page's sound setting.
		builder.Services.AddSingleton<Sample.AppSettings>();
		// The scheduler demos' events, as the controls sample registers them.
		builder.Services.AddSingleton<Shiny.Maui.Controls.Scheduler.ISchedulerEventProvider, Sample.Features.Scheduler.SampleSchedulerProvider>();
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
