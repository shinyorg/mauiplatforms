using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Desktop.FileDrop;
using Shiny.Maui.Controls.Impeller.Web;

namespace Shiny;

public static class ImpellerWebControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// The browser pieces of the Shiny controls on Platform.Maui.Impeller.Web: window-level file drop. Call it after
	/// <c>UseShinyControlsImpeller()</c>, and before <c>UseShinyDesktop(cfg => cfg.UseFileDrop())</c> if you use it, so this
	/// file drop service wins.
	/// </summary>
	public static MauiAppBuilder UseShinyControlsImpellerWeb(this MauiAppBuilder builder, Action<FileDropOptions>? configureFileDrop = null)
	{
		var options = new FileDropOptions();
		configureFileDrop?.Invoke(options);
		builder.Services.TryAddSingleton(options);
		builder.Services.AddSingleton<IFileDropService>(static sp => new ImpellerWebFileDropService(
			sp.GetRequiredService<FileDropOptions>(),
			sp.GetService<IFileDropDelegate>(),
			sp.GetService<ILogger<ImpellerWebFileDropService>>()));
		return builder;
	}
}
