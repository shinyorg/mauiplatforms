using Microsoft.Maui.Platform.Impeller.Interop;
using Microsoft.Maui.Platform.Impeller.Media;
#if __IOS__
using PlatformView = UIKit.UIView;
#else
using PlatformView = AppKit.NSView;
#endif

namespace Microsoft.Maui.Platform.Impeller.Apple.Media;

/// <summary>
/// The Metal frame an Apple host's view is drawing (shared by the macOS and iOS hosts: compiled into both): video and
/// camera frames wrap their MTLTextures (from a CVMetalTextureCache) as Impeller textures without a copy, and a source
/// knows which view shows it (frame pacing, picture-in-picture). The host draws with
/// <c>using (ImpellerGpuFrame.Enter(frame)) root.RenderFrame(canvas);</c>.
/// </summary>
internal sealed unsafe class AppleMetalFrame(PlatformView view) : IImpellerGpuFrame
{
	public PlatformView View { get; } = view;

	public ImpellerExternalTextureKind TextureKind => ImpellerExternalTextureKind.Metal;

	/// <summary>The MTLTexture as an Impeller texture (Impeller retains it while drawing it), or null when it can't.</summary>
	public RenderImage? Wrap(in ImpellerExternalTexture texture)
	{
		if (texture.Kind != ImpellerExternalTextureKind.Metal || texture.Handle == 0 || !ImpellerGraphics.HasContext)
			return null;
		var descriptor = new ImpellerTextureDescriptor
		{
			pixel_format = texture.IsBgra ? ImpellerPixelFormat.BGRA8888 : ImpellerPixelFormat.RGBA8888,
			size = new ImpellerISize { width = texture.Width, height = texture.Height },
			mip_count = 1,
		};
		var wrapped = ImpellerApi.ImpellerTextureCreateWithMetalTextureNew(ImpellerGraphics.Context, &descriptor, texture.Handle);
		return wrapped.IsNull ? null : RenderImage.FromTexture(wrapped, texture.Width, texture.Height, takeOwnership: true);
	}

	/// <summary>Display lists hold their own references to what they draw: releases can run at once.</summary>
	public void OnCompleted(Action release) => release();
}
