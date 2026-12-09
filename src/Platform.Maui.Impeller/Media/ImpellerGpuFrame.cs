
namespace Microsoft.Maui.Platform.Impeller.Media;

/// <summary>The kind of platform GPU texture a host's renderer can wrap for Impeller.</summary>
public enum ImpellerExternalTextureKind
{
	/// <summary>A WebGPU texture imported into Dawn (emdawnwebgpu): <see cref="ImpellerExternalTexture.Handle"/> is a WGPUTexture.</summary>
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

/// <summary>A platform GPU texture holding one video or camera frame, for <see cref="IImpellerGpuFrame.Wrap"/>.</summary>
/// <param name="Kind">Which API the handle belongs to; it must match the frame's <see cref="IImpellerGpuFrame.TextureKind"/>.</param>
/// <param name="Handle">The texture handle (WGPUTexture, MTLTexture, GL texture name, ...).</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="IsBgra">True for BGRA8 pixel layout (Apple video), false for RGBA8.
public readonly record struct ImpellerExternalTexture(
	ImpellerExternalTextureKind Kind, nint Handle, int Width, int Height, bool IsBgra = false);

/// <summary>
/// The GPU frame a host's renderer is drawing, exposed to scene nodes while they draw so they can wrap platform
/// textures (video, camera) as <see cref="RenderImage"/>s on that frame's canvas. Hosts set it around their draw with
/// <see cref="ImpellerGpuFrame.Enter"/>; with none set (CPU renderers, <see cref="ImpellerRoot.Snapshot"/>), nodes draw CPU
/// images instead.
/// </summary>
public interface IImpellerGpuFrame
{
	/// <summary>The texture kind <see cref="Wrap"/> accepts.</summary>
	ImpellerExternalTextureKind TextureKind { get; }

	/// <summary>Wraps a texture for drawing on this frame's canvas, or null when it can't. The image may be drawn only on this frame; the caller owns (and disposes) it.</summary>
	RenderImage? Wrap(in ImpellerExternalTexture texture);

	/// <summary>Runs <paramref name="release"/> once the GPU no longer needs this frame's resources (or at once when the host can't tell).</summary>
	void OnCompleted(Action release);
}

/// <summary>The current <see cref="IImpellerGpuFrame"/>, scoped to a host's frame.</summary>
public static class ImpellerGpuFrame
{
	[ThreadStatic]
	static IImpellerGpuFrame? t_current;

	/// <summary>The frame being drawn on this thread, or null when the canvas is a CPU one.</summary>
	public static IImpellerGpuFrame? Current => t_current;

	/// <summary>Hosts: <c>using (ImpellerGpuFrame.Enter(this)) root.RenderFrame(canvas);</c></summary>
	public static Scope Enter(IImpellerGpuFrame? frame)
	{
		var previous = t_current;
		t_current = frame;
		return new Scope(previous);
	}

	/// <summary>Restores the previous frame when disposed.</summary>
	public readonly struct Scope : IDisposable
	{
		readonly IImpellerGpuFrame? _previous;

		internal Scope(IImpellerGpuFrame? previous) => _previous = previous;

		public void Dispose() => t_current = _previous;
	}

	/// <summary>Runs <paramref name="draw"/> with no GPU frame current: for drawing into a CPU surface during a GPU frame.</summary>
	public static void WithoutGpu(Action draw)
	{
		using (Enter(null))
			draw();
	}
}
