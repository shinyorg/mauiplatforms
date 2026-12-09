using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Camera;
using Shiny.Maui.Controls.Camera.Graphics;

namespace Shiny;

public static class MgCameraMauiAppBuilderExtensions
{
	/// <summary>
	/// The Shiny <see cref="CameraView"/> on the Mg backend. Call after the host's <c>UseMauiAppMg...</c> (which
	/// registers the host's cameras), instead of <c>UseShinyCamera()</c>.
	/// </summary>
	/// <remarks>
	/// <c>UseShinyCamera()</c>'s <c>IMediaService</c> (the modal capture flow) isn't registered yet: the package registers
	/// it by type, which the backend's no-reflection rule doesn't allow (see docs/skia/media-camera-plan.md).
	/// </remarks>
	public static MauiAppBuilder UseShinyCameraMg(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<CameraView>(static _ => new MgCameraViewHandler()));
		return builder;
	}
}
