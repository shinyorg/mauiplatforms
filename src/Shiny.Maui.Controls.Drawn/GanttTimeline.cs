using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Drawn;
using Shiny.Maui.Controls.Gantt;

namespace Shiny.Maui.Controls.Drawn;

/// <summary>
/// Lets a <see cref="GanttView"/>'s bars be dragged. The chart is drawn by a GraphicsView inside the timeline grid, and
/// the bar, edge, progress-handle and link drags are the grid's own PointerGestureRecognizer and PanGestureRecognizer.
/// A drawn backend's GraphicsView takes every press for its StartInteraction/DragInteraction events, so the grid's
/// recognizers never saw one and no bar moved (with a mouse or a finger).
/// </summary>
/// <remarks>
/// The Gantt never listens to its GraphicsView's interactions, so its drawing surface is made transparent to input and
/// presses fall through to the grid around it, as touches reach a parent's recognizers on the native platforms. Only a
/// GraphicsView inside a GanttView whose parent carries gesture recognizers is changed; every other GraphicsView keeps
/// its interactions. It is set on the view itself, through .NET MAUI's own view mapper (which every drawn backend
/// chains), so the backend's InputTransparent mapping keeps it.
/// </remarks>
static class GanttTimeline
{
	static bool s_installed;

	public static void Install()
	{
		if (s_installed)
			return;
		s_installed = true;
		Microsoft.Maui.Handlers.ViewHandler.ViewMapper.AppendToMapping("ShinyDrawnGanttSurface", static (_, view) =>
		{
			if (view is GraphicsView { InputTransparent: false } graphics && IsGanttDrawingSurface(graphics))
				graphics.InputTransparent = true;
		});
	}

	static bool IsGanttDrawingSurface(GraphicsView graphics)
		=> graphics.Parent is View { GestureRecognizers.Count: > 0 } && graphics.Ancestors().OfType<GanttView>().Any();
}
