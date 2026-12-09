
namespace Microsoft.Maui.Platform.Impeller.Media;

/// <summary>
/// A decoder or camera producing frames for <see cref="ImpellerVideoView"/> (implemented by hosts). Pull model: the source
/// raises <see cref="FrameAvailable"/> when a new frame exists, and the frame is imported only when a node draws it.
/// </summary>
public interface IImpellerVideoFrameSource
{
	/// <summary>A new frame can be drawn (raised on the UI thread). Nodes showing the source invalidate.</summary>
	event EventHandler? FrameAvailable;

	/// <summary>Raised when <see cref="IsReadable"/> changes (the source fell back to an overlay, or a new source is readable).</summary>
	event EventHandler? ReadableChanged;

	/// <summary>The natural frame size in pixels, before <see cref="Rotation"/>; empty until known.</summary>
	RenderSizeI FrameSize { get; }

	/// <summary>Clockwise rotation (0, 90, 180, 270) to show frames upright: sensors on iOS/Android.</summary>
	int Rotation { get; }

	/// <summary>Whether the preview should be shown mirrored (front and desktop cameras).</summary>
	bool IsMirrored { get; }

	/// <summary>False when the app can't read the frames' pixels (cross-origin media without CORS, DRM): show <see cref="CreateOverlay"/> instead.</summary>
	bool IsReadable { get; }

	/// <summary>
	/// The latest frame, imported for <paramref name="gpu"/> (a texture wrapped on that frame), or a CPU image when
	/// <paramref name="gpu"/> is null (CPU renderers and snapshots), ideally at about <paramref name="targetPixels"/>.
	/// Null when there's no frame yet. The image belongs to the source and stays valid for the frame being drawn.
	/// </summary>
	RenderImage? AcquireFrame(IImpellerGpuFrame? gpu, RenderSizeI targetPixels);

	/// <summary>The fallback for unreadable sources: the platform's own video view over the canvas, or null when the host has none.</summary>
	IImpellerNativeView? CreateOverlay();
}
