using AppKit;
using CoreGraphics;

namespace Microsoft.Maui.Platform.Impeller.MacOS;

/// <summary>A top-left-origin view: native views over the canvas (video overlays) are placed in the scene's coordinates.</summary>
sealed class MacFlippedView : NSView
{
	public MacFlippedView(CGRect frame) : base(frame)
	{
	}

	public override bool IsFlipped => true;
}
