using Microsoft.Maui.Controls;
using Microsoft.Maui.DevFlow.Agent.Core;
using Microsoft.Maui.Platform.Drawn.Automation;

namespace Microsoft.Maui.Platform.Drawn.DevFlow;

/// <summary>DevFlow's MAUI tree walker with each element's window bounds from the drawn scene.</summary>
public class DrawnVisualTreeWalker : VisualTreeWalker
{
	protected override BoundsInfo? ResolveWindowBounds(VisualElement ve)
		=> DrawnAgentService.Automation?.WindowOf(ve)?.BoundsOf(ve) is { } bounds
			? new BoundsInfo { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height }
			: null;

	protected override void PopulateNativeInfo(ElementInfo info, VisualElement ve)
	{
		base.PopulateNativeInfo(info, ve);
		info.NativeType ??= DrawnPlatform.CurrentOrNull?.Backend;
		// MAUI's IsVisible is the view's own: one in a hidden container (a layout kept for another window size), under a
		// transparent ancestor, scrolled out of view, or in no window at all (a recycled list cell) is still "visible"
		// there. Visible here means it shows.
		if (info.IsVisible && DrawnAgentService.Automation is { } automation && ve is not Page && !Shows(automation, ve))
			info.IsVisible = false;
	}

	static bool Shows(IDrawnAutomation automation, VisualElement ve)
		=> automation.WindowOf(ve) is { } window && window.IsShown(ve);
}
