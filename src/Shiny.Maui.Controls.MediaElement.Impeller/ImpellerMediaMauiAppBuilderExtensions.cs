using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Media;
using Shiny.Maui.Controls.Media.Impeller;

namespace Shiny;

public static class ImpellerMediaMauiAppBuilderExtensions
{
	/// <summary>
	/// The Shiny <see cref="MediaElement"/> and <see cref="VideoText"/> on the Impeller backend. Call after the host's
	/// <c>UseMauiAppImpeller...</c> (which registers the host's media engines), instead of <c>UseShinyMediaElement()</c>.
	/// Video is drawn inside the scene, so the transport bar and anything else drawn sits on top of it.
	/// </summary>
	public static MauiAppBuilder UseShinyMediaElementImpeller(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			// MediaElement is a ContentView; its own handler adds real window fullscreen to the drawn fullscreen page.
			handlers.AddHandler<MediaElement>(static _ => new ImpellerMediaElementHandler());
			handlers.AddHandler<MediaSurface>(static _ => new ImpellerMediaSurfaceHandler());
			handlers.AddHandler<VideoText>(static _ => new ImpellerVideoTextHandler());
		});
		MediaPlayerBackends.Factory = static () => new ImpellerMediaPlayerBackend();
		return builder;
	}
}
