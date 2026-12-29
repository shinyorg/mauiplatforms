using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Desktop.FileDrop;
using Shiny.Maui.Controls.Web;

namespace Shiny;

public static class WebControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds the browser backends Shiny.Maui.Controls has no web build of: handlers for
	/// <c>StaggeredGrid</c>, <c>VirtualizedGrid</c> and <c>CarouselGallery</c>, the key source for
	/// keyboard shortcuts and window-level file drop. Call it after <c>UseShinyControls()</c>, and before
	/// <c>UseShinyDesktop(cfg => cfg.UseFileDrop())</c> if you use it, so this file drop service wins.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsWeb(this MauiAppBuilder builder, Action<FileDropOptions>? configureFileDrop = null)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid>(static _ => new WebStaggeredGridHandler());
			handlers.AddHandler<Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid>(static _ => new WebVirtualizedGridHandler());
			handlers.AddHandler<Shiny.Maui.Controls.CarouselGallery.CarouselGallery>(static _ => new WebCarouselGalleryHandler());
		});

		WebKeyboardShortcuts.Install();

		var options = new FileDropOptions();
		configureFileDrop?.Invoke(options);
		builder.Services.TryAddSingleton(options);
		builder.Services.AddSingleton<IFileDropService>(static services => new WebFileDropService(
			services.GetRequiredService<FileDropOptions>(),
			services.GetService<IFileDropDelegate>(),
			services.GetService<Microsoft.Extensions.Logging.ILogger<WebFileDropService>>()));
		return builder;
	}
}
