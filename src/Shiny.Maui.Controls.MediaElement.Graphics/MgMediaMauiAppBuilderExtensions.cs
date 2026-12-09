using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Media;
using Shiny.Maui.Controls.Media.Graphics;

namespace Shiny;

public static class MgMediaMauiAppBuilderExtensions
{
	/// <summary>
	/// The Shiny <see cref="MediaElement"/> and <see cref="VideoText"/> on the Mg backend. Call after the host's
	/// <c>UseMauiAppMg...</c> (which registers the host's media engines), instead of <c>UseShinyMediaElement()</c>.
	/// Video is drawn inside the scene, so the transport bar and anything else drawn sits on top of it.
	/// </summary>
	public static MauiAppBuilder UseShinyMediaElementMg(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			// MediaElement is a ContentView; its own handler adds real window fullscreen to the drawn fullscreen page.
			handlers.AddHandler<MediaElement>(static _ => new MgMediaElementHandler());
			handlers.AddHandler<MediaSurface>(static _ => new MgMediaSurfaceHandler());
			handlers.AddHandler<VideoText>(static _ => new MgVideoTextHandler());
		});
		MediaPlayerBackends.Factory = static () => new MgMediaPlayerBackend();
		return builder;
	}
}
