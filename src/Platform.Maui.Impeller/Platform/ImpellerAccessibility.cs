using System.Globalization;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// One entry of a window's accessibility tree, in reading order, with its bounds in window units. Nodes are immutable
/// snapshots: <see cref="ImpellerSemanticsMonitor"/> reads the tree again after the scene changed and reports, node by node
/// and property by property, what changed (<see cref="ImpellerSemanticChanges"/>). The <see cref="Id"/> of a view's node
/// stays the same for the view's lifetime, so a bridge keeps its platform element per id.
/// </summary>
public sealed record ImpellerSemanticNode(
	string Id,
	ImpellerSemanticRole Role,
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
	/// <summary>The drawn view the node reads (for a virtual part, the view that owns it); actions go to it.</summary>
	internal ImpellerView? Source { get; init; }

	/// <summary>Id of the nearest emitted ancestor node (a group, list, dialog or scroll container), or null at the top.</summary>
	public string? ParentId { get; init; }

	/// <summary>Position among its owner's virtual parts (see <see cref="ImpellerView.AddVirtualSemantics"/>), else -1.</summary>
	public int VirtualIndex { get; init; } = -1;

	/// <summary>A slider's, stepper's or progress bar's range and value.</summary>
	public ImpellerSemanticRange? Range { get; init; }

	/// <summary>Where <see cref="Range"/>'s value sits between its bounds, 0 to 1 (null without a range).</summary>
	public double? RangeFraction => Range is { } r && r.Maximum > r.Minimum ? Math.Clamp((r.Current - r.Minimum) / (r.Maximum - r.Minimum), 0, 1) : null;

	/// <summary>An editable field's selection or caret.</summary>
	public ImpellerTextSelection? TextSelection { get; init; }

	/// <summary>For a scroll container: which way it can scroll now.</summary>
	public ImpellerSemanticScroll Scroll { get; init; }

	public bool IsEditable { get; init; }
	public bool IsPassword { get; init; }
	public bool IsFocusable { get; init; }

	/// <summary>The node has the scene's keyboard focus.</summary>
	public bool IsFocused { get; init; }

	/// <summary>What a bridge can ask of the item (<see cref="ImpellerAccessibility.Perform"/>, <see cref="ImpellerAccessibility.SetText"/>).</summary>
	public ImpellerSemanticCapabilities Capabilities { get; init; }

	/// <summary>The view's AutomationId (UI tests find items by it).</summary>
	public string? AutomationId { get; init; }

	/// <summary>Text fields: an editor (several lines) rather than an entry.</summary>
	public bool IsMultiline { get; init; }

	public bool IsReadOnly { get; init; }

	/// <summary>Text fields: the length of the text (also for passwords, whose <see cref="Value"/> is hidden).</summary>
	public int TextLength { get; init; }

	/// <summary>
	/// Scrolled out of view inside a scroll view (only read with <see cref="ImpellerSemanticsOptions.IncludeOffscreen"/>):
	/// <see cref="Bounds"/> are its whole bounds, outside the viewport; <see cref="ImpellerSemanticAction.ShowOnScreen"/>
	/// scrolls it in.
	/// </summary>
	public bool IsOffscreen { get; init; }

	/// <summary>For a <see cref="ImpellerSemanticRole.List"/> or <see cref="ImpellerSemanticRole.Grid"/>: the size of the whole data set (not just what is realized).</summary>
	public ImpellerSemanticCollection? Collection { get; init; }

	/// <summary>Position in a set: a list item's index among all items, a radio button's or tab's place in its group.</summary>
	public ImpellerSemanticCollectionItem? CollectionItem { get; init; }

	/// <summary>Expanded (true) or collapsed (false) for an item that opens something; null when it doesn't.</summary>
	public bool? Expanded { get; init; }

	/// <summary>Work in progress (a running activity indicator).</summary>
	public bool IsBusy { get; init; }

	public bool IsRequired { get; init; }

	/// <summary>The error text of an invalid value; null when valid.</summary>
	public string? ErrorText { get; init; }

	public bool IsInvalid => ErrorText is not null;

	/// <summary>A dialog that confines assistive technology while it is up (only its layer is in the tree).</summary>
	public bool IsModal { get; init; }

	/// <summary>Updates to the node's label or value are spoken (a live region).</summary>
	public ImpellerLiveSetting LiveSetting { get; init; }

	/// <summary>Extra named actions (SwipeView items, context menu entries): <see cref="ImpellerAccessibility.PerformCustomAction"/>.</summary>
	public IReadOnlyList<ImpellerSemanticCustomAction> CustomActions { get; init; } = [];

	/// <summary>The landmark the node marks, for landmark navigation.</summary>
	public ImpellerLandmark Landmark { get; init; }

	/// <summary>BCP-47 language of the node's text when it differs from the app's (null: the app's culture).</summary>
	public string? Language { get; init; }

	/// <summary>The node's text runs right to left (FlowDirection, resolved up the tree).</summary>
	public bool IsRightToLeft { get; init; }

	/// <summary>Id of the node whose text names this one (AutomationProperties.LabeledBy), when it is in the tree.</summary>
	public string? LabeledById { get; init; }
}

/// <summary>A node as a nesting bridge exposes it (<see cref="ImpellerAccessibility.Nest"/>): the parent it nests under (null: the window) and whether it holds other nodes.</summary>
public readonly record struct ImpellerNestedSemanticNode(ImpellerSemanticNode Node, string? ParentId, bool HasChildren);

/// <summary>A part of a drawn view that reads as an item of its own (see <see cref="ImpellerView.AddVirtualSemantics"/>).</summary>
public readonly record struct ImpellerVirtualSemantic(ImpellerSemanticRole Role, string Label, Rect Bounds, bool? Selected)
{
	/// <summary>False for a disabled part (a greyed-out menu item).</summary>
	public bool Enabled { get; init; } = true;

	public bool? Checked { get; init; }

	/// <summary>Expanded / collapsed for a part that opens something (a menu bar title).</summary>
	public bool? Expanded { get; init; }

	/// <summary>Position in its set (a calendar day's row and column).</summary>
	public ImpellerSemanticCollectionItem? CollectionItem { get; init; }

	public string? Value { get; init; }

	public string? Hint { get; init; }
}

/// <summary>What an item of the accessibility tree supports; host bridges expose the matching platform actions.</summary>
[Flags]
public enum ImpellerSemanticCapabilities
{
	None = 0,
	/// <summary>Click / double tap: a tap at the item's center (or its tap gesture).</summary>
	Activate = 1,
	/// <summary>The item can take keyboard focus.</summary>
	Focus = 2,
	Increment = 4,
	Decrement = 8,
	/// <summary>A text field whose text can be replaced and selection moved.</summary>
	SetText = 16,
	/// <summary>The item is inside a scroll view (<see cref="ImpellerSemanticAction.ScrollForward"/> and friends).</summary>
	Scroll = 32,
	/// <summary>Its context menu (a secondary click at its center).</summary>
	ShowMenu = 64,
	/// <summary>It expands and collapses (<see cref="ImpellerSemanticAction.Expand"/> / <see cref="ImpellerSemanticAction.Collapse"/>).</summary>
	ExpandCollapse = 128,
	/// <summary>A dialog that can be dismissed (Escape, VoiceOver's scrub).</summary>
	Dismiss = 256,
	/// <summary>A list that can bring any item into view by index (<see cref="ImpellerAccessibility.ScrollToIndex"/>).</summary>
	ScrollToIndex = 512,
}

/// <summary>An action a host bridge asks of an item by id (VoiceOver's press, increment, scroll, ...); see <see cref="ImpellerAccessibility.Perform"/>.</summary>
public enum ImpellerSemanticAction
{
	Activate,
	Focus,
	Increment,
	Decrement,
	ShowMenu,
	/// <summary>Scrolls the nearest scroll view around the item by a page toward its end (down, or right when it only scrolls sideways).</summary>
	ScrollForward,
	ScrollBackward,
	ScrollLeft,
	ScrollRight,
	/// <summary>Scrolls the scroll views around the item so it is in view (a screen reader moved to an offscreen item).</summary>
	ShowOnScreen,
	/// <summary>Opens what the item opens (activates it when collapsed).</summary>
	Expand,
	/// <summary>Closes what the item opened (activates it when expanded, else Escape).</summary>
	Collapse,
	/// <summary>Closes the dialog, popup or modal page the item is in (Escape).</summary>
	Dismiss,
}

/// <summary>A list's or grid's size, counted from its data (virtualized items included).</summary>
public readonly record struct ImpellerSemanticCollection(int ItemCount, int RowCount, int ColumnCount, ImpellerSemanticSelectionMode SelectionMode = ImpellerSemanticSelectionMode.None)
{
	/// <summary>Items nest (a tree, a grouped list).</summary>
	public bool IsHierarchical { get; init; }
}

/// <summary>How many items of a collection can be selected.</summary>
public enum ImpellerSemanticSelectionMode
{
	None,
	Single,
	Multiple,
}

/// <summary>An item's place in its set: 0-based <see cref="Index"/> of <see cref="SetSize"/>; row and column in a grid (-1 when not in one).</summary>
public readonly record struct ImpellerSemanticCollectionItem(int Index, int SetSize, int Row = -1, int Column = -1)
{
	public int RowSpan { get; init; } = 1;
	public int ColumnSpan { get; init; } = 1;

	/// <summary>1-based position, as aria-posinset and AT-SPI POS_IN_SET count.</summary>
	public int PositionInSet => Index + 1;
}

/// <summary>A named extra action of a node (a SwipeView item, a context menu entry).</summary>
public readonly record struct ImpellerSemanticCustomAction(int Id, string Label);

/// <summary>Implemented by drawn text views so bridges can read and navigate their text (VoiceOver's cursor, UIA text ranges, TalkBack granularity).</summary>
public interface IImpellerSemanticText
{
	/// <summary>The bounding box of a range of the text, in window coordinates (null when it isn't laid out).</summary>
	Rect? GetSemanticRangeBounds(int start, int length);

	/// <summary>The line holding character <paramref name="index"/> (0 for a single-line field).</summary>
	int GetSemanticLine(int index);

	/// <summary>The characters of line <paramref name="line"/>.</summary>
	(int Start, int Length) GetSemanticLineRange(int line);

	/// <summary>The text navigated (a password's bullets for a password field).</summary>
	string SemanticTextValue => "";

	/// <summary>How many lines the text is laid out in.</summary>
	int SemanticLineCount => 1;

	/// <summary>
	/// The unit of text around <paramref name="offset"/>: a grapheme cluster (what the caret steps over), a word with
	/// the spaces after it, a sentence, a laid-out line, a paragraph or the whole text. Start inclusive, end exclusive.
	/// </summary>
	(int Start, int End) GetBoundary(int offset, ImpellerTextGranularity unit) => ImpellerTextNavigation.Boundary(this, offset, unit);

	/// <summary>One rectangle per line a range covers, in window coordinates (UIA GetBoundingRectangles, AT-SPI range extents).</summary>
	Rect[] GetRangeRects(int start, int length) => GetSemanticRangeBounds(start, length) is { } r ? [r] : [];

	/// <summary>The character offset nearest a point in window coordinates; -1 when the view isn't laid out.</summary>
	int GetOffsetAtPoint(Point windowPoint) => -1;

	/// <summary>The part of the text in view (a single-line field scrolled sideways shows only part of it).</summary>
	(int Start, int Length) VisibleRange => (0, SemanticTextValue.Length);
}

/// <summary>A unit of text for reading and caret movement.</summary>
public enum ImpellerTextGranularity
{
	/// <summary>A grapheme cluster: an emoji ZWJ sequence, a flag or a letter with its marks is one character.</summary>
	Character,
	Word,
	Sentence,
	Line,
	Paragraph,
	Document,
}

/// <summary>A range control's bounds, value and step (0 when the control has no fixed step).</summary>
public readonly record struct ImpellerSemanticRange(double Minimum, double Maximum, double Current, double Step = 0);

/// <summary>A text selection; a caret when <see cref="Length"/> is 0.</summary>
public readonly record struct ImpellerTextSelection(int Start, int Length);

/// <summary>What a scroll container can do now.</summary>
[Flags]
public enum ImpellerSemanticScroll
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

/// <summary>How a window's tree is read (see <see cref="ImpellerAccessibility.Collect(ImpellerRoot, ImpellerSemanticsOptions)"/>).</summary>
/// <param name="IncludeScrollContainers">Scroll views are nodes too (role ScrollView, usually unlabeled) and parent what they hold.</param>
/// <param name="IncludeOffscreen">Content of scroll views scrolled out of view is read too (<see cref="ImpellerSemanticNode.IsOffscreen"/>).</param>
/// <param name="Delay">How long after frames settle the monitor diffs the tree (default 150 ms).</param>
public sealed record ImpellerSemanticsOptions(bool IncludeScrollContainers = true, bool IncludeOffscreen = true, TimeSpan? Delay = null)
{
	/// <summary>What the Apple bridges use: offscreen items, no scroll containers.</summary>
	public static ImpellerSemanticsOptions Flat { get; } = new(IncludeScrollContainers: false, IncludeOffscreen: true);
}

/// <summary>
/// Reads a window's scene as an accessibility tree for a host bridge (ARIA in the browser, TalkBack, NSAccessibility,
/// UIAccessibility, UIA, AT-SPI): what assistive technology can reach right now (the top modal or overlay when one is up),
/// in drawing order, skipping what's hidden, clipped away, excluded or decorative. <see cref="ImpellerSemanticActions"/> acts
/// on its nodes; bridges that keep ids act with <see cref="Perform"/>, <see cref="SetText"/> and <see cref="SetSelection"/>,
/// and follow changes with <see cref="ImpellerSemanticsMonitor"/>.
/// </summary>
public static class ImpellerAccessibility
{
	public static IReadOnlyList<ImpellerSemanticNode> Collect(ImpellerRoot root) => Collect(root, includeScrollContainers: false);

	/// <summary>
	/// Reads the tree. With <paramref name="includeScrollContainers"/>, scroll views are nodes too (role
	/// <see cref="ImpellerSemanticRole.ScrollView"/>, usually unlabeled) and parent what they contain, for bridges that
	/// scroll a container (TalkBack's scroll actions). With <paramref name="includeOffscreen"/>, the content of scroll
	/// views that is scrolled out of view is read too, marked <see cref="ImpellerSemanticNode.IsOffscreen"/> with its full
	/// bounds, so a screen reader can move to it and bring it into view (<see cref="ImpellerSemanticAction.ShowOnScreen"/>).
	/// </summary>
	public static IReadOnlyList<ImpellerSemanticNode> Collect(ImpellerRoot root, bool includeScrollContainers, bool includeOffscreen = false)
		=> Collect(root, new ImpellerSemanticsOptions(includeScrollContainers, includeOffscreen));

	/// <summary>Reads the tree as <paramref name="options"/> say.</summary>
	public static IReadOnlyList<ImpellerSemanticNode> Collect(ImpellerRoot root, ImpellerSemanticsOptions options)
	{
		root.UpdateLayout();
		var nodes = new List<ImpellerSemanticNode>();
		var area = new VisitArea(root.Bounds, root.Bounds, false, options.IncludeOffscreen, options.IncludeScrollContainers, root.Bounds);
		foreach (var layer in root.SemanticLayers())
			Visit(layer, area, nodes, null);
		AssignSetPositions(nodes);
		return nodes;
	}

	/// <param name="Clip">What an item must reach into to be read at all.</param>
	/// <param name="Visible">What is on screen (smaller than <paramref name="Clip"/> inside scroll views when offscreen items are read).</param>
	/// <param name="Window">The window's bounds (a view covering it is never a tap-only button).</param>
	readonly record struct VisitArea(Rect Clip, Rect Visible, bool InScroll, bool IncludeOffscreen, bool ScrollContainers, Rect Window);

	static readonly Rect Unbounded = new(-1e7, -1e7, 2e7, 2e7);

	static bool HasArea(Rect r) => r.Width > 0 && r.Height > 0;

	static bool Readable(ImpellerView view) => view.IsVisible && view.Opacity > 0 && !view.Semantics.IsExcluded;

	static void Visit(ImpellerView view, VisitArea area, List<ImpellerSemanticNode> nodes, string? parentId)
	{
		if (!Readable(view))
			return;
		var bounds = view.BoundsInRoot();
		var reachable = bounds.Intersect(area.Clip);
		if (view.ClipsToBounds && !HasArea(reachable))
			return;

		var role = EffectiveRole(view, area.Window);
		// A list item, a tap-only card or a swipe row reads as one item with its texts, unless it holds controls.
		var merges = role is not null && MergesDescendants(view);
		var interactive = merges && HasInteractiveDescendant(view);
		if (merges && interactive && role == ImpellerSemanticRole.Button)
			role = ImpellerSemanticRole.Group;
		var scroll = area.ScrollContainers ? view.SemanticScroll : ImpellerSemanticScroll.None;
		if (role is null && scroll.HasFlag(ImpellerSemanticScroll.Container))
			role = ImpellerSemanticRole.ScrollView;
		var placed = role is not null ? Place(bounds, area) : null;
		var merged = merges && !interactive ? MergedText(view) : null;
		var node = role is { } r && placed is { } p ? Node(view, r, p.Bounds, area.InScroll, merged, merges && !interactive) : null;
		if (node is not null)
		{
			node = node with { ParentId = parentId, Scroll = scroll, IsOffscreen = placed!.Value.Offscreen };
			nodes.Add(node);
		}
		var ownerId = node?.Id ?? parentId;

		var virtuals = new List<ImpellerVirtualSemantic>();
		view.AddVirtualSemantics(virtuals);
		var scrollCapability = area.InScroll ? ImpellerSemanticCapabilities.Scroll : ImpellerSemanticCapabilities.None;
		nodes.AddRange(virtuals
			.Select((v, i) => (v, i, placed: Place(v.Bounds, area)))
			.Where(x => x.placed is not null && x.v.Label.Length > 0)
			.Select(x => new ImpellerSemanticNode($"{view.SemanticId}.{x.i}", x.v.Role, x.v.Label, x.v.Hint, x.v.Value, x.v.Checked, x.v.Selected, 0, view.IsEffectivelyEnabled && x.v.Enabled, null, x.placed!.Value.Bounds)
			{
				Source = view,
				ParentId = ownerId,
				VirtualIndex = x.i,
				Capabilities = (VirtualActivates(x.v.Role) ? ImpellerSemanticCapabilities.Activate : ImpellerSemanticCapabilities.None)
					| (x.v.Expanded is not null ? ImpellerSemanticCapabilities.ExpandCollapse : ImpellerSemanticCapabilities.None)
					| scrollCapability,
				IsOffscreen = x.placed!.Value.Offscreen,
				Expanded = x.v.Expanded,
				CollectionItem = x.v.CollectionItem,
				IsRightToLeft = view.IsRightToLeft,
			}));

		// Controls read as one item: their insides (a button's label, a field's text) aren't separate.
		// A merged item (its texts are its label) is a leaf even with a container role.
		var container = role is null || (merges ? interactive : IsContainer(role.Value));
		if (!container)
			return;
		var childParent = node is not null ? node.Id : parentId;
		var childArea = ChildArea(view, bounds, reachable, area);
		// A child that blocks what's beneath it (an open flyout's scrim) hides the siblings drawn before it.
		var children = view.Children.ToList();
		var firstReachable = children.FindLastIndex(c => c.IsVisible && c.SemanticBlocksBelow);
		foreach (var child in children.Skip(Math.Max(0, firstReachable)))
			Visit(child, childArea, nodes, childParent);
	}

	/// <summary>Roles whose node holds other nodes (everything else reads as one item).</summary>
	public static bool IsContainer(ImpellerSemanticRole role) => role is ImpellerSemanticRole.Group or ImpellerSemanticRole.List or ImpellerSemanticRole.ScrollView
		or ImpellerSemanticRole.MenuBar or ImpellerSemanticRole.Grid or ImpellerSemanticRole.Dialog or ImpellerSemanticRole.Alert or ImpellerSemanticRole.Menu
		or ImpellerSemanticRole.TabList or ImpellerSemanticRole.Toolbar or ImpellerSemanticRole.RadioGroup;

	/// <summary>Containers that only structure the tree (no text of their own); flat bridges can leave them out.</summary>
	public static bool IsStructural(ImpellerSemanticNode node) => node.Label.Length == 0 && node.CustomActions.Count == 0
		&& !node.Capabilities.HasFlag(ImpellerSemanticCapabilities.Activate) && IsContainer(node.Role) && node.Role != ImpellerSemanticRole.MenuBar;

	/// <summary>
	/// The tree as a bridge that nests its elements exposes it: each node with the parent it nests under. Containers that
	/// only structure the tree (an unlabeled group or scroll view) are left out and their items move up to the nearest
	/// container that is kept; lists, grids, tab bars, radio groups, menus, toolbars and dialogs always stay, labeled or
	/// not, because their items need them ("list, 200 items", "tab, 2 of 3"). Reading order is kept.
	/// </summary>
	public static IReadOnlyList<ImpellerNestedSemanticNode> Nest(IReadOnlyList<ImpellerSemanticNode> nodes)
	{
		var byId = new Dictionary<string, ImpellerSemanticNode>(nodes.Count);
		foreach (var node in nodes)
			byId[node.Id] = node;
		var kept = nodes.Where(IsNested).Select(n => n.Id).ToHashSet();
		string? KeptParent(ImpellerSemanticNode node)
		{
			var id = node.ParentId;
			while (id is not null && !kept.Contains(id))
				id = byId.TryGetValue(id, out var ancestor) ? ancestor.ParentId : null;
			return id;
		}
		var nested = nodes.Where(n => kept.Contains(n.Id)).Select(n => (Node: n, Parent: KeptParent(n))).ToList();
		var parents = nested.Where(n => n.Parent is not null).Select(n => n.Parent!).ToHashSet();
		return nested.Select(n => new ImpellerNestedSemanticNode(n.Node, n.Parent, parents.Contains(n.Node.Id))).ToList();
	}

	/// <summary>Whether <see cref="Nest"/> keeps a node: everything but containers that only structure the tree.</summary>
	public static bool IsNested(ImpellerSemanticNode node)
		=> !IsStructural(node) || node.Role is not (ImpellerSemanticRole.Group or ImpellerSemanticRole.ScrollView);

	/// <summary>Where an item reads: on screen (its visible part), offscreen in a scroll view (its whole bounds), or not at all.</summary>
	static (Rect Bounds, bool Offscreen)? Place(Rect bounds, VisitArea area)
	{
		var visible = bounds.Intersect(area.Visible);
		if (HasArea(visible))
			return (visible, false);
		var reachable = bounds.Intersect(area.Clip);
		return HasArea(reachable) ? (reachable, true) : null;
	}

	static VisitArea ChildArea(ImpellerView view, Rect bounds, Rect reachable, VisitArea area)
	{
		var scroll = view is Controls.ImpellerScrollView;
		var inScroll = area.InScroll || scroll;
		if (!view.ClipsToBounds)
			return area with { InScroll = inScroll };
		var visible = bounds.Intersect(area.Visible);
		// A scroll view's content reaches beyond its viewport when offscreen items are read.
		var clip = scroll && area.IncludeOffscreen ? Unbounded : reachable;
		return area with { Clip = clip, Visible = visible, InScroll = inScroll };
	}

	static bool VirtualActivates(ImpellerSemanticRole role)
		=> role is not (ImpellerSemanticRole.Text or ImpellerSemanticRole.Header or ImpellerSemanticRole.Image) && !IsContainer(role);

	/// <summary>The role the view reads as, or null when it isn't a node of its own (its children may still be).</summary>
	static ImpellerSemanticRole? EffectiveRole(ImpellerView view, Rect window)
	{
		var semantics = view.Semantics;
		if (semantics.IsHidden)
			return null;
		var described = !string.IsNullOrEmpty(semantics.Description);
		if (semantics.HeadingLevel > 0)
			return ImpellerSemanticRole.Header;
		if (semantics.RoleOverride is { } forced)
			return forced == ImpellerSemanticRole.None ? null : forced;
		return semantics.Role switch
		{
			// Images without a description are decorative.
			ImpellerSemanticRole.Image => described ? ImpellerSemanticRole.Image : null,
			// A view whose only meaning is a tap gesture reads as a button (as Android does for a clickable ViewGroup),
			// unless it covers the window (a tap that dismisses the keyboard on a whole page).
			ImpellerSemanticRole.None when IsTapOnly(view, window) => ImpellerSemanticRole.Button,
			ImpellerSemanticRole.None when view.SemanticMergesDescendants => ImpellerSemanticRole.Group,
			ImpellerSemanticRole.None when described => view.Children.Count > 0 ? ImpellerSemanticRole.Group : ImpellerSemanticRole.Image,
			ImpellerSemanticRole.None when semantics.Landmark != ImpellerLandmark.None => ImpellerSemanticRole.Group,
			ImpellerSemanticRole.None => null,
			var role => role,
		};
	}

	static bool IsTapOnly(ImpellerView view, Rect window)
	{
		if (!view.Semantics.ActivatesOnTap)
			return false;
		var bounds = view.BoundsInRoot();
		return bounds.Width * bounds.Height < window.Width * window.Height * 0.8;
	}

	static bool MergesDescendants(ImpellerView view)
		=> view.SemanticMergesDescendants || (view.Semantics.ActivatesOnTap && view.Semantics.Role == ImpellerSemanticRole.None && view.Semantics.RoleOverride is null);

	/// <summary>Whether something inside the view is a control of its own (a button, a field, a tappable card).</summary>
	static bool HasInteractiveDescendant(ImpellerView view)
		=> view.Children.Where(Readable).Any(c => IsInteractive(c) || HasInteractiveDescendant(c));

	static bool IsInteractive(ImpellerView view)
	{
		if (view.Semantics.IsHidden)
			return false;
		if (view.IsFocusable || view.Semantics.ActivatesOnTap || view.Semantics.HasContextMenu)
			return true;
		var role = view.Semantics.RoleOverride ?? view.Semantics.Role;
		if (role is ImpellerSemanticRole.Button or ImpellerSemanticRole.TextField or ImpellerSemanticRole.CheckBox or ImpellerSemanticRole.Switch
			or ImpellerSemanticRole.Slider or ImpellerSemanticRole.Stepper or ImpellerSemanticRole.RadioButton or ImpellerSemanticRole.Link
			or ImpellerSemanticRole.Tab or ImpellerSemanticRole.ComboBox or ImpellerSemanticRole.MenuItem)
			return true;
		var parts = new List<ImpellerVirtualSemantic>();
		view.AddVirtualSemantics(parts);
		return parts.Any(p => VirtualActivates(p.Role));
	}

	/// <summary>The texts inside a merging view, in reading order, joined by ", ".</summary>
	static string MergedText(ImpellerView view)
	{
		var texts = new List<string>();
		CollectTexts(view, texts);
		return string.Join(", ", texts);
	}

	static void CollectTexts(ImpellerView view, List<string> texts)
	{
		foreach (var child in view.Children.Where(Readable))
		{
			var semantics = child.Semantics;
			var description = semantics.IsHidden ? null : semantics.Description;
			if (!string.IsNullOrWhiteSpace(description))
			{
				texts.Add(description.Trim());
			}
			else
			{
				var role = semantics.RoleOverride ?? semantics.Role;
				var own = !semantics.IsHidden && role is ImpellerSemanticRole.Text or ImpellerSemanticRole.Header ? child.SemanticText : null;
				if (!string.IsNullOrWhiteSpace(own))
					texts.Add(own.Trim());
				CollectTexts(child, texts);
			}
		}
	}

	static ImpellerSemanticNode? Node(ImpellerView view, ImpellerSemanticRole role, Rect shown, bool inScroll, string? merged, bool mergedLeaf)
	{
		var semantics = view.Semantics;
		var labeledBy = semantics.LabeledBy?.Invoke();
		var label = FirstText(semantics.Description, labeledBy?.SemanticText, view.SemanticText, merged, role is ImpellerSemanticRole.TextField or ImpellerSemanticRole.ComboBox ? view.SemanticPlaceholder : null);
		var actions = CustomActions(view, mergedLeaf);
		var capabilities = CapabilitiesFor(view, role, inScroll);
		var droppable = role is ImpellerSemanticRole.Text or ImpellerSemanticRole.Header or ImpellerSemanticRole.MenuBar
			|| (role == ImpellerSemanticRole.Group && semantics.Landmark == ImpellerLandmark.None);
		if (label.Length == 0 && droppable && actions.Count == 0 && !capabilities.HasFlag(ImpellerSemanticCapabilities.Activate))
			return null;
		if (label.Length == 0 && role == ImpellerSemanticRole.Button && ImpellerAccessibilityDebug.Enabled)
			ImpellerAccessibilityDebug.Log($"unlabeled button: {view} (give it SemanticProperties.Description)");
		var root = view.Root;
		var textBox = view as Controls.ImpellerTextBoxView;
		var expanded = semantics.Expanded ?? view.SemanticExpanded;
		return new ImpellerSemanticNode(
			view.SemanticId.ToString(CultureInfo.InvariantCulture),
			role,
			label,
			string.IsNullOrEmpty(semantics.Hint) ? null : semantics.Hint,
			view.SemanticValue,
			view.SemanticChecked,
			view.SemanticSelected,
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
			Capabilities = capabilities | (expanded is not null ? ImpellerSemanticCapabilities.ExpandCollapse : ImpellerSemanticCapabilities.None),
			AutomationId = view.AutomationId,
			IsMultiline = textBox?.IsMultiline ?? false,
			IsReadOnly = textBox?.IsReadOnly ?? false,
			TextLength = textBox?.Text.Length ?? 0,
			Collection = view.SemanticCollection,
			CollectionItem = view.SemanticCollectionItem,
			Expanded = expanded,
			IsBusy = view.SemanticIsBusy,
			IsRequired = semantics.IsRequired,
			ErrorText = string.IsNullOrEmpty(semantics.ErrorText) ? null : semantics.ErrorText,
			IsModal = role is ImpellerSemanticRole.Dialog or ImpellerSemanticRole.Alert || view is ImpellerOverlay { IsModal: true },
			LiveSetting = semantics.LiveSetting,
			CustomActions = actions.Select((a, i) => new ImpellerSemanticCustomAction(i, a.Label)).ToArray(),
			Landmark = semantics.Landmark,
			IsRightToLeft = view.IsRightToLeft,
			LabeledById = labeledBy is { Root: not null } ? labeledBy.SemanticId.ToString(CultureInfo.InvariantCulture) : null,
		};
	}

	static ImpellerSemanticCapabilities CapabilitiesFor(ImpellerView view, ImpellerSemanticRole role, bool inScroll)
	{
		var capabilities = role switch
		{
			ImpellerSemanticRole.Button or ImpellerSemanticRole.CheckBox or ImpellerSemanticRole.Switch or ImpellerSemanticRole.RadioButton
				or ImpellerSemanticRole.Tab or ImpellerSemanticRole.Link or ImpellerSemanticRole.MenuItem or ImpellerSemanticRole.TextField
				or ImpellerSemanticRole.ComboBox => ImpellerSemanticCapabilities.Activate,
			ImpellerSemanticRole.Slider or ImpellerSemanticRole.Stepper => ImpellerSemanticCapabilities.Increment | ImpellerSemanticCapabilities.Decrement,
			ImpellerSemanticRole.Dialog or ImpellerSemanticRole.Alert => ImpellerSemanticCapabilities.Dismiss,
			_ => ImpellerSemanticCapabilities.None,
		};
		if (view.Semantics.ActivatesOnTap || view.SemanticSelected is not null)
			capabilities |= ImpellerSemanticCapabilities.Activate;
		if (view.IsFocusable && view.IsEffectivelyEnabled)
			capabilities |= ImpellerSemanticCapabilities.Focus;
		if (view.AcceptsTextInput && view.SemanticTextSelection is not null && view is not Controls.ImpellerTextBoxView { IsReadOnly: true })
			capabilities |= ImpellerSemanticCapabilities.SetText;
		if (inScroll)
			capabilities |= ImpellerSemanticCapabilities.Scroll;
		if (view.HasContextMenu)
			capabilities |= ImpellerSemanticCapabilities.ShowMenu;
		if (view.SemanticCollection is not null && view is Controls.ImpellerScrollView)
			capabilities |= ImpellerSemanticCapabilities.ScrollToIndex;
		return capabilities;
	}

	/// <summary>
	/// The node's custom actions, in a stable order: the view's own (swipe items), its context menu's entries, then (for
	/// an item that merges what's inside it) those of its descendants. Their index is the action id.
	/// </summary>
	static List<(string Label, Func<bool> Invoke)> CustomActions(ImpellerView view, bool includeDescendants)
	{
		var actions = new List<(string Label, Func<bool> Invoke)>();
		AddActionsOf(view, actions);
		if (includeDescendants)
		{
			foreach (var descendant in Descendants(view).Where(Readable))
				AddActionsOf(descendant, actions);
		}
		return actions;
	}

	static void AddActionsOf(ImpellerView view, List<(string Label, Func<bool> Invoke)> actions)
	{
		var own = new List<ImpellerSemanticCustomAction>();
		view.AddSemanticCustomActions(own);
		actions.AddRange(own.Where(a => a.Label.Length > 0).Select(a => (a.Label, (Func<bool>)(() => view.OnSemanticCustomAction(a.Id)))));
		actions.AddRange(view.Semantics.ContextActions.Where(a => a.Label.Length > 0).Select(a => (a.Label, (Func<bool>)(() =>
		{
			a.Invoke();
			return true;
		}))));
	}

	static IEnumerable<ImpellerView> Descendants(ImpellerView view)
	{
		foreach (var child in view.Children)
		{
			yield return child;
			foreach (var descendant in Descendants(child))
				yield return descendant;
		}
	}

	/// <summary>Radio buttons, tabs and menu entries without a set position get their place among their siblings.</summary>
	static void AssignSetPositions(List<ImpellerSemanticNode> nodes)
	{
		var groups = nodes
			.Select((n, i) => (Node: n, Index: i))
			.Where(x => x.Node.CollectionItem is null && x.Node.Role is ImpellerSemanticRole.RadioButton or ImpellerSemanticRole.Tab or ImpellerSemanticRole.MenuItem)
			.GroupBy(x => (x.Node.ParentId, x.Node.Role, Owner: x.Node.VirtualIndex >= 0 ? x.Node.Source : null))
			.ToList();
		foreach (var group in groups)
		{
			var members = group.ToList();
			for (var i = 0; i < members.Count; i++)
				nodes[members[i].Index] = members[i].Node with { CollectionItem = new ImpellerSemanticCollectionItem(i, members.Count) };
		}
	}

	static string FirstText(params string?[] candidates)
		=> candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? "";

	/// <summary>The window's tree as normalized JSON (see <see cref="ImpellerAccessibilityDump"/>): what tests compare with the golden file.</summary>
	public static string DumpTree(ImpellerRoot root, ImpellerSemanticsOptions? options = null) => ImpellerAccessibilityDump.DumpTree(root, options);

	// ── Acting on items (host bridges) ──────────────────────────────────────

	/// <summary>The id of the item holding keyboard focus, or null.</summary>
	public static string? FocusedId(ImpellerRoot root)
		=> root.FocusedView is { } focused ? IdOf(focused) : null;

	/// <summary>The id a view's node has (or would have) in the tree.</summary>
	public static string IdOf(ImpellerView view) => view.SemanticId.ToString(CultureInfo.InvariantCulture);

	/// <summary>
	/// Does <paramref name="action"/> on the item <paramref name="id"/> (from <see cref="Collect(ImpellerRoot)"/>). Activation
	/// taps the item's center, as a finger would, so every control reacts as it does to touch. False when the item is gone
	/// or doesn't support it.
	/// </summary>
	public static bool Perform(ImpellerRoot root, string id, ImpellerSemanticAction action)
	{
		var (view, part) = Find(root, id);
		if (view is null)
			return false;
		if (action == ImpellerSemanticAction.Dismiss)
			return root.DismissTopLayer();
		if (!view.IsEffectivelyEnabled)
			return false;
		if (part >= 0)
			return action switch
			{
				ImpellerSemanticAction.Activate => ActivatePart(root, view, part),
				ImpellerSemanticAction.Expand => PartExpanded(view, part) != true && ActivatePart(root, view, part),
				ImpellerSemanticAction.Collapse => PartExpanded(view, part) == true && ActivatePart(root, view, part),
				ImpellerSemanticAction.ShowOnScreen => ShowOnScreen(view),
				_ => false,
			};
		// Acting on an item scrolled out of view brings it into view first, as a native list would.
		if (action is not (ImpellerSemanticAction.ShowOnScreen or >= ImpellerSemanticAction.ScrollForward and <= ImpellerSemanticAction.ScrollRight) && !HasArea(Visible(root, view, view.BoundsInRoot())))
			ShowOnScreen(view);
		if (action is ImpellerSemanticAction.Expand or ImpellerSemanticAction.Collapse)
		{
			var expanded = view.Semantics.Expanded ?? view.SemanticExpanded;
			if (expanded is null || expanded == (action == ImpellerSemanticAction.Expand))
				return false;
			action = ImpellerSemanticAction.Activate;
		}
		if (view.OnSemanticAction(action))
			return true;
		if (action == ImpellerSemanticAction.Activate && view.Semantics.Tap is { } tap)
			return tap();
		return action switch
		{
			ImpellerSemanticAction.Activate => Tap(root, Center(root, view)),
			ImpellerSemanticAction.Focus => FocusView(root, view),
			ImpellerSemanticAction.Increment => Adjust(view, 1),
			ImpellerSemanticAction.Decrement => Adjust(view, -1),
			ImpellerSemanticAction.ShowMenu => SecondaryClick(root, Center(root, view)),
			ImpellerSemanticAction.ShowOnScreen => ShowOnScreen(view),
			_ => Scroll(view, action),
		};
	}

	/// <summary>Runs the custom action <paramref name="actionId"/> (from <see cref="ImpellerSemanticNode.CustomActions"/>) of item <paramref name="id"/>.</summary>
	public static bool PerformCustomAction(ImpellerRoot root, string id, int actionId)
	{
		var (view, part) = Find(root, id);
		if (view is null || part >= 0 || !view.IsEffectivelyEnabled)
			return false;
		var actions = CustomActions(view, MergesDescendants(view) && !HasInteractiveDescendant(view));
		return actionId >= 0 && actionId < actions.Count && actions[actionId].Invoke();
	}

	/// <summary>Brings the item at data index <paramref name="index"/> of list <paramref name="id"/> into view (realizing it).</summary>
	public static bool ScrollToIndex(ImpellerRoot root, string id, int index)
		=> Find(root, id) is ({ } view, < 0) && view.SemanticScrollToIndex(index);

	/// <summary>Replaces a text field's text (VoiceOver editing, UI tests typing into the element).</summary>
	public static bool SetText(ImpellerRoot root, string id, string text)
		=> Find(root, id) is ({ IsEffectivelyEnabled: true } view, < 0) && view.SemanticSetText(text);

	/// <summary>Moves a text field's selection (a caret when <paramref name="length"/> is 0).</summary>
	public static bool SetSelection(ImpellerRoot root, string id, int start, int length)
		=> Find(root, id) is ({ } view, < 0) && view.SemanticSetTextSelection(start, length);

	/// <summary>The page position of the nearest scroll view around the item (for "page 2 of 5" after a scroll), or null.</summary>
	public static (int Page, int Pages)? ScrollPosition(ImpellerRoot root, string id)
		=> Find(root, id).View is { } view && Ancestors(view).OfType<Controls.ImpellerScrollView>().FirstOrDefault() is { } scroll ? scroll.PagePosition : null;

	/// <summary>A text view's text services (boundaries, range bounds, lines) for a field or a label, or null for any other item.</summary>
	public static IImpellerSemanticText? Text(ImpellerRoot root, string id)
		=> Find(root, id) is ({ } view, < 0) ? view.SemanticTextContent : null;

	/// <summary>The view behind an item, for bridges that need more than the tree says (null when it's gone).</summary>
	public static ImpellerView? ViewOf(ImpellerRoot root, string id) => Find(root, id).View;

	static (ImpellerView? View, int Part) Find(ImpellerRoot root, string id)
	{
		var dot = id.IndexOf('.');
		var viewPart = dot < 0 ? id : id[..dot];
		var part = -1;
		if (dot >= 0 && !int.TryParse(id.AsSpan(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out part))
			return (null, -1);
		if (!int.TryParse(viewPart, NumberStyles.None, CultureInfo.InvariantCulture, out var semanticId))
			return (null, -1);
		return (FindView(root, semanticId), part);
	}

	static ImpellerView? FindView(ImpellerView view, int semanticId)
	{
		if (view.HasSemanticId(semanticId))
			return view;
		return view.Children.Select(c => FindView(c, semanticId)).FirstOrDefault(v => v is not null);
	}

	static bool? PartExpanded(ImpellerView view, int part)
	{
		var parts = new List<ImpellerVirtualSemantic>();
		view.AddVirtualSemantics(parts);
		return part < parts.Count ? parts[part].Expanded : null;
	}

	static bool ActivatePart(ImpellerRoot root, ImpellerView view, int part)
	{
		var parts = new List<ImpellerVirtualSemantic>();
		view.AddVirtualSemantics(parts);
		if (part >= parts.Count || !parts[part].Enabled)
			return false;
		var visible = Visible(root, view, parts[part].Bounds);
		if (!HasArea(visible) && ShowOnScreen(view))
		{
			parts.Clear();
			view.AddVirtualSemantics(parts);
			visible = part < parts.Count ? Visible(root, view, parts[part].Bounds) : visible;
		}
		return HasArea(visible) && Tap(root, visible.Center);
	}

	/// <summary>Where to tap the view: the middle of its visible part.</summary>
	static Point Center(ImpellerRoot root, ImpellerView view)
	{
		var visible = Visible(root, view, view.BoundsInRoot());
		return HasArea(visible) ? visible.Center : view.BoundsInRoot().Center;
	}

	/// <summary>The part of <paramref name="rect"/> (window coordinates) inside the window and every clipping ancestor of <paramref name="view"/>.</summary>
	static Rect Visible(ImpellerRoot root, ImpellerView view, Rect rect)
		=> Ancestors(view).Where(a => a.ClipsToBounds).Aggregate(rect.Intersect(root.Bounds), (r, a) => r.Intersect(a.BoundsInRoot()));

	static bool Tap(ImpellerRoot root, Point position)
	{
		root.ActivateAt(position);
		return true;
	}

	static bool SecondaryClick(ImpellerRoot root, Point position)
	{
		const long pointer = -0x5E4C;
		root.OnPointerPressed(pointer, position, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.Secondary, ImpellerKeyModifiers.None);
		root.OnPointerReleased(pointer, position, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.Secondary, ImpellerKeyModifiers.None);
		return true;
	}

	static bool FocusView(ImpellerRoot root, ImpellerView view)
	{
		if (!view.IsFocusable)
			return false;
		root.Focus(view);
		return root.FocusedView == view;
	}

	/// <summary>A step of a ranged view (its range's step, else a twentieth), else the arrow keys it answers to.</summary>
	static bool Adjust(ImpellerView view, int steps)
	{
		if (view.SemanticRange is { } range)
		{
			var step = range.Step > 0 ? range.Step : (range.Maximum - range.Minimum) / 20;
			var target = Math.Clamp(range.Current + steps * step, Math.Min(range.Minimum, range.Maximum), Math.Max(range.Minimum, range.Maximum));
			return !target.Equals(range.Current) && view.SemanticSetValue(target);
		}
		var key = steps > 0 ? "ArrowUp" : "ArrowDown";
		var e = new ImpellerKeyEventArgs(key, ImpellerKeyModifiers.None);
		view.RaiseKeyDown(e);
		view.RaiseKeyUp(new ImpellerKeyEventArgs(key, ImpellerKeyModifiers.None));
		return e.Handled;
	}

	/// <summary>A page of the nearest scroll view around the item that can move that way (vertical first; Left/Right only sideways ones).</summary>
	static bool Scroll(ImpellerView view, ImpellerSemanticAction action)
	{
		var sideways = action is ImpellerSemanticAction.ScrollLeft or ImpellerSemanticAction.ScrollRight;
		var forward = action is ImpellerSemanticAction.ScrollForward or ImpellerSemanticAction.ScrollRight;
		return Ancestors(view)
			.Where(a => a.SemanticScroll.HasFlag(ImpellerSemanticScroll.Container) && (!sideways || a.SemanticScroll.HasFlag(ImpellerSemanticScroll.Horizontal)))
			.Any(a => a.SemanticScrollPage(forward));
	}

	internal static bool ShowOnScreen(ImpellerView view)
	{
		var scrolls = Ancestors(view).OfType<Controls.ImpellerScrollView>().ToList();
		foreach (var scroll in scrolls)
			scroll.RevealRootRect(view.BoundsInRoot(), 8);
		return scrolls.Count > 0;
	}

	static IEnumerable<ImpellerView> Ancestors(ImpellerView view)
	{
		for (var v = view.Parent; v is not null; v = v.Parent)
			yield return v;
	}
}

/// <summary>IMPELLER_A11Y_DEBUG=1: logs the tree's heuristic decisions (unlabeled buttons, tap-only views) to stderr.</summary>
internal static class ImpellerAccessibilityDebug
{
	public static readonly bool Enabled = Environment.GetEnvironmentVariable("IMPELLER_A11Y_DEBUG") is { Length: > 0 } v && v != "0";

	public static void Log(string message) => Console.Error.WriteLine($"[impeller-a11y] {message}");
}
