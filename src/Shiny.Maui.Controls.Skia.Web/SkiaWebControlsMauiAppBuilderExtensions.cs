using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Hosting;
using Shiny.Controls.Office.Shell;
using Shiny.Maui.Controls.Desktop.FileDrop;
using Shiny.Maui.Controls.Skia.Web;

namespace Shiny;

public static class SkiaWebControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// The browser pieces of the Shiny controls on Platform.Maui.Skia.Web: window-level file drop, and the Office
	/// editors' File menu through the browser's open and save dialogs (the system dialogs on Chromium, a file input and
	/// downloads elsewhere). Call it after <c>UseShinyControlsSkia()</c> and <c>UseShinyOfficeSkia()</c>, and before
	/// <c>UseShinyDesktop(cfg => cfg.UseFileDrop())</c> if you use it, so this file drop service wins. An
	/// <see cref="IOfficeDocumentStore"/> the app registered first wins over the browser one.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsSkiaWeb(this MauiAppBuilder builder, Action<FileDropOptions>? configureFileDrop = null)
	{
		var options = new FileDropOptions();
		configureFileDrop?.Invoke(options);
		builder.Services.TryAddSingleton(options);
		builder.Services.AddSingleton<IFileDropService>(static sp => new SkiaWebFileDropService(
			sp.GetRequiredService<FileDropOptions>(),
			sp.GetService<IFileDropDelegate>(),
			sp.GetService<ILogger<SkiaWebFileDropService>>()));
		builder.Services.TryAddSingleton<IOfficeDocumentStore>(static _ => new SkiaWebOfficeDocumentStore());
		return builder;
	}
}
