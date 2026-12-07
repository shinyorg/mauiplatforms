using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Camera;
using Shiny.Maui.Controls.Camera.Skia;

namespace Shiny;

public static class SkiaCameraMauiAppBuilderExtensions
{
	/// <summary>
	/// The Shiny <see cref="CameraView"/> on the Skia backend. Call after the host's <c>UseMauiAppSkia...</c> (which
	/// registers the host's cameras), instead of <c>UseShinyCamera()</c>.
	/// </summary>
	/// <remarks>
	/// <c>UseShinyCamera()</c>'s <c>IMediaService</c> (the modal capture flow) isn't registered yet: the package registers
	/// it by type, which the backend's no-reflection rule doesn't allow (see docs/skia/media-camera-plan.md).
	/// </remarks>
	public static MauiAppBuilder UseShinyCameraSkia(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<CameraView>(static _ => new SkiaCameraViewHandler()));
		return builder;
	}
}
