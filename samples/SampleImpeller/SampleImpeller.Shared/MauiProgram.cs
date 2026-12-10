using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Maps;
using SampleImpeller.Pages.Shiny;
using SampleImpeller.Pages.ShinyShellDemo;
using Shiny;
using Shiny.Maui.Controls.Desktop.Docking;
using Shiny.Maui.Controls.Dialogs;

namespace SampleImpeller;

public static class MauiProgram
{
	/// <summary>What every head adds after its UseMauiAppImpeller...: the gallery's fonts, the Shiny Controls tab and the Shiny Shell demo.</summary>
	public static MauiAppBuilder ConfigureSampleImpeller(this MauiAppBuilder builder)
	{
		builder
			// MAUI's Map, drawn by Impeller from OpenStreetMap / Esri tiles.
			.UseMauiMapsImpeller()
			// The Shiny Controls tab: the core controls plus the Impeller pieces from this repo.
			.UseShinyControls()
			// Shiny.Maui.Controls.Impeller: the keyboard shortcut key source and frameless drawing for Shiny's borderless text
			// fields.
			.UseShinyControlsImpeller()
			// The desktop add-on with the quick entry window, as the controls sample registers it. The tray, hot keys and
			// notch window it also adds report themselves unsupported where the backend has nothing behind them. The
			// dock panels are registered below, with factories.
			.UseShinyDesktop(cfg => cfg.UseQuickEntryWindow())
			// Shiny.Maui.Controls.Impeller.Handlers: StaggeredGrid, VirtualizedGrid, CarouselGallery, FrostedGlassView's
			// blur, the chat composer's borderless editor and Gantt bar drags.
			.UseShinyControlsImpellerHandlers()
			.UseShinyGamepad()
			// MediaElement and VideoText, with the video drawn inside the scene from the host's players.
			.UseShinyMediaElementImpeller()
			.UseShinyCameraImpeller()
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
