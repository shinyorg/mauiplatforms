using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Media;
using Shiny.Maui.Controls.Media.Skia;

namespace Shiny;

public static class SkiaMediaMauiAppBuilderExtensions
{
	/// <summary>
	/// The Shiny <see cref="MediaElement"/> and <see cref="VideoText"/> on the Skia backend. Call after the host's
	/// <c>UseMauiAppSkia...</c> (which registers the host's media engines), instead of <c>UseShinyMediaElement()</c>.
	/// Video is drawn inside the scene, so the transport bar and anything else drawn sits on top of it.
	/// </summary>
	public static MauiAppBuilder UseShinyMediaElementSkia(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
		{
			// MediaElement is a ContentView; its own handler adds real window fullscreen to the drawn fullscreen page.
			handlers.AddHandler<MediaElement>(static _ => new SkiaMediaElementHandler());
			handlers.AddHandler<MediaSurface>(static _ => new SkiaMediaSurfaceHandler());
			handlers.AddHandler<VideoText>(static _ => new SkiaVideoTextHandler());
		});
		MediaPlayerBackends.Factory = static () => new SkiaMediaPlayerBackend();
		return builder;
	}
}
