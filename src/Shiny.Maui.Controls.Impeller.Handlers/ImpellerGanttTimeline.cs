using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Shiny.Maui.Controls.Gantt;

namespace Shiny.Maui.Controls.Impeller.Handlers;

/// <summary>
/// Lets a <see cref="GanttView"/>'s bars be dragged. The chart is drawn by a GraphicsView inside the timeline grid, and
/// the bar, edge, progress-handle and link drags are the grid's own PointerGestureRecognizer and PanGestureRecognizer.
/// The backend's GraphicsView takes every press for its StartInteraction/DragInteraction events, so the grid's
/// recognizers never saw one and no bar moved (with a mouse or a finger).
/// </summary>
/// <remarks>
/// The Gantt never listens to its GraphicsView's interactions, so its drawing surface is made transparent to input and
/// presses fall through to the grid around it, as touches reach a parent's recognizers on the native platforms. Only a
/// GraphicsView inside a GanttView whose parent carries gesture recognizers is changed; every other GraphicsView keeps
/// its interactions.
/// </remarks>
static class ImpellerGanttTimeline
{
	static bool s_installed;

	public static void Install()
	{
		if (s_installed)
			return;
		s_installed = true;
		// Under the InputTransparent key, so the shared view mapping that sets the node's flag can't undo it.
		GraphicsViewHandler.Mapper.AppendToMapping(nameof(IView.InputTransparent), static (handler, view) =>
		{
			if (view is GraphicsView graphics && IsGanttDrawingSurface(graphics))
				handler.PlatformView.InputTransparent = true;
		});
	}

	static bool IsGanttDrawingSurface(GraphicsView graphics)
		=> graphics.Parent is View { GestureRecognizers.Count: > 0 } && Ancestors(graphics).OfType<GanttView>().Any();

	static IEnumerable<Element> Ancestors(Element element)
	{
		for (var parent = element.Parent; parent is not null; parent = parent.Parent)
			yield return parent;
	}
}
