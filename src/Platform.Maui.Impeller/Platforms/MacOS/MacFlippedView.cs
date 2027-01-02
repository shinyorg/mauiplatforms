using AppKit;
using CoreGraphics;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.MacOS;

/// <summary>
/// A top-left-origin view: native views over the canvas (web views, video overlays) are placed in the scene's
/// coordinates. It is transparent to the mouse: a click it has no subview under goes to the Metal view beneath.
/// </summary>
sealed class MacFlippedView : NSView
{
	public MacFlippedView(CGRect frame) : base(frame)
	{
	}

	public override bool IsFlipped => true;

	public override NSView? HitTest(CGPoint point)
	{
		var hit = base.HitTest(point);
		return hit == this ? null : hit;
	}
}

/// <summary>
/// Any NSView over the Metal view: placed where its node is each frame, inside a clip view that shows only what the
/// node's clipping ancestors (scroll views) show, and hidden when the node is covered or detached.
/// </summary>
sealed class MacPlatformViewSlot : IImpellerNativeView
{
	readonly MacFlippedView _clip;
	readonly NSView _content;
	(Rect Bounds, Rect Clip, bool Visible) _placed;

	public MacPlatformViewSlot(NSView overlay, NSView content)
	{
		_content = content;
		_clip = new MacFlippedView(CGRect.Empty) { WantsLayer = true, Hidden = true };
		_clip.Layer!.MasksToBounds = true;
		_clip.AddSubview(content);
		overlay.AddSubview(_clip);
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		// Each frame: only a change moves the views.
		if (_placed == (bounds, clip, visible))
			return;
		_placed = (bounds, clip, visible);
		_clip.Hidden = !visible;
		if (!visible)
			return;
		_clip.Frame = new CGRect(clip.X, clip.Y, clip.Width, clip.Height);
		_content.Frame = new CGRect(bounds.X - clip.X, bounds.Y - clip.Y, bounds.Width, bounds.Height);
	}

	public void Dispose()
	{
		_content.RemoveFromSuperview();
		_clip.RemoveFromSuperview();
		_clip.Dispose();
	}
}
