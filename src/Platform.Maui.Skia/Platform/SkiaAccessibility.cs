using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>One entry of a window's accessibility tree, in reading order, with its bounds in window units.</summary>
public sealed record SkiaSemanticNode(
	string Id,
	SkiaSemanticRole Role,
	string Label,
	string? Hint,
	string? Value,
	bool? Checked,
	bool? Selected,
	int HeadingLevel,
	bool Enabled,
	string? Placeholder,
	Rect Bounds)
{
	// Optional extras for bridges with richer models (Android's node provider, Apple's); the web mirror doesn't read them.

	/// <summary>The drawn view the node reads (for a virtual part, the view that owns it); actions go to it.</summary>
	internal SkiaView? Source { get; init; }

	/// <summary>Id of the nearest emitted ancestor node (a group, list or scroll container), or null at the top.</summary>
	public string? ParentId { get; init; }

	/// <summary>Position among its owner's virtual parts (see <see cref="SkiaView.AddVirtualSemantics"/>), else -1.</summary>
	public int VirtualIndex { get; init; } = -1;

	/// <summary>A slider's or progress bar's range and value.</summary>
	public SkiaSemanticRange? Range { get; init; }

	/// <summary>An editable field's selection or caret.</summary>
	public SkiaTextSelection? TextSelection { get; init; }

	/// <summary>For a scroll container: which way it can scroll now.</summary>
	public SkiaSemanticScroll Scroll { get; init; }

	public bool IsEditable { get; init; }
	public bool IsPassword { get; init; }
	public bool IsFocusable { get; init; }

	/// <summary>The node has the scene's keyboard focus.</summary>
	public bool IsFocused { get; init; }
}

/// <summary>A part of a drawn view that reads as an item of its own (see <see cref="SkiaView.AddVirtualSemantics"/>).</summary>
public readonly record struct SkiaVirtualSemantic(SkiaSemanticRole Role, string Label, Rect Bounds, bool? Selected);

/// <summary>A range control's bounds, value and step (0 when the control has no fixed step).</summary>
public readonly record struct SkiaSemanticRange(double Minimum, double Maximum, double Current, double Step = 0);

/// <summary>A text selection; a caret when <see cref="Length"/> is 0.</summary>
public readonly record struct SkiaTextSelection(int Start, int Length);

/// <summary>What a scroll container can do now.</summary>
[Flags]
public enum SkiaSemanticScroll
{
	None = 0,
	/// <summary>The view is a scroll container (even when its content fits right now).</summary>
	Container = 1,
	/// <summary>It can scroll down / right.</summary>
	Forward = 2,
	/// <summary>It can scroll up / left.</summary>
	Backward = 4,
	/// <summary>It scrolls sideways rather than vertically.</summary>
	Horizontal = 8,
}

/// <summary>
/// Reads a window's scene as an accessibility tree for a host bridge (ARIA in the browser): what assistive technology
/// can reach right now (the top modal or overlay when one is up), in drawing order, skipping what's hidden, clipped
/// away, excluded or decorative. <see cref="SkiaSemanticActions"/> acts on its nodes.
/// </summary>
public static class SkiaAccessibility
{
	public static IReadOnlyList<SkiaSemanticNode> Collect(SkiaRoot root) => Collect(root, includeScrollContainers: false);

	/// <summary>
	/// Reads the tree; with <paramref name="includeScrollContainers"/>, scroll views are nodes too (role
	/// <see cref="SkiaSemanticRole.ScrollView"/>, usually unlabeled) and parent what they contain, for bridges that
	/// scroll a container (TalkBack's scroll actions, VoiceOver's three-finger swipe).
	/// </summary>
	public static IReadOnlyList<SkiaSemanticNode> Collect(SkiaRoot root, bool includeScrollContainers)
	{
		var nodes = new List<SkiaSemanticNode>();
		foreach (var layer in root.SemanticLayers())
			Visit(layer, root.Bounds, nodes, null, includeScrollContainers);
		return nodes;
	}

	static void Visit(SkiaView view, Rect clip, List<SkiaSemanticNode> nodes, string? parentId, bool scrollContainers)
	{
		if (!view.IsVisible || view.Opacity <= 0 || view.Semantics.IsExcluded)
			return;
		var bounds = view.BoundsInRoot();
		var shown = bounds.Intersect(clip);
		var onScreen = shown.Width > 0 && shown.Height > 0;
		if (view.ClipsToBounds && !onScreen)
			return;

		var role = EffectiveRole(view);
		var scroll = scrollContainers ? view.SemanticScroll : SkiaSemanticScroll.None;
		if (role is null && scroll.HasFlag(SkiaSemanticScroll.Container))
			role = SkiaSemanticRole.ScrollView;
		var node = role is { } r && onScreen ? Node(view, r, shown) : null;
		if (node is not null)
		{
			node = node with { ParentId = parentId, Scroll = scroll };
			nodes.Add(node);
		}
		var ownerId = node?.Id ?? parentId;

		var virtuals = new List<SkiaVirtualSemantic>();
		view.AddVirtualSemantics(virtuals);
		nodes.AddRange(virtuals
			.Select((v, i) => (v, i, rect: v.Bounds.Intersect(clip)))
			.Where(x => x.rect.Width > 0 && x.rect.Height > 0 && x.v.Label.Length > 0)
			.Select(x => new SkiaSemanticNode($"{view.SemanticId}.{x.i}", x.v.Role, x.v.Label, null, null, null, x.v.Selected, 0, view.IsEffectivelyEnabled, null, x.rect)
			{
				Source = view,
				ParentId = ownerId,
				VirtualIndex = x.i,
			}));

		// Controls read as one item: their insides (a button's label, a field's text) aren't separate.
		if (role is { } leaf && !IsContainer(leaf))
			return;
		var childClip = view.ClipsToBounds ? shown : clip;
		var childParent = node is not null && IsContainer(node.Role) ? node.Id : parentId;
		// A child that blocks what's beneath it (an open flyout's scrim) hides the siblings drawn before it.
		var children = view.Children.ToList();
		var firstReachable = children.FindLastIndex(c => c.IsVisible && c.SemanticBlocksBelow);
		foreach (var child in children.Skip(Math.Max(0, firstReachable)))
			Visit(child, childClip, nodes, childParent, scrollContainers);
	}

	static bool IsContainer(SkiaSemanticRole role) => role is SkiaSemanticRole.Group or SkiaSemanticRole.List or SkiaSemanticRole.ScrollView;

	static SkiaSemanticRole? EffectiveRole(SkiaView view)
	{
		var semantics = view.Semantics;
		if (semantics.IsHidden)
			return null;
		var described = !string.IsNullOrEmpty(semantics.Description);
		if (semantics.HeadingLevel > 0)
			return SkiaSemanticRole.Header;
		return semantics.Role switch
		{
			// Images without a description are decorative.
			SkiaSemanticRole.Image => described ? SkiaSemanticRole.Image : null,
			SkiaSemanticRole.None when described => view.Children.Count > 0 ? SkiaSemanticRole.Group : SkiaSemanticRole.Image,
			SkiaSemanticRole.None => null,
			var role => role,
		};
	}

	static SkiaSemanticNode? Node(SkiaView view, SkiaSemanticRole role, Rect shown)
	{
		var semantics = view.Semantics;
		var labeledBy = semantics.LabeledBy?.Invoke();
		var label = FirstText(semantics.Description, labeledBy?.SemanticText, view.SemanticText, role == SkiaSemanticRole.TextField ? view.SemanticPlaceholder : null);
		if (label.Length == 0 && role is SkiaSemanticRole.Text or SkiaSemanticRole.Header or SkiaSemanticRole.Group)
			return null;
		var root = view.Root;
		return new SkiaSemanticNode(
			view.SemanticId.ToString(System.Globalization.CultureInfo.InvariantCulture),
			role,
			label,
			string.IsNullOrEmpty(semantics.Hint) ? null : semantics.Hint,
			view.SemanticValue,
			view.SemanticChecked,
			null,
			semantics.HeadingLevel,
			view.IsEffectivelyEnabled,
			view.SemanticPlaceholder,
			shown)
		{
			Source = view,
			Range = view.SemanticRange,
			TextSelection = view.SemanticTextSelection,
			IsEditable = view.AcceptsTextInput && view.SemanticTextSelection is not null,
			IsPassword = view.SemanticIsPassword,
			IsFocusable = view.IsFocusable && view.IsEffectivelyEnabled,
			IsFocused = root is not null && root.FocusedView == view,
		};
	}

	static string FirstText(params string?[] candidates)
		=> candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? "";
}
