using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Drawn;
using Shiny.Maui.Controls.Media;
using Shiny.Maui.Controls.Media.Drawn;

namespace Shiny;

public static class DrawnMediaMauiAppBuilderExtensions
{
	/// <summary>
	/// The Shiny <see cref="MediaElement"/> and <see cref="VideoText"/> on every drawn backend (Skia, Impeller,
	/// Microsoft.Maui.Graphics). Call it after the host's <c>UseMauiApp…</c> (which registers the host's media engines)
	/// and the backend's drawn adapter, instead of <c>UseShinyMediaElement()</c>. Video is drawn inside the scene, so the
	/// transport bar and anything else drawn sits on top of it.
	/// </summary>
	public static MauiAppBuilder UseShinyMediaElementDrawn(this MauiAppBuilder builder)
	{
		builder
			// MediaElement is a ContentView the backend draws; the decorator adds real window fullscreen to its drawn fullscreen page.
			.AddDrawnDecorator<MediaElement>(static () => new MediaElementDecorator())
			.AddDrawnRenderer<MediaSurface>(static () => new MediaSurfaceRenderer())
			.AddDrawnRenderer<VideoText>(static () => new VideoTextRenderer());
		MediaPlayerBackends.Factory = static () => new DrawnMediaPlayerBackend();
		return builder;
	}
}
