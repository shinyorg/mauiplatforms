using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using SampleGallery.Pages.Shiny;
using SampleGallery.Pages.ShinyShellDemo;
using Shiny.Maui.Controls.Desktop.Docking;
using Shiny.Maui.Controls.Dialogs;

namespace SampleGallery;

public static class GalleryProgram
{
	/// <summary>
	/// The gallery's own registrations, the same on every backend: the Shiny Shell demo, the gallery's fonts and the
	/// services the Shiny Controls pages ask for. Each backend's MauiProgram adds its own pieces first (maps, the Shiny
	/// Controls backend, camera, media element, Office) and then calls this.
	/// </summary>
	public static MauiAppBuilder ConfigureGallery(this MauiAppBuilder builder)
	{
		// Platform.Maui.Themes, picked on the Themes page or in the menu (GalleryThemes). A backend's bridge also draws its
		// fields (and on the drawn backends every control) in the theme's shapes; a drawn one loads the themes' fonts.
#if SKIA
		Platform.Maui.Themes.Skia.SkiaThemesHostBuilderExtensions.UseSkiaThemes(builder);
#elif IMPELLER
		Platform.Maui.Themes.Impeller.ImpellerThemesHostBuilderExtensions.UseImpellerThemes(builder);
#elif MAUIGRAPHICS
		Platform.Maui.Themes.Graphics.MgThemesHostBuilderExtensions.UseGraphicsThemes(builder);
#elif WEB
		// The DOM backend's bridge styles text and picker fields in the theme's frames.
		Platform.Maui.Themes.Web.WebThemesHostBuilderExtensions.UseWebThemes(builder);
#else
		Platform.Maui.Themes.ThemesHostBuilderExtensions.UseMauiThemes(builder);
#endif
		// A theme of the gallery's own (MauiThemes.Create), offered with the built-in ones.
		SampleThemes.Register();
		builder
			// The Shiny Shell tab: Shiny.Maui.Shell with its ShinyDialogs and UxDiversDialogs add-ons.
			.UseShinyShellDemo()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("BricolageGrotesque.ttf", Theme.Display);
				fonts.AddFont("InstrumentSans.ttf", Theme.Body);
				fonts.AddFont("Lucide.ttf", Theme.Icons);
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		// Factories, not types: the sample follows the drawn backends' no-reflection rule on every backend.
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
