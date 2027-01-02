using Microsoft.Maui.Platform.MauiGraphics.Media;
#if __IOS__
using PlatformView = UIKit.UIView;
#else
using PlatformView = AppKit.NSView;
#endif

namespace Microsoft.Maui.Platform.MauiGraphics.Apple.Media;

/// <summary>
/// The Metal frame an Apple host's view is drawing (shared by the macOS and iOS hosts: compiled into both), so a
/// video source knows which view shows it (frame pacing, picture-in-picture). The host draws with
/// <c>using (MgGpuFrame.Enter(frame)) root.RenderFrame(canvas);</c>. Mg's interop API imports no Metal
/// textures yet, so <see cref="Wrap"/> declines and sources upload pixels instead.
/// </summary>
internal sealed class AppleMetalFrame(PlatformView view) : IMgGpuFrame
{
	public PlatformView View { get; } = view;

	public MgExternalTextureKind TextureKind => MgExternalTextureKind.Metal;

	public RenderImage? Wrap(in MgExternalTexture texture) => null;

	/// <summary>Display lists hold their own references to what they draw: releases can run at once.</summary>
	public void OnCompleted(Action release) => release();
}
