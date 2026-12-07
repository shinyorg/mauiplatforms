using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// What a screen reader can do to a node of <see cref="SkiaAccessibility.Collect(SkiaRoot, bool)"/>, for host
/// bridges (TalkBack, VoiceOver, UIA). Activation and long presses are synthesized touches at the node's center, so
/// every control reacts exactly as it does to a finger; values, text, selection and scrolling go to the view's own
/// semantic hooks (<see cref="SkiaView.SemanticSetValue"/> and friends). Each returns false when the node can't do it.
/// </summary>
public static class SkiaSemanticActions
{
	const long LongPressPointer = -0x5E4B;
	static readonly TimeSpan LongPressHold = TimeSpan.FromMilliseconds(700);

	/// <summary>A tap at the node's center (a double tap in TalkBack, VoiceOver's activate).</summary>
	public static bool Activate(SkiaRoot root, SkiaSemanticNode node)
	{
		if (!node.Enabled)
			return false;
		root.ActivateAt(node.Bounds.Center);
		return true;
	}

	/// <summary>A press held at the node's center until long-press gestures and context menus fire, then released.</summary>
	public static bool LongPress(SkiaRoot root, SkiaSemanticNode node)
	{
		if (!node.Enabled || Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread() is not { } dispatcher)
			return false;
		var center = node.Bounds.Center;
		root.OnPointerPressed(LongPressPointer, center, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		dispatcher.DispatchDelayed(LongPressHold, () => root.OnPointerReleased(LongPressPointer, center, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None));
		return true;
	}

	/// <summary>Gives the node keyboard focus (a text field then takes the on-screen keyboard).</summary>
	public static bool Focus(SkiaRoot root, SkiaSemanticNode node)
	{
		if (!node.IsFocusable || node.Source is not { } view)
			return false;
		root.Focus(view);
		return root.FocusedView == view;
	}

	/// <summary>Takes keyboard focus away from the node.</summary>
	public static bool ClearFocus(SkiaRoot root, SkiaSemanticNode node)
	{
		if (node.Source is not { } view || root.FocusedView != view)
			return false;
		root.Focus(null);
		return true;
	}

	public static bool SetValue(SkiaSemanticNode node, double value)
		=> node.Enabled && node.Source is { } view && view.SemanticSetValue(value);

	/// <summary>One step up (or down, with a negative <paramref name="steps"/>): the range's step, else a twentieth of it.</summary>
	public static bool Adjust(SkiaSemanticNode node, int steps)
	{
		if (node.Range is not { } range)
			return false;
		var step = range.Step > 0 ? range.Step : (range.Maximum - range.Minimum) / 20;
		var target = Math.Clamp(range.Current + steps * step, Math.Min(range.Minimum, range.Maximum), Math.Max(range.Minimum, range.Maximum));
		return !target.Equals(range.Current) && SetValue(node, target);
	}

	public static bool SetText(SkiaSemanticNode node, string text)
		=> node.Enabled && node.IsEditable && node.Source is { } view && view.SemanticSetText(text);

	public static bool SetTextSelection(SkiaSemanticNode node, int start, int length)
		=> node.IsEditable && node.Source is { } view && view.SemanticSetTextSelection(start, length);

	/// <summary>Scrolls the node's container a page forward or backward.</summary>
	public static bool ScrollPage(SkiaSemanticNode node, bool forward)
		=> node.Source is { } view && view.SemanticScrollPage(forward);

	/// <summary>The topmost node under a point (window units): the last one in drawing order, preferring items over the containers around them.</summary>
	public static SkiaSemanticNode? HitTest(IReadOnlyList<SkiaSemanticNode> nodes, Point position)
	{
		var under = nodes.Where(n => n.Bounds.Contains(position)).ToList();
		return under.LastOrDefault(n => n.Role is not (SkiaSemanticRole.Group or SkiaSemanticRole.List or SkiaSemanticRole.ScrollView))
			?? under.LastOrDefault();
	}
}
