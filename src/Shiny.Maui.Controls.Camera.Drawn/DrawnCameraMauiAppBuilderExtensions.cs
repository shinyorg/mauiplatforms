using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Camera;
using Shiny.Maui.Controls.Camera.Drawn;

namespace Shiny;

public static class DrawnCameraMauiAppBuilderExtensions
{
	/// <summary>
	/// The Shiny <see cref="CameraView"/> on every drawn backend (Skia, Impeller, Microsoft.Maui.Graphics). Call it after
	/// the host's <c>UseMauiApp…</c> (which registers the host's cameras) and the backend's drawn adapter
	/// (<c>UseDrawnSkia()</c>, <c>UseDrawnImpeller()</c> or <c>UseDrawnGraphics()</c>), instead of <c>UseShinyCamera()</c>.
	/// </summary>
	/// <remarks>
	/// <c>UseShinyCamera()</c>'s <c>IMediaService</c> (the modal capture flow) isn't registered yet: the package registers
	/// it by type, which the drawn backends' no-reflection rule doesn't allow (see docs/skia/media-camera-plan.md).
	/// </remarks>
	public static MauiAppBuilder UseShinyCameraDrawn(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<CameraView>(static _ => new DrawnCameraViewHandler()));
		return builder;
	}
}
