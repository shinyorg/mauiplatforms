using Microsoft.Maui.Controls;
using Microsoft.Maui.DevFlow.Agent.Core;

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
	}
}
