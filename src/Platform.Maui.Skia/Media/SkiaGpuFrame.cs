using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Media;

/// <summary>The kind of platform GPU texture a host's renderer can wrap for Skia.</summary>
public enum SkiaExternalTextureKind
{
	/// <summary>A WebGPU texture imported into Dawn (emdawnwebgpu): <see cref="SkiaExternalTexture.Handle"/> is a WGPUTexture.</summary>
	Dawn,
	/// <summary>An MTLTexture (id&lt;MTLTexture&gt; pointer).</summary>
	Metal,
	/// <summary>A GL texture name (TEXTURE_2D).</summary>
	Gl,
	/// <summary>A VkImage (with the host's own image info).</summary>
	Vulkan,
	/// <summary>An ID3D12Resource / D3D11 texture.</summary>
	Direct3D,
	/// <summary>
	/// A GL texture name bound to GL_TEXTURE_EXTERNAL_OES (an Android SurfaceTexture fed by a decoder or camera). A GL
	/// frame (<see cref="Gl"/>) that accepts it says so by wrapping it.
	/// </summary>
	GlExternal,
}

/// <summary>A platform GPU texture holding one video or camera frame, for <see cref="ISkiaGpuFrame.Wrap"/>.</summary>
/// <param name="Kind">Which API the handle belongs to; it must match the frame's <see cref="ISkiaGpuFrame.TextureKind"/>.</param>
/// <param name="Handle">The texture handle (WGPUTexture, MTLTexture, GL texture name, ...).</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="ColorType">The texture's pixel layout as Skia names it (RGBA8 or BGRA8 for video).</param>
/// <param name="Origin">Where row 0 is (Ganesh only; Graphite textures are always top-left).</param>
public readonly record struct SkiaExternalTexture(
	SkiaExternalTextureKind Kind, nint Handle, int Width, int Height, SKColorType ColorType, GRSurfaceOrigin Origin = GRSurfaceOrigin.TopLeft);

/// <summary>
/// The GPU frame a host's renderer is drawing, exposed to scene nodes while they draw so they can wrap platform
/// textures (video, camera) as <see cref="SKImage"/>s on that frame's canvas. Hosts set it around their draw with
/// <see cref="SkiaGpuFrame.Enter"/>; with none set (CPU renderers, <see cref="SkiaRoot.Snapshot"/>), nodes draw CPU
/// images instead.
/// </summary>
public interface ISkiaGpuFrame
{
	/// <summary>The texture kind <see cref="Wrap"/> accepts.</summary>
	SkiaExternalTextureKind TextureKind { get; }

	/// <summary>Wraps a texture for drawing on this frame's canvas, or null when it can't. The image may be drawn only on this frame; the caller owns (and disposes) it.</summary>
	SKImage? Wrap(in SkiaExternalTexture texture);

	/// <summary>Runs <paramref name="release"/> once the GPU no longer needs this frame's resources (or at once when the host can't tell).</summary>
	void OnCompleted(Action release);
}

/// <summary>The current <see cref="ISkiaGpuFrame"/>, scoped to a host's frame.</summary>
public static class SkiaGpuFrame
{
	[ThreadStatic]
	static ISkiaGpuFrame? t_current;

	/// <summary>The frame being drawn on this thread, or null when the canvas is a CPU one.</summary>
	public static ISkiaGpuFrame? Current => t_current;

	/// <summary>Hosts: <c>using (SkiaGpuFrame.Enter(this)) root.RenderFrame(canvas);</c></summary>
	public static Scope Enter(ISkiaGpuFrame? frame)
	{
		var previous = t_current;
		t_current = frame;
		return new Scope(previous);
	}

	/// <summary>Restores the previous frame when disposed.</summary>
	public readonly struct Scope : IDisposable
	{
		readonly ISkiaGpuFrame? _previous;

		internal Scope(ISkiaGpuFrame? previous) => _previous = previous;

		public void Dispose() => t_current = _previous;
	}

	/// <summary>Runs <paramref name="draw"/> with no GPU frame current: for drawing into a CPU surface during a GPU frame.</summary>
	public static void WithoutGpu(Action draw)
	{
		using (Enter(null))
			draw();
	}
}
