using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Maps;
using SampleSkia.Pages.Shiny;
using SampleSkia.Pages.ShinyShellDemo;
using Shiny;
using Shiny.Maui.Controls.Desktop.Docking;
using Shiny.Maui.Controls.Dialogs;
using Shiny.Maui.Controls.FloorPlan;

namespace SampleSkia;

public static class MauiProgram
{
	/// <summary>What every head adds after its UseMauiAppSkia...: the gallery's fonts, the Shiny Controls tab and the Shiny Shell demo.</summary>
	public static MauiAppBuilder ConfigureSampleSkia(this MauiAppBuilder builder)
	{
		builder
			// MAUI's Map, drawn by Skia from OpenStreetMap / Esri tiles.
			.UseMauiMapsSkia()
			// The Shiny Controls tab: the core controls plus the Skia pieces from this repo.
			.UseShinyControls()
			// Shiny.Maui.Controls.Skia: the keyboard shortcut key source and frameless drawing for Shiny's borderless text
			// fields.
			.UseShinyControlsSkia()
			// The desktop add-on with the quick entry window, as the controls sample registers it. The tray, hot keys and
			// notch window it also adds report themselves unsupported where the backend has nothing behind them. The
			// dock panels are registered below, with factories.
			.UseShinyDesktop(cfg => cfg.UseQuickEntryWindow())
			// FloorPlanView is an SKCanvasView and UseShinyFloorPlan calls UseSkiaSharp, whose stock canvas handler
			// doesn't draw here. It goes before UseShinyOfficeSkia so the Skia canvas handler wins.
			.UseShinyFloorPlan()
			// The Office controls draw on SKCanvasView. UseShinyOfficeSkia is UseShinyOffice + UseSkiaSharpSkia (in that
			// order: the last registration for a view type wins). It replaces UseSkiaSharpSkia for the whole app, so
			// SKCanvasView everywhere is drawn by it.
			.UseShinyOfficeSkia()
			// Shiny.Maui.Controls.Skia.Handlers: StaggeredGrid, VirtualizedGrid, CarouselGallery, the Office editors' and
			// the Spreadsheet's keyboard, FrostedGlassView's blur, the chat composer's borderless editor and Gantt bar
			// drags. After UseShinyOfficeSkia, whose SKCanvasView handler it extends.
			.UseShinyControlsSkiaHandlers()
			.UseShinyGamepad()
			// MediaElement and VideoText, with the video drawn inside the scene from the host's players.
			.UseShinyMediaElementSkia()
			.UseShinyCameraSkia()
			// The Shiny Shell tab: Shiny.Maui.Shell with its ShinyDialogs and UxDiversDialogs add-ons.
			.UseShinyShellDemo()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("BricolageGrotesque.ttf", Theme.Display);
				fonts.AddFont("InstrumentSans.ttf", Theme.Body);
				fonts.AddFont("Lucide.ttf", Theme.Icons);
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		// Factories, not types: the sample follows the backend's no-reflection rule.
		// The chat demo's canned conversation, as the controls sample registers it.
		builder.Services.AddSingleton(static _ => new Sample.Features.Chat.InMemoryChatSessionProvider());
		// The Security PIN page's sound setting.
		builder.Services.AddSingleton(static _ => new Sample.AppSettings());
		// The docking demo's panels. The controls sample uses cfg.AddDockPanel<TView>(), which activates the view type by
		// reflection; these are the same IDockableContentFactory registrations, constructing each panel directly.
		builder.Services.AddSingleton<IDockableContentFactory>(static _ => new DockPanelFactory("solution-explorer", "Solution Explorer", "📁", static () => new Sample.Features.Docking.SolutionExplorerPanel()));
		builder.Services.AddSingleton<IDockableContentFactory>(static _ => new DockPanelFactory("output", "Output", "🖥️", static () => new Sample.Features.Docking.OutputPanel()));
		builder.Services.AddSingleton<IDockableContentFactory>(static _ => new DockPanelFactory("properties", "Properties", "🔧", static () => new Sample.Features.Docking.PropertiesPanel()));
		builder.Services.AddSingleton<IDockableContentFactory>(static _ => new DockPanelFactory("editor", null, "📄", static () => new Sample.Features.Docking.EditorPanel()));
		// The scheduler demos' events, as the controls sample registers them.
		builder.Services.AddSingleton<Shiny.Maui.Controls.Scheduler.ISchedulerEventProvider>(
			static sp => new Sample.Features.Scheduler.SampleSchedulerProvider(sp.GetRequiredService<IDialogService>()));
		return builder;
	}
}
