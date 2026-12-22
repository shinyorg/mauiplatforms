using System.Globalization;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// One entry of a window's accessibility tree, in reading order, with its bounds in window units. Nodes are immutable
/// snapshots: <see cref="SkiaSemanticsMonitor"/> reads the tree again after the scene changed and reports, node by node
/// and property by property, what changed (<see cref="SkiaSemanticChanges"/>). The <see cref="Id"/> of a view's node
/// stays the same for the view's lifetime, so a bridge keeps its platform element per id.
/// </summary>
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
	/// <summary>The drawn view the node reads (for a virtual part, the view that owns it); actions go to it.</summary>
	internal SkiaView? Source { get; init; }

	/// <summary>Id of the nearest emitted ancestor node (a group, list, dialog or scroll container), or null at the top.</summary>
	public string? ParentId { get; init; }

	/// <summary>Position among its owner's virtual parts (see <see cref="SkiaView.AddVirtualSemantics"/>), else -1.</summary>
	public int VirtualIndex { get; init; } = -1;

	/// <summary>A slider's, stepper's or progress bar's range and value.</summary>
	public SkiaSemanticRange? Range { get; init; }

	/// <summary>Where <see cref="Range"/>'s value sits between its bounds, 0 to 1 (null without a range).</summary>
	public double? RangeFraction => Range is { } r && r.Maximum > r.Minimum ? Math.Clamp((r.Current - r.Minimum) / (r.Maximum - r.Minimum), 0, 1) : null;

	/// <summary>An editable field's selection or caret.</summary>
	public SkiaTextSelection? TextSelection { get; init; }

	/// <summary>For a scroll container: which way it can scroll now.</summary>
	public SkiaSemanticScroll Scroll { get; init; }

	public bool IsEditable { get; init; }
	public bool IsPassword { get; init; }
	public bool IsFocusable { get; init; }

	/// <summary>The node has the scene's keyboard focus.</summary>
	public bool IsFocused { get; init; }

	/// <summary>What a bridge can ask of the item (<see cref="SkiaAccessibility.Perform"/>, <see cref="SkiaAccessibility.SetText"/>).</summary>
	public SkiaSemanticCapabilities Capabilities { get; init; }

	/// <summary>The view's AutomationId (UI tests find items by it).</summary>
	public string? AutomationId { get; init; }

	/// <summary>Text fields: an editor (several lines) rather than an entry.</summary>
	public bool IsMultiline { get; init; }

	public bool IsReadOnly { get; init; }

	/// <summary>Text fields: the length of the text (also for passwords, whose <see cref="Value"/> is hidden).</summary>
	public int TextLength { get; init; }

	/// <summary>
	/// Scrolled out of view inside a scroll view (only read with <see cref="SkiaSemanticsOptions.IncludeOffscreen"/>):
	/// <see cref="Bounds"/> are its whole bounds, outside the viewport; <see cref="SkiaSemanticAction.ShowOnScreen"/>
	/// scrolls it in.
	/// </summary>
	public bool IsOffscreen { get; init; }

	/// <summary>For a <see cref="SkiaSemanticRole.List"/> or <see cref="SkiaSemanticRole.Grid"/>: the size of the whole data set (not just what is realized).</summary>
	public SkiaSemanticCollection? Collection { get; init; }

	/// <summary>Position in a set: a list item's index among all items, a radio button's or tab's place in its group.</summary>
	public SkiaSemanticCollectionItem? CollectionItem { get; init; }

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
	public SkiaLiveSetting LiveSetting { get; init; }

	/// <summary>Extra named actions (SwipeView items, context menu entries): <see cref="SkiaAccessibility.PerformCustomAction"/>.</summary>
	public IReadOnlyList<SkiaSemanticCustomAction> CustomActions { get; init; } = [];

	/// <summary>The landmark the node marks, for landmark navigation.</summary>
	public SkiaLandmark Landmark { get; init; }

	/// <summary>BCP-47 language of the node's text when it differs from the app's (null: the app's culture).</summary>
	public string? Language { get; init; }

	/// <summary>The node's text runs right to left (FlowDirection, resolved up the tree).</summary>
	public bool IsRightToLeft { get; init; }

	/// <summary>Id of the node whose text names this one (AutomationProperties.LabeledBy), when it is in the tree.</summary>
	public string? LabeledById { get; init; }
}

/// <summary>A node as a nesting bridge exposes it (<see cref="SkiaAccessibility.Nest"/>): the parent it nests under (null: the window) and whether it holds other nodes.</summary>
public readonly record struct SkiaNestedSemanticNode(SkiaSemanticNode Node, string? ParentId, bool HasChildren);

/// <summary>A part of a drawn view that reads as an item of its own (see <see cref="SkiaView.AddVirtualSemantics"/>).</summary>
public readonly record struct SkiaVirtualSemantic(SkiaSemanticRole Role, string Label, Rect Bounds, bool? Selected)
{
	/// <summary>False for a disabled part (a greyed-out menu item).</summary>
	public bool Enabled { get; init; } = true;

	public bool? Checked { get; init; }

	/// <summary>Expanded / collapsed for a part that opens something (a menu bar title).</summary>
	public bool? Expanded { get; init; }

	/// <summary>Position in its set (a calendar day's row and column).</summary>
	public SkiaSemanticCollectionItem? CollectionItem { get; init; }

	public string? Value { get; init; }

	public string? Hint { get; init; }
}

/// <summary>What an item of the accessibility tree supports; host bridges expose the matching platform actions.</summary>
[Flags]
public enum SkiaSemanticCapabilities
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
	/// <summary>The item is inside a scroll view (<see cref="SkiaSemanticAction.ScrollForward"/> and friends).</summary>
	Scroll = 32,
	/// <summary>Its context menu (a secondary click at its center).</summary>
	ShowMenu = 64,
	/// <summary>It expands and collapses (<see cref="SkiaSemanticAction.Expand"/> / <see cref="SkiaSemanticAction.Collapse"/>).</summary>
	ExpandCollapse = 128,
	/// <summary>A dialog that can be dismissed (Escape, VoiceOver's scrub).</summary>
	Dismiss = 256,
	/// <summary>A list that can bring any item into view by index (<see cref="SkiaAccessibility.ScrollToIndex"/>).</summary>
	ScrollToIndex = 512,
}

/// <summary>An action a host bridge asks of an item by id (VoiceOver's press, increment, scroll, ...); see <see cref="SkiaAccessibility.Perform"/>.</summary>
public enum SkiaSemanticAction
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
public readonly record struct SkiaSemanticCollection(int ItemCount, int RowCount, int ColumnCount, SkiaSemanticSelectionMode SelectionMode = SkiaSemanticSelectionMode.None)
{
	/// <summary>Items nest (a tree, a grouped list).</summary>
	public bool IsHierarchical { get; init; }
}

/// <summary>How many items of a collection can be selected.</summary>
public enum SkiaSemanticSelectionMode
{
	None,
	Single,
	Multiple,
}

/// <summary>An item's place in its set: 0-based <see cref="Index"/> of <see cref="SetSize"/>; row and column in a grid (-1 when not in one).</summary>
public readonly record struct SkiaSemanticCollectionItem(int Index, int SetSize, int Row = -1, int Column = -1)
{
	public int RowSpan { get; init; } = 1;
	public int ColumnSpan { get; init; } = 1;

	/// <summary>1-based position, as aria-posinset and AT-SPI POS_IN_SET count.</summary>
	public int PositionInSet => Index + 1;
}

/// <summary>A named extra action of a node (a SwipeView item, a context menu entry).</summary>
public readonly record struct SkiaSemanticCustomAction(int Id, string Label);

/// <summary>Implemented by drawn text views so bridges can read and navigate their text (VoiceOver's cursor, UIA text ranges, TalkBack granularity).</summary>
public interface ISkiaSemanticText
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
	(int Start, int End) GetBoundary(int offset, SkiaTextGranularity unit) => SkiaTextNavigation.Boundary(this, offset, unit);

	/// <summary>One rectangle per line a range covers, in window coordinates (UIA GetBoundingRectangles, AT-SPI range extents).</summary>
	Rect[] GetRangeRects(int start, int length) => GetSemanticRangeBounds(start, length) is { } r ? [r] : [];

	/// <summary>The character offset nearest a point in window coordinates; -1 when the view isn't laid out.</summary>
	int GetOffsetAtPoint(Point windowPoint) => -1;

	/// <summary>The part of the text in view (a single-line field scrolled sideways shows only part of it).</summary>
	(int Start, int Length) VisibleRange => (0, SemanticTextValue.Length);
}

/// <summary>A unit of text for reading and caret movement.</summary>
public enum SkiaTextGranularity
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

/// <summary>How a window's tree is read (see <see cref="SkiaAccessibility.Collect(SkiaRoot, SkiaSemanticsOptions)"/>).</summary>
/// <param name="IncludeScrollContainers">Scroll views are nodes too (role ScrollView, usually unlabeled) and parent what they hold.</param>
/// <param name="IncludeOffscreen">Content of scroll views scrolled out of view is read too (<see cref="SkiaSemanticNode.IsOffscreen"/>).</param>
/// <param name="Delay">How long after frames settle the monitor diffs the tree (default 150 ms).</param>
public sealed record SkiaSemanticsOptions(bool IncludeScrollContainers = true, bool IncludeOffscreen = true, TimeSpan? Delay = null)
{
	/// <summary>What the Apple bridges use: offscreen items, no scroll containers.</summary>
	public static SkiaSemanticsOptions Flat { get; } = new(IncludeScrollContainers: false, IncludeOffscreen: true);
}

/// <summary>
/// Reads a window's scene as an accessibility tree for a host bridge (ARIA in the browser, TalkBack, NSAccessibility,
/// UIAccessibility, UIA, AT-SPI): what assistive technology can reach right now (the top modal or overlay when one is up),
/// in drawing order, skipping what's hidden, clipped away, excluded or decorative. <see cref="SkiaSemanticActions"/> acts
/// on its nodes; bridges that keep ids act with <see cref="Perform"/>, <see cref="SetText"/> and <see cref="SetSelection"/>,
/// and follow changes with <see cref="SkiaSemanticsMonitor"/>.
/// </summary>
public static class SkiaAccessibility
{
	public static IReadOnlyList<SkiaSemanticNode> Collect(SkiaRoot root) => Collect(root, includeScrollContainers: false);

	/// <summary>
	/// Reads the tree. With <paramref name="includeScrollContainers"/>, scroll views are nodes too (role
	/// <see cref="SkiaSemanticRole.ScrollView"/>, usually unlabeled) and parent what they contain, for bridges that
	/// scroll a container (TalkBack's scroll actions). With <paramref name="includeOffscreen"/>, the content of scroll
	/// views that is scrolled out of view is read too, marked <see cref="SkiaSemanticNode.IsOffscreen"/> with its full
	/// bounds, so a screen reader can move to it and bring it into view (<see cref="SkiaSemanticAction.ShowOnScreen"/>).
	/// </summary>
	public static IReadOnlyList<SkiaSemanticNode> Collect(SkiaRoot root, bool includeScrollContainers, bool includeOffscreen = false)
		=> Collect(root, new SkiaSemanticsOptions(includeScrollContainers, includeOffscreen));

	/// <summary>Reads the tree as <paramref name="options"/> say.</summary>
	public static IReadOnlyList<SkiaSemanticNode> Collect(SkiaRoot root, SkiaSemanticsOptions options)
	{
		root.UpdateLayout();
		var nodes = new List<SkiaSemanticNode>();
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

	static bool Readable(SkiaView view) => view.IsVisible && view.Opacity > 0 && !view.Semantics.IsExcluded;

	static void Visit(SkiaView view, VisitArea area, List<SkiaSemanticNode> nodes, string? parentId)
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
		if (merges && interactive && role == SkiaSemanticRole.Button)
			role = SkiaSemanticRole.Group;
		var scroll = area.ScrollContainers ? view.SemanticScroll : SkiaSemanticScroll.None;
		if (role is null && scroll.HasFlag(SkiaSemanticScroll.Container))
			role = SkiaSemanticRole.ScrollView;
		var placed = role is not null ? Place(bounds, area) : null;
		var merged = merges && !interactive ? MergedText(view) : null;
		var node = role is { } r && placed is { } p ? Node(view, r, p.Bounds, area.InScroll, merged, merges && !interactive) : null;
		if (node is not null)
		{
			node = node with { ParentId = parentId, Scroll = scroll, IsOffscreen = placed!.Value.Offscreen };
			nodes.Add(node);
		}
		var ownerId = node?.Id ?? parentId;

		var virtuals = new List<SkiaVirtualSemantic>();
		view.AddVirtualSemantics(virtuals);
		var scrollCapability = area.InScroll ? SkiaSemanticCapabilities.Scroll : SkiaSemanticCapabilities.None;
		nodes.AddRange(virtuals
			.Select((v, i) => (v, i, placed: Place(v.Bounds, area)))
			.Where(x => x.placed is not null && x.v.Label.Length > 0)
			.Select(x => new SkiaSemanticNode($"{view.SemanticId}.{x.i}", x.v.Role, x.v.Label, x.v.Hint, x.v.Value, x.v.Checked, x.v.Selected, 0, view.IsEffectivelyEnabled && x.v.Enabled, null, x.placed!.Value.Bounds)
			{
				Source = view,
				ParentId = ownerId,
				VirtualIndex = x.i,
				Capabilities = (VirtualActivates(x.v.Role) ? SkiaSemanticCapabilities.Activate : SkiaSemanticCapabilities.None)
					| (x.v.Expanded is not null ? SkiaSemanticCapabilities.ExpandCollapse : SkiaSemanticCapabilities.None)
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
	public static bool IsContainer(SkiaSemanticRole role) => role is SkiaSemanticRole.Group or SkiaSemanticRole.List or SkiaSemanticRole.ScrollView
		or SkiaSemanticRole.MenuBar or SkiaSemanticRole.Grid or SkiaSemanticRole.Dialog or SkiaSemanticRole.Alert or SkiaSemanticRole.Menu
		or SkiaSemanticRole.TabList or SkiaSemanticRole.Toolbar or SkiaSemanticRole.RadioGroup;

	/// <summary>Containers that only structure the tree (no text of their own); flat bridges can leave them out.</summary>
	public static bool IsStructural(SkiaSemanticNode node) => node.Label.Length == 0 && node.CustomActions.Count == 0
		&& !node.Capabilities.HasFlag(SkiaSemanticCapabilities.Activate) && IsContainer(node.Role) && node.Role != SkiaSemanticRole.MenuBar;

	/// <summary>
	/// The tree as a bridge that nests its elements exposes it: each node with the parent it nests under. Containers that
	/// only structure the tree (an unlabeled group or scroll view) are left out and their items move up to the nearest
	/// container that is kept; lists, grids, tab bars, radio groups, menus, toolbars and dialogs always stay, labeled or
	/// not, because their items need them ("list, 200 items", "tab, 2 of 3"). Reading order is kept.
	/// </summary>
	public static IReadOnlyList<SkiaNestedSemanticNode> Nest(IReadOnlyList<SkiaSemanticNode> nodes)
	{
		var byId = new Dictionary<string, SkiaSemanticNode>(nodes.Count);
		foreach (var node in nodes)
			byId[node.Id] = node;
		var kept = nodes.Where(IsNested).Select(n => n.Id).ToHashSet();
		string? KeptParent(SkiaSemanticNode node)
		{
			var id = node.ParentId;
			while (id is not null && !kept.Contains(id))
				id = byId.TryGetValue(id, out var ancestor) ? ancestor.ParentId : null;
			return id;
		}
		var nested = nodes.Where(n => kept.Contains(n.Id)).Select(n => (Node: n, Parent: KeptParent(n))).ToList();
		var parents = nested.Where(n => n.Parent is not null).Select(n => n.Parent!).ToHashSet();
		return nested.Select(n => new SkiaNestedSemanticNode(n.Node, n.Parent, parents.Contains(n.Node.Id))).ToList();
	}

	/// <summary>Whether <see cref="Nest"/> keeps a node: everything but containers that only structure the tree.</summary>
	public static bool IsNested(SkiaSemanticNode node)
		=> !IsStructural(node) || node.Role is not (SkiaSemanticRole.Group or SkiaSemanticRole.ScrollView);

	/// <summary>Where an item reads: on screen (its visible part), offscreen in a scroll view (its whole bounds), or not at all.</summary>
	static (Rect Bounds, bool Offscreen)? Place(Rect bounds, VisitArea area)
	{
		var visible = bounds.Intersect(area.Visible);
		if (HasArea(visible))
			return (visible, false);
		var reachable = bounds.Intersect(area.Clip);
		return HasArea(reachable) ? (reachable, true) : null;
	}

	static VisitArea ChildArea(SkiaView view, Rect bounds, Rect reachable, VisitArea area)
	{
		var scroll = view is Controls.SkiaScrollView;
		var inScroll = area.InScroll || scroll;
		if (!view.ClipsToBounds)
			return area with { InScroll = inScroll };
		var visible = bounds.Intersect(area.Visible);
		// A scroll view's content reaches beyond its viewport when offscreen items are read.
		var clip = scroll && area.IncludeOffscreen ? Unbounded : reachable;
		return area with { Clip = clip, Visible = visible, InScroll = inScroll };
	}

	static bool VirtualActivates(SkiaSemanticRole role)
		=> role is not (SkiaSemanticRole.Text or SkiaSemanticRole.Header or SkiaSemanticRole.Image) && !IsContainer(role);

	/// <summary>The role the view reads as, or null when it isn't a node of its own (its children may still be).</summary>
	static SkiaSemanticRole? EffectiveRole(SkiaView view, Rect window)
	{
		var semantics = view.Semantics;
		if (semantics.IsHidden)
			return null;
		var described = !string.IsNullOrEmpty(semantics.Description);
		if (semantics.HeadingLevel > 0)
			return SkiaSemanticRole.Header;
		if (semantics.RoleOverride is { } forced)
			return forced == SkiaSemanticRole.None ? null : forced;
		return semantics.Role switch
		{
			// Images without a description are decorative.
			SkiaSemanticRole.Image => described ? SkiaSemanticRole.Image : null,
			// A view whose only meaning is a tap gesture reads as a button (as Android does for a clickable ViewGroup),
			// unless it covers the window (a tap that dismisses the keyboard on a whole page).
			SkiaSemanticRole.None when IsTapOnly(view, window) => SkiaSemanticRole.Button,
			SkiaSemanticRole.None when view.SemanticMergesDescendants => SkiaSemanticRole.Group,
			SkiaSemanticRole.None when described => view.Children.Count > 0 ? SkiaSemanticRole.Group : SkiaSemanticRole.Image,
			SkiaSemanticRole.None when semantics.Landmark != SkiaLandmark.None => SkiaSemanticRole.Group,
			SkiaSemanticRole.None => null,
			var role => role,
		};
	}

	static bool IsTapOnly(SkiaView view, Rect window)
	{
		if (!view.Semantics.ActivatesOnTap)
			return false;
		var bounds = view.BoundsInRoot();
		return bounds.Width * bounds.Height < window.Width * window.Height * 0.8;
	}

	static bool MergesDescendants(SkiaView view)
		=> view.SemanticMergesDescendants || (view.Semantics.ActivatesOnTap && view.Semantics.Role == SkiaSemanticRole.None && view.Semantics.RoleOverride is null);

	/// <summary>Whether something inside the view is a control of its own (a button, a field, a tappable card).</summary>
	static bool HasInteractiveDescendant(SkiaView view)
		=> view.Children.Where(Readable).Any(c => IsInteractive(c) || HasInteractiveDescendant(c));

	static bool IsInteractive(SkiaView view)
	{
		if (view.Semantics.IsHidden)
			return false;
		if (view.IsFocusable || view.Semantics.ActivatesOnTap || view.Semantics.HasContextMenu)
			return true;
		var role = view.Semantics.RoleOverride ?? view.Semantics.Role;
		if (role is SkiaSemanticRole.Button or SkiaSemanticRole.TextField or SkiaSemanticRole.CheckBox or SkiaSemanticRole.Switch
			or SkiaSemanticRole.Slider or SkiaSemanticRole.Stepper or SkiaSemanticRole.RadioButton or SkiaSemanticRole.Link
			or SkiaSemanticRole.Tab or SkiaSemanticRole.ComboBox or SkiaSemanticRole.MenuItem)
			return true;
		var parts = new List<SkiaVirtualSemantic>();
		view.AddVirtualSemantics(parts);
		return parts.Any(p => VirtualActivates(p.Role));
	}

	/// <summary>The texts inside a merging view, in reading order, joined by ", ".</summary>
	static string MergedText(SkiaView view)
	{
		var texts = new List<string>();
		CollectTexts(view, texts);
		return string.Join(", ", texts);
	}

	static void CollectTexts(SkiaView view, List<string> texts)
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
				var own = !semantics.IsHidden && role is SkiaSemanticRole.Text or SkiaSemanticRole.Header ? child.SemanticText : null;
				if (!string.IsNullOrWhiteSpace(own))
					texts.Add(own.Trim());
				CollectTexts(child, texts);
			}
		}
	}

	static SkiaSemanticNode? Node(SkiaView view, SkiaSemanticRole role, Rect shown, bool inScroll, string? merged, bool mergedLeaf)
	{
		var semantics = view.Semantics;
		var labeledBy = semantics.LabeledBy?.Invoke();
		var label = FirstText(semantics.Description, labeledBy?.SemanticText, view.SemanticText, merged, role is SkiaSemanticRole.TextField or SkiaSemanticRole.ComboBox ? view.SemanticPlaceholder : null);
		var actions = CustomActions(view, mergedLeaf);
		var capabilities = CapabilitiesFor(view, role, inScroll);
		var droppable = role is SkiaSemanticRole.Text or SkiaSemanticRole.Header or SkiaSemanticRole.MenuBar
			|| (role == SkiaSemanticRole.Group && semantics.Landmark == SkiaLandmark.None);
		if (label.Length == 0 && droppable && actions.Count == 0 && !capabilities.HasFlag(SkiaSemanticCapabilities.Activate))
			return null;
		if (label.Length == 0 && role == SkiaSemanticRole.Button && SkiaAccessibilityDebug.Enabled)
			SkiaAccessibilityDebug.Log($"unlabeled button: {view} (give it SemanticProperties.Description)");
		var root = view.Root;
		var textBox = view as Controls.SkiaTextBoxView;
		var expanded = semantics.Expanded ?? view.SemanticExpanded;
		return new SkiaSemanticNode(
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
			Capabilities = capabilities | (expanded is not null ? SkiaSemanticCapabilities.ExpandCollapse : SkiaSemanticCapabilities.None),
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
			IsModal = role is SkiaSemanticRole.Dialog or SkiaSemanticRole.Alert || view is SkiaOverlay { IsModal: true },
			LiveSetting = semantics.LiveSetting,
			CustomActions = actions.Select((a, i) => new SkiaSemanticCustomAction(i, a.Label)).ToArray(),
			Landmark = semantics.Landmark,
			IsRightToLeft = view.IsRightToLeft,
			LabeledById = labeledBy is { Root: not null } ? labeledBy.SemanticId.ToString(CultureInfo.InvariantCulture) : null,
		};
	}

	static SkiaSemanticCapabilities CapabilitiesFor(SkiaView view, SkiaSemanticRole role, bool inScroll)
	{
		var capabilities = role switch
		{
			SkiaSemanticRole.Button or SkiaSemanticRole.CheckBox or SkiaSemanticRole.Switch or SkiaSemanticRole.RadioButton
				or SkiaSemanticRole.Tab or SkiaSemanticRole.Link or SkiaSemanticRole.MenuItem or SkiaSemanticRole.TextField
				or SkiaSemanticRole.ComboBox => SkiaSemanticCapabilities.Activate,
			SkiaSemanticRole.Slider or SkiaSemanticRole.Stepper => SkiaSemanticCapabilities.Increment | SkiaSemanticCapabilities.Decrement,
			SkiaSemanticRole.Dialog or SkiaSemanticRole.Alert => SkiaSemanticCapabilities.Dismiss,
			_ => SkiaSemanticCapabilities.None,
		};
		if (view.Semantics.ActivatesOnTap || view.SemanticSelected is not null)
			capabilities |= SkiaSemanticCapabilities.Activate;
		if (view.IsFocusable && view.IsEffectivelyEnabled)
			capabilities |= SkiaSemanticCapabilities.Focus;
		if (view.AcceptsTextInput && view.SemanticTextSelection is not null && view is not Controls.SkiaTextBoxView { IsReadOnly: true })
			capabilities |= SkiaSemanticCapabilities.SetText;
		if (inScroll)
			capabilities |= SkiaSemanticCapabilities.Scroll;
		if (view.HasContextMenu)
			capabilities |= SkiaSemanticCapabilities.ShowMenu;
		if (view.SemanticCollection is not null && view is Controls.SkiaScrollView)
			capabilities |= SkiaSemanticCapabilities.ScrollToIndex;
		return capabilities;
	}

	/// <summary>
	/// The node's custom actions, in a stable order: the view's own (swipe items), its context menu's entries, then (for
	/// an item that merges what's inside it) those of its descendants. Their index is the action id.
	/// </summary>
	static List<(string Label, Func<bool> Invoke)> CustomActions(SkiaView view, bool includeDescendants)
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

	static void AddActionsOf(SkiaView view, List<(string Label, Func<bool> Invoke)> actions)
	{
		var own = new List<SkiaSemanticCustomAction>();
		view.AddSemanticCustomActions(own);
		actions.AddRange(own.Where(a => a.Label.Length > 0).Select(a => (a.Label, (Func<bool>)(() => view.OnSemanticCustomAction(a.Id)))));
		actions.AddRange(view.Semantics.ContextActions.Where(a => a.Label.Length > 0).Select(a => (a.Label, (Func<bool>)(() =>
		{
			a.Invoke();
			return true;
		}))));
	}

	static IEnumerable<SkiaView> Descendants(SkiaView view)
	{
		foreach (var child in view.Children)
		{
			yield return child;
			foreach (var descendant in Descendants(child))
				yield return descendant;
		}
	}

	/// <summary>Radio buttons, tabs and menu entries without a set position get their place among their siblings.</summary>
	static void AssignSetPositions(List<SkiaSemanticNode> nodes)
	{
		var groups = nodes
			.Select((n, i) => (Node: n, Index: i))
			.Where(x => x.Node.CollectionItem is null && x.Node.Role is SkiaSemanticRole.RadioButton or SkiaSemanticRole.Tab or SkiaSemanticRole.MenuItem)
			.GroupBy(x => (x.Node.ParentId, x.Node.Role, Owner: x.Node.VirtualIndex >= 0 ? x.Node.Source : null))
			.ToList();
		foreach (var group in groups)
		{
			var members = group.ToList();
			for (var i = 0; i < members.Count; i++)
				nodes[members[i].Index] = members[i].Node with { CollectionItem = new SkiaSemanticCollectionItem(i, members.Count) };
		}
	}

	static string FirstText(params string?[] candidates)
		=> candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? "";

	/// <summary>The window's tree as normalized JSON (see <see cref="SkiaAccessibilityDump"/>): what tests compare with the golden file.</summary>
	public static string DumpTree(SkiaRoot root, SkiaSemanticsOptions? options = null) => SkiaAccessibilityDump.DumpTree(root, options);

	// ── Acting on items (host bridges) ──────────────────────────────────────

	/// <summary>The id of the item holding keyboard focus, or null.</summary>
	public static string? FocusedId(SkiaRoot root)
		=> root.FocusedView is { } focused ? IdOf(focused) : null;

	/// <summary>The id a view's node has (or would have) in the tree.</summary>
	public static string IdOf(SkiaView view) => view.SemanticId.ToString(CultureInfo.InvariantCulture);

	/// <summary>
	/// Does <paramref name="action"/> on the item <paramref name="id"/> (from <see cref="Collect(SkiaRoot)"/>). Activation
	/// taps the item's center, as a finger would, so every control reacts as it does to touch. False when the item is gone
	/// or doesn't support it.
	/// </summary>
	public static bool Perform(SkiaRoot root, string id, SkiaSemanticAction action)
	{
		var (view, part) = Find(root, id);
		if (view is null)
			return false;
		if (action == SkiaSemanticAction.Dismiss)
			return root.DismissTopLayer();
		if (!view.IsEffectivelyEnabled)
			return false;
		if (part >= 0)
			return action switch
			{
				SkiaSemanticAction.Activate => ActivatePart(root, view, part),
				SkiaSemanticAction.Expand => PartExpanded(view, part) != true && ActivatePart(root, view, part),
				SkiaSemanticAction.Collapse => PartExpanded(view, part) == true && ActivatePart(root, view, part),
				SkiaSemanticAction.ShowOnScreen => ShowOnScreen(view),
				_ => false,
			};
		// Acting on an item scrolled out of view brings it into view first, as a native list would.
		if (action is not (SkiaSemanticAction.ShowOnScreen or >= SkiaSemanticAction.ScrollForward and <= SkiaSemanticAction.ScrollRight) && !HasArea(Visible(root, view, view.BoundsInRoot())))
			ShowOnScreen(view);
		if (action is SkiaSemanticAction.Expand or SkiaSemanticAction.Collapse)
		{
			var expanded = view.Semantics.Expanded ?? view.SemanticExpanded;
			if (expanded is null || expanded == (action == SkiaSemanticAction.Expand))
				return false;
			action = SkiaSemanticAction.Activate;
		}
		if (view.OnSemanticAction(action))
			return true;
		if (action == SkiaSemanticAction.Activate && view.Semantics.Tap is { } tap)
			return tap();
		return action switch
		{
			SkiaSemanticAction.Activate => Tap(root, Center(root, view)),
			SkiaSemanticAction.Focus => FocusView(root, view),
			SkiaSemanticAction.Increment => Adjust(view, 1),
			SkiaSemanticAction.Decrement => Adjust(view, -1),
			SkiaSemanticAction.ShowMenu => SecondaryClick(root, Center(root, view)),
			SkiaSemanticAction.ShowOnScreen => ShowOnScreen(view),
			_ => Scroll(view, action),
		};
	}

	/// <summary>Runs the custom action <paramref name="actionId"/> (from <see cref="SkiaSemanticNode.CustomActions"/>) of item <paramref name="id"/>.</summary>
	public static bool PerformCustomAction(SkiaRoot root, string id, int actionId)
	{
		var (view, part) = Find(root, id);
		if (view is null || part >= 0 || !view.IsEffectivelyEnabled)
			return false;
		var actions = CustomActions(view, MergesDescendants(view) && !HasInteractiveDescendant(view));
		return actionId >= 0 && actionId < actions.Count && actions[actionId].Invoke();
	}

	/// <summary>Brings the item at data index <paramref name="index"/> of list <paramref name="id"/> into view (realizing it).</summary>
	public static bool ScrollToIndex(SkiaRoot root, string id, int index)
		=> Find(root, id) is ({ } view, < 0) && view.SemanticScrollToIndex(index);

	/// <summary>Replaces a text field's text (VoiceOver editing, UI tests typing into the element).</summary>
	public static bool SetText(SkiaRoot root, string id, string text)
		=> Find(root, id) is ({ IsEffectivelyEnabled: true } view, < 0) && view.SemanticSetText(text);

	/// <summary>Moves a text field's selection (a caret when <paramref name="length"/> is 0).</summary>
	public static bool SetSelection(SkiaRoot root, string id, int start, int length)
		=> Find(root, id) is ({ } view, < 0) && view.SemanticSetTextSelection(start, length);

	/// <summary>The page position of the nearest scroll view around the item (for "page 2 of 5" after a scroll), or null.</summary>
	public static (int Page, int Pages)? ScrollPosition(SkiaRoot root, string id)
		=> Find(root, id).View is { } view && Ancestors(view).OfType<Controls.SkiaScrollView>().FirstOrDefault() is { } scroll ? scroll.PagePosition : null;

	/// <summary>A text view's text services (boundaries, range bounds, lines) for a field or a label, or null for any other item.</summary>
	public static ISkiaSemanticText? Text(SkiaRoot root, string id)
		=> Find(root, id) is ({ } view, < 0) ? view.SemanticTextContent : null;

	/// <summary>The view behind an item, for bridges that need more than the tree says (null when it's gone).</summary>
	public static SkiaView? ViewOf(SkiaRoot root, string id) => Find(root, id).View;

	static (SkiaView? View, int Part) Find(SkiaRoot root, string id)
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

	static SkiaView? FindView(SkiaView view, int semanticId)
	{
		if (view.HasSemanticId(semanticId))
			return view;
		return view.Children.Select(c => FindView(c, semanticId)).FirstOrDefault(v => v is not null);
	}

	static bool? PartExpanded(SkiaView view, int part)
	{
		var parts = new List<SkiaVirtualSemantic>();
		view.AddVirtualSemantics(parts);
		return part < parts.Count ? parts[part].Expanded : null;
	}

	static bool ActivatePart(SkiaRoot root, SkiaView view, int part)
	{
		var parts = new List<SkiaVirtualSemantic>();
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
	static Point Center(SkiaRoot root, SkiaView view)
	{
		var visible = Visible(root, view, view.BoundsInRoot());
		return HasArea(visible) ? visible.Center : view.BoundsInRoot().Center;
	}

	/// <summary>The part of <paramref name="rect"/> (window coordinates) inside the window and every clipping ancestor of <paramref name="view"/>.</summary>
	static Rect Visible(SkiaRoot root, SkiaView view, Rect rect)
		=> Ancestors(view).Where(a => a.ClipsToBounds).Aggregate(rect.Intersect(root.Bounds), (r, a) => r.Intersect(a.BoundsInRoot()));

	static bool Tap(SkiaRoot root, Point position)
	{
		root.ActivateAt(position);
		return true;
	}

	static bool SecondaryClick(SkiaRoot root, Point position)
	{
		const long pointer = -0x5E4C;
		root.OnPointerPressed(pointer, position, SkiaPointerDevice.Mouse, SkiaPointerButtons.Secondary, SkiaKeyModifiers.None);
		root.OnPointerReleased(pointer, position, SkiaPointerDevice.Mouse, SkiaPointerButtons.Secondary, SkiaKeyModifiers.None);
		return true;
	}

	static bool FocusView(SkiaRoot root, SkiaView view)
	{
		if (!view.IsFocusable)
			return false;
		root.Focus(view);
		return root.FocusedView == view;
	}

	/// <summary>A step of a ranged view (its range's step, else a twentieth), else the arrow keys it answers to.</summary>
	static bool Adjust(SkiaView view, int steps)
	{
		if (view.SemanticRange is { } range)
		{
			var step = range.Step > 0 ? range.Step : (range.Maximum - range.Minimum) / 20;
			var target = Math.Clamp(range.Current + steps * step, Math.Min(range.Minimum, range.Maximum), Math.Max(range.Minimum, range.Maximum));
			return !target.Equals(range.Current) && view.SemanticSetValue(target);
		}
		var key = steps > 0 ? "ArrowUp" : "ArrowDown";
		var e = new SkiaKeyEventArgs(key, SkiaKeyModifiers.None);
		view.RaiseKeyDown(e);
		view.RaiseKeyUp(new SkiaKeyEventArgs(key, SkiaKeyModifiers.None));
		return e.Handled;
	}

	/// <summary>A page of the nearest scroll view around the item that can move that way (vertical first; Left/Right only sideways ones).</summary>
	static bool Scroll(SkiaView view, SkiaSemanticAction action)
	{
		var sideways = action is SkiaSemanticAction.ScrollLeft or SkiaSemanticAction.ScrollRight;
		var forward = action is SkiaSemanticAction.ScrollForward or SkiaSemanticAction.ScrollRight;
		return Ancestors(view)
			.Where(a => a.SemanticScroll.HasFlag(SkiaSemanticScroll.Container) && (!sideways || a.SemanticScroll.HasFlag(SkiaSemanticScroll.Horizontal)))
			.Any(a => a.SemanticScrollPage(forward));
	}

	internal static bool ShowOnScreen(SkiaView view)
	{
		var scrolls = Ancestors(view).OfType<Controls.SkiaScrollView>().ToList();
		foreach (var scroll in scrolls)
			scroll.RevealRootRect(view.BoundsInRoot(), 8);
		return scrolls.Count > 0;
	}

	static IEnumerable<SkiaView> Ancestors(SkiaView view)
	{
		for (var v = view.Parent; v is not null; v = v.Parent)
			yield return v;
	}
}

/// <summary>SKIA_A11Y_DEBUG=1: logs the tree's heuristic decisions (unlabeled buttons, tap-only views) to stderr.</summary>
internal static class SkiaAccessibilityDebug
{
	public static readonly bool Enabled = Environment.GetEnvironmentVariable("SKIA_A11Y_DEBUG") is { Length: > 0 } v && v != "0";

	public static void Log(string message) => Console.Error.WriteLine($"[skia-a11y] {message}");
}
