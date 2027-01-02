using CoreFoundation;
using Metal;
using Microsoft.Maui.Platform.Skia.Media;
using SkiaSharp;
#if __IOS__ || __TVOS__
using PlatformView = UIKit.UIView;
#else
using PlatformView = AppKit.NSView;
#endif

namespace Microsoft.Maui.Platform.Skia.Apple.Media;

/// <summary>
/// The Metal (Ganesh) frame an Apple host's view is drawing, so video and camera frames can be wrapped as textures on
/// its <see cref="GRContext"/> (shared by the macOS and iOS hosts: compiled into both). The host draws with
/// <c>using (SkiaGpuFrame.Enter(frame)) root.RenderFrame(canvas);</c> and calls <see cref="Commit"/> with the command
/// buffer that presents the frame, so resources the frame sampled are released once the GPU is done with them.
/// </summary>
internal sealed class AppleMetalFrame : ISkiaGpuFrame
{
	GRContext _context;
	List<Action>? _pending;

	public AppleMetalFrame(GRContext context, IMTLDevice device, PlatformView view)
	{
		_context = context;
		Device = device;
		View = view;
	}

	/// <summary>
	/// The view being drawn (the host's Metal view): players follow it to pace frames with its display and to put
	/// their picture-in-picture layer in its window.
	/// </summary>
	public PlatformView View { get; }

	/// <summary>The device the host's context draws with (texture caches are made for it).</summary>
	public IMTLDevice Device { get; }

	public SkiaExternalTextureKind TextureKind => SkiaExternalTextureKind.Metal;

	/// <summary>Changes whenever the host's context is replaced: images wrapped on the old one can't be drawn any more.</summary>
	public int ContextGeneration { get; private set; }

	/// <summary>The host draws with a new context from now on (iOS, back from the background).</summary>
	public void ReplaceContext(GRContext context)
	{
		_context = context;
		ContextGeneration++;
	}

	public SKImage? Wrap(in SkiaExternalTexture texture)
	{
		if (texture.Kind != SkiaExternalTextureKind.Metal || texture.Handle == 0 || texture.Width <= 0 || texture.Height <= 0)
			return null;
		using var backend = new GRBackendTexture(texture.Width, texture.Height, false, new GRMtlTextureInfo(texture.Handle));
		return SKImage.FromTexture(_context, backend, texture.Origin, texture.ColorType, SKAlphaType.Premul);
	}

	public void OnCompleted(Action release) => (_pending ??= []).Add(release);

	/// <summary>
	/// After the frame's Skia work was flushed: runs the frame's releases once <paramref name="commands"/> (committed
	/// after Skia's own buffers on the same queue, so it completes after them) has completed, on the main thread.
	/// </summary>
	public void Commit(IMTLCommandBuffer? commands)
	{
		var pending = _pending;
		_pending = null;
		if (pending is null)
			return;
		if (commands is null)
		{
			Run(pending);
			return;
		}
		commands.AddCompletedHandler(_ => DispatchQueue.MainQueue.DispatchAsync(() => Run(pending)));
	}

	static void Run(List<Action> actions)
	{
		foreach (var action in actions)
		{
			try
			{
				action();
			}
			catch (Exception ex)
			{
				SkiaDiagnostics.ReportUnhandled("GPU frame release", ex);
			}
		}
	}
}
