using System.Globalization;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>
/// One entry of a window's accessibility tree, in reading order, with its bounds in window units. Nodes are immutable
/// snapshots: <see cref="MgSemanticsMonitor"/> reads the tree again after the scene changed and reports, node by node
/// and property by property, what changed (<see cref="MgSemanticChanges"/>). The <see cref="Id"/> of a view's node
/// stays the same for the view's lifetime, so a bridge keeps its platform element per id.
/// </summary>
public sealed record MgSemanticNode(
	string Id,
	MgSemanticRole Role,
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
	internal MgView? Source { get; init; }

	/// <summary>Id of the nearest emitted ancestor node (a group, list, dialog or scroll container), or null at the top.</summary>
	public string? ParentId { get; init; }

	/// <summary>Position among its owner's virtual parts (see <see cref="MgView.AddVirtualSemantics"/>), else -1.</summary>
	public int VirtualIndex { get; init; } = -1;

	/// <summary>A slider's, stepper's or progress bar's range and value.</summary>
	public MgSemanticRange? Range { get; init; }

	/// <summary>Where <see cref="Range"/>'s value sits between its bounds, 0 to 1 (null without a range).</summary>
	public double? RangeFraction => Range is { } r && r.Maximum > r.Minimum ? Math.Clamp((r.Current - r.Minimum) / (r.Maximum - r.Minimum), 0, 1) : null;

	/// <summary>An editable field's selection or caret.</summary>
	public MgTextSelection? TextSelection { get; init; }

	/// <summary>For a scroll container: which way it can scroll now.</summary>
	public MgSemanticScroll Scroll { get; init; }

	public bool IsEditable { get; init; }
	public bool IsPassword { get; init; }
	public bool IsFocusable { get; init; }

	/// <summary>The node has the scene's keyboard focus.</summary>
	public bool IsFocused { get; init; }

	/// <summary>What a bridge can ask of the item (<see cref="MgAccessibility.Perform"/>, <see cref="MgAccessibility.SetText"/>).</summary>
	public MgSemanticCapabilities Capabilities { get; init; }

	/// <summary>The view's AutomationId (UI tests find items by it).</summary>
	public string? AutomationId { get; init; }

	/// <summary>Text fields: an editor (several lines) rather than an entry.</summary>
	public bool IsMultiline { get; init; }

	public bool IsReadOnly { get; init; }

	/// <summary>Text fields: the length of the text (also for passwords, whose <see cref="Value"/> is hidden).</summary>
	public int TextLength { get; init; }

	/// <summary>
	/// Scrolled out of view inside a scroll view (only read with <see cref="MgSemanticsOptions.IncludeOffscreen"/>):
	/// <see cref="Bounds"/> are its whole bounds, outside the viewport; <see cref="MgSemanticAction.ShowOnScreen"/>
	/// scrolls it in.
	/// </summary>
	public bool IsOffscreen { get; init; }

	/// <summary>For a <see cref="MgSemanticRole.List"/> or <see cref="MgSemanticRole.Grid"/>: the size of the whole data set (not just what is realized).</summary>
	public MgSemanticCollection? Collection { get; init; }

	/// <summary>Position in a set: a list item's index among all items, a radio button's or tab's place in its group.</summary>
	public MgSemanticCollectionItem? CollectionItem { get; init; }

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
	public MgLiveSetting LiveSetting { get; init; }

	/// <summary>Extra named actions (SwipeView items, context menu entries): <see cref="MgAccessibility.PerformCustomAction"/>.</summary>
	public IReadOnlyList<MgSemanticCustomAction> CustomActions { get; init; } = [];

	/// <summary>The landmark the node marks, for landmark navigation.</summary>
	public MgLandmark Landmark { get; init; }

	/// <summary>BCP-47 language of the node's text when it differs from the app's (null: the app's culture).</summary>
	public string? Language { get; init; }

	/// <summary>The node's text runs right to left (FlowDirection, resolved up the tree).</summary>
	public bool IsRightToLeft { get; init; }

	/// <summary>Id of the node whose text names this one (AutomationProperties.LabeledBy), when it is in the tree.</summary>
	public string? LabeledById { get; init; }
}

/// <summary>A part of a drawn view that reads as an item of its own (see <see cref="MgView.AddVirtualSemantics"/>).</summary>
public readonly record struct MgVirtualSemantic(MgSemanticRole Role, string Label, Rect Bounds, bool? Selected)
{
	/// <summary>False for a disabled part (a greyed-out menu item).</summary>
	public bool Enabled { get; init; } = true;

	public bool? Checked { get; init; }

	/// <summary>Expanded / collapsed for a part that opens something (a menu bar title).</summary>
	public bool? Expanded { get; init; }

	/// <summary>Position in its set (a calendar day's row and column).</summary>
	public MgSemanticCollectionItem? CollectionItem { get; init; }

	public string? Value { get; init; }

	public string? Hint { get; init; }
}

/// <summary>What an item of the accessibility tree supports; host bridges expose the matching platform actions.</summary>
[Flags]
public enum MgSemanticCapabilities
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
	/// <summary>The item is inside a scroll view (<see cref="MgSemanticAction.ScrollForward"/> and friends).</summary>
	Scroll = 32,
	/// <summary>Its context menu (a secondary click at its center).</summary>
	ShowMenu = 64,
	/// <summary>It expands and collapses (<see cref="MgSemanticAction.Expand"/> / <see cref="MgSemanticAction.Collapse"/>).</summary>
	ExpandCollapse = 128,
	/// <summary>A dialog that can be dismissed (Escape, VoiceOver's scrub).</summary>
	Dismiss = 256,
	/// <summary>A list that can bring any item into view by index (<see cref="MgAccessibility.ScrollToIndex"/>).</summary>
	ScrollToIndex = 512,
}

/// <summary>An action a host bridge asks of an item by id (VoiceOver's press, increment, scroll, ...); see <see cref="MgAccessibility.Perform"/>.</summary>
public enum MgSemanticAction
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
public readonly record struct MgSemanticCollection(int ItemCount, int RowCount, int ColumnCount, MgSemanticSelectionMode SelectionMode = MgSemanticSelectionMode.None)
{
	/// <summary>Items nest (a tree, a grouped list).</summary>
	public bool IsHierarchical { get; init; }
}

/// <summary>How many items of a collection can be selected.</summary>
public enum MgSemanticSelectionMode
{
	None,
	Single,
	Multiple,
}

/// <summary>An item's place in its set: 0-based <see cref="Index"/> of <see cref="SetSize"/>; row and column in a grid (-1 when not in one).</summary>
public readonly record struct MgSemanticCollectionItem(int Index, int SetSize, int Row = -1, int Column = -1)
{
	public int RowSpan { get; init; } = 1;
	public int ColumnSpan { get; init; } = 1;

	/// <summary>1-based position, as aria-posinset and AT-SPI POS_IN_SET count.</summary>
	public int PositionInSet => Index + 1;
}

/// <summary>A named extra action of a node (a SwipeView item, a context menu entry).</summary>
public readonly record struct MgSemanticCustomAction(int Id, string Label);

/// <summary>Implemented by drawn text views so bridges can read and navigate their text (VoiceOver's cursor, UIA text ranges, TalkBack granularity).</summary>
public interface IMgSemanticText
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
	(int Start, int End) GetBoundary(int offset, MgTextGranularity unit) => MgTextNavigation.Boundary(this, offset, unit);

	/// <summary>One rectangle per line a range covers, in window coordinates (UIA GetBoundingRectangles, AT-SPI range extents).</summary>
	Rect[] GetRangeRects(int start, int length) => GetSemanticRangeBounds(start, length) is { } r ? [r] : [];

	/// <summary>The character offset nearest a point in window coordinates; -1 when the view isn't laid out.</summary>
	int GetOffsetAtPoint(Point windowPoint) => -1;

	/// <summary>The part of the text in view (a single-line field scrolled sideways shows only part of it).</summary>
	(int Start, int Length) VisibleRange => (0, SemanticTextValue.Length);
}

/// <summary>A unit of text for reading and caret movement.</summary>
public enum MgTextGranularity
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
public readonly record struct MgSemanticRange(double Minimum, double Maximum, double Current, double Step = 0);

/// <summary>A text selection; a caret when <see cref="Length"/> is 0.</summary>
public readonly record struct MgTextSelection(int Start, int Length);

/// <summary>What a scroll container can do now.</summary>
[Flags]
public enum MgSemanticScroll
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

/// <summary>How a window's tree is read (see <see cref="MgAccessibility.Collect(MgRoot, MgSemanticsOptions)"/>).</summary>
/// <param name="IncludeScrollContainers">Scroll views are nodes too (role ScrollView, usually unlabeled) and parent what they hold.</param>
/// <param name="IncludeOffscreen">Content of scroll views scrolled out of view is read too (<see cref="MgSemanticNode.IsOffscreen"/>).</param>
/// <param name="Delay">How long after frames settle the monitor diffs the tree (default 150 ms).</param>
public sealed record MgSemanticsOptions(bool IncludeScrollContainers = true, bool IncludeOffscreen = true, TimeSpan? Delay = null)
{
	/// <summary>What the Apple bridges use: offscreen items, no scroll containers.</summary>
	public static MgSemanticsOptions Flat { get; } = new(IncludeScrollContainers: false, IncludeOffscreen: true);
}

/// <summary>
/// Reads a window's scene as an accessibility tree for a host bridge (ARIA in the browser, TalkBack, NSAccessibility,
/// UIAccessibility, UIA, AT-SPI): what assistive technology can reach right now (the top modal or overlay when one is up),
/// in drawing order, skipping what's hidden, clipped away, excluded or decorative. <see cref="MgSemanticActions"/> acts
/// on its nodes; bridges that keep ids act with <see cref="Perform"/>, <see cref="SetText"/> and <see cref="SetSelection"/>,
/// and follow changes with <see cref="MgSemanticsMonitor"/>.
/// </summary>
public static class MgAccessibility
{
	public static IReadOnlyList<MgSemanticNode> Collect(MgRoot root) => Collect(root, includeScrollContainers: false);

	/// <summary>
	/// Reads the tree. With <paramref name="includeScrollContainers"/>, scroll views are nodes too (role
	/// <see cref="MgSemanticRole.ScrollView"/>, usually unlabeled) and parent what they contain, for bridges that
	/// scroll a container (TalkBack's scroll actions). With <paramref name="includeOffscreen"/>, the content of scroll
	/// views that is scrolled out of view is read too, marked <see cref="MgSemanticNode.IsOffscreen"/> with its full
	/// bounds, so a screen reader can move to it and bring it into view (<see cref="MgSemanticAction.ShowOnScreen"/>).
	/// </summary>
	public static IReadOnlyList<MgSemanticNode> Collect(MgRoot root, bool includeScrollContainers, bool includeOffscreen = false)
		=> Collect(root, new MgSemanticsOptions(includeScrollContainers, includeOffscreen));

	/// <summary>Reads the tree as <paramref name="options"/> say.</summary>
	public static IReadOnlyList<MgSemanticNode> Collect(MgRoot root, MgSemanticsOptions options)
	{
		root.UpdateLayout();
		var nodes = new List<MgSemanticNode>();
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

	static bool Readable(MgView view) => view.IsVisible && view.Opacity > 0 && !view.Semantics.IsExcluded;

	static void Visit(MgView view, VisitArea area, List<MgSemanticNode> nodes, string? parentId)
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
		if (merges && interactive && role == MgSemanticRole.Button)
			role = MgSemanticRole.Group;
		var scroll = area.ScrollContainers ? view.SemanticScroll : MgSemanticScroll.None;
		if (role is null && scroll.HasFlag(MgSemanticScroll.Container))
			role = MgSemanticRole.ScrollView;
		var placed = role is not null ? Place(bounds, area) : null;
		var merged = merges && !interactive ? MergedText(view) : null;
		var node = role is { } r && placed is { } p ? Node(view, r, p.Bounds, area.InScroll, merged, merges && !interactive) : null;
		if (node is not null)
		{
			node = node with { ParentId = parentId, Scroll = scroll, IsOffscreen = placed!.Value.Offscreen };
			nodes.Add(node);
		}
		var ownerId = node?.Id ?? parentId;

		var virtuals = new List<MgVirtualSemantic>();
		view.AddVirtualSemantics(virtuals);
		var scrollCapability = area.InScroll ? MgSemanticCapabilities.Scroll : MgSemanticCapabilities.None;
		nodes.AddRange(virtuals
			.Select((v, i) => (v, i, placed: Place(v.Bounds, area)))
			.Where(x => x.placed is not null && x.v.Label.Length > 0)
			.Select(x => new MgSemanticNode($"{view.SemanticId}.{x.i}", x.v.Role, x.v.Label, x.v.Hint, x.v.Value, x.v.Checked, x.v.Selected, 0, view.IsEffectivelyEnabled && x.v.Enabled, null, x.placed!.Value.Bounds)
			{
				Source = view,
				ParentId = ownerId,
				VirtualIndex = x.i,
				Capabilities = (VirtualActivates(x.v.Role) ? MgSemanticCapabilities.Activate : MgSemanticCapabilities.None)
					| (x.v.Expanded is not null ? MgSemanticCapabilities.ExpandCollapse : MgSemanticCapabilities.None)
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
	public static bool IsContainer(MgSemanticRole role) => role is MgSemanticRole.Group or MgSemanticRole.List or MgSemanticRole.ScrollView
		or MgSemanticRole.MenuBar or MgSemanticRole.Grid or MgSemanticRole.Dialog or MgSemanticRole.Alert or MgSemanticRole.Menu
		or MgSemanticRole.TabList or MgSemanticRole.Toolbar or MgSemanticRole.RadioGroup;

	/// <summary>Containers that only structure the tree (no text of their own); flat bridges can leave them out.</summary>
	public static bool IsStructural(MgSemanticNode node) => node.Label.Length == 0 && node.CustomActions.Count == 0
		&& !node.Capabilities.HasFlag(MgSemanticCapabilities.Activate) && IsContainer(node.Role) && node.Role != MgSemanticRole.MenuBar;

	/// <summary>Where an item reads: on screen (its visible part), offscreen in a scroll view (its whole bounds), or not at all.</summary>
	static (Rect Bounds, bool Offscreen)? Place(Rect bounds, VisitArea area)
	{
		var visible = bounds.Intersect(area.Visible);
		if (HasArea(visible))
			return (visible, false);
		var reachable = bounds.Intersect(area.Clip);
		return HasArea(reachable) ? (reachable, true) : null;
	}

	static VisitArea ChildArea(MgView view, Rect bounds, Rect reachable, VisitArea area)
	{
		var scroll = view is Controls.MgScrollView;
		var inScroll = area.InScroll || scroll;
		if (!view.ClipsToBounds)
			return area with { InScroll = inScroll };
		var visible = bounds.Intersect(area.Visible);
		// A scroll view's content reaches beyond its viewport when offscreen items are read.
		var clip = scroll && area.IncludeOffscreen ? Unbounded : reachable;
		return area with { Clip = clip, Visible = visible, InScroll = inScroll };
	}

	static bool VirtualActivates(MgSemanticRole role)
		=> role is not (MgSemanticRole.Text or MgSemanticRole.Header or MgSemanticRole.Image) && !IsContainer(role);

	/// <summary>The role the view reads as, or null when it isn't a node of its own (its children may still be).</summary>
	static MgSemanticRole? EffectiveRole(MgView view, Rect window)
	{
		var semantics = view.Semantics;
		if (semantics.IsHidden)
			return null;
		var described = !string.IsNullOrEmpty(semantics.Description);
		if (semantics.HeadingLevel > 0)
			return MgSemanticRole.Header;
		if (semantics.RoleOverride is { } forced)
			return forced == MgSemanticRole.None ? null : forced;
		return semantics.Role switch
		{
			// Images without a description are decorative.
			MgSemanticRole.Image => described ? MgSemanticRole.Image : null,
			// A view whose only meaning is a tap gesture reads as a button (as Android does for a clickable ViewGroup),
			// unless it covers the window (a tap that dismisses the keyboard on a whole page).
			MgSemanticRole.None when IsTapOnly(view, window) => MgSemanticRole.Button,
			MgSemanticRole.None when view.SemanticMergesDescendants => MgSemanticRole.Group,
			MgSemanticRole.None when described => view.Children.Count > 0 ? MgSemanticRole.Group : MgSemanticRole.Image,
			MgSemanticRole.None when semantics.Landmark != MgLandmark.None => MgSemanticRole.Group,
			MgSemanticRole.None => null,
			var role => role,
		};
	}

	static bool IsTapOnly(MgView view, Rect window)
	{
		if (!view.Semantics.ActivatesOnTap)
			return false;
		var bounds = view.BoundsInRoot();
		return bounds.Width * bounds.Height < window.Width * window.Height * 0.8;
	}

	static bool MergesDescendants(MgView view)
		=> view.SemanticMergesDescendants || (view.Semantics.ActivatesOnTap && view.Semantics.Role == MgSemanticRole.None && view.Semantics.RoleOverride is null);

	/// <summary>Whether something inside the view is a control of its own (a button, a field, a tappable card).</summary>
	static bool HasInteractiveDescendant(MgView view)
		=> view.Children.Where(Readable).Any(c => IsInteractive(c) || HasInteractiveDescendant(c));

	static bool IsInteractive(MgView view)
	{
		if (view.Semantics.IsHidden)
			return false;
		if (view.IsFocusable || view.Semantics.ActivatesOnTap || view.Semantics.HasContextMenu)
			return true;
		var role = view.Semantics.RoleOverride ?? view.Semantics.Role;
		if (role is MgSemanticRole.Button or MgSemanticRole.TextField or MgSemanticRole.CheckBox or MgSemanticRole.Switch
			or MgSemanticRole.Slider or MgSemanticRole.Stepper or MgSemanticRole.RadioButton or MgSemanticRole.Link
			or MgSemanticRole.Tab or MgSemanticRole.ComboBox or MgSemanticRole.MenuItem)
			return true;
		var parts = new List<MgVirtualSemantic>();
		view.AddVirtualSemantics(parts);
		return parts.Any(p => VirtualActivates(p.Role));
	}

	/// <summary>The texts inside a merging view, in reading order, joined by ", ".</summary>
	static string MergedText(MgView view)
	{
		var texts = new List<string>();
		CollectTexts(view, texts);
		return string.Join(", ", texts);
	}

	static void CollectTexts(MgView view, List<string> texts)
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
				var own = !semantics.IsHidden && role is MgSemanticRole.Text or MgSemanticRole.Header ? child.SemanticText : null;
				if (!string.IsNullOrWhiteSpace(own))
					texts.Add(own.Trim());
				CollectTexts(child, texts);
			}
		}
	}

	static MgSemanticNode? Node(MgView view, MgSemanticRole role, Rect shown, bool inScroll, string? merged, bool mergedLeaf)
	{
		var semantics = view.Semantics;
		var labeledBy = semantics.LabeledBy?.Invoke();
		var label = FirstText(semantics.Description, labeledBy?.SemanticText, view.SemanticText, merged, role is MgSemanticRole.TextField or MgSemanticRole.ComboBox ? view.SemanticPlaceholder : null);
		var actions = CustomActions(view, mergedLeaf);
		var capabilities = CapabilitiesFor(view, role, inScroll);
		var droppable = role is MgSemanticRole.Text or MgSemanticRole.Header or MgSemanticRole.MenuBar
			|| (role == MgSemanticRole.Group && semantics.Landmark == MgLandmark.None);
		if (label.Length == 0 && droppable && actions.Count == 0 && !capabilities.HasFlag(MgSemanticCapabilities.Activate))
			return null;
		if (label.Length == 0 && role == MgSemanticRole.Button && MgAccessibilityDebug.Enabled)
			MgAccessibilityDebug.Log($"unlabeled button: {view} (give it SemanticProperties.Description)");
		var root = view.Root;
		var textBox = view as Controls.MgTextBoxView;
		var expanded = semantics.Expanded ?? view.SemanticExpanded;
		return new MgSemanticNode(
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
			Capabilities = capabilities | (expanded is not null ? MgSemanticCapabilities.ExpandCollapse : MgSemanticCapabilities.None),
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
			IsModal = role is MgSemanticRole.Dialog or MgSemanticRole.Alert || view is MgOverlay { IsModal: true },
			LiveSetting = semantics.LiveSetting,
			CustomActions = actions.Select((a, i) => new MgSemanticCustomAction(i, a.Label)).ToArray(),
			Landmark = semantics.Landmark,
			IsRightToLeft = view.IsRightToLeft,
			LabeledById = labeledBy is { Root: not null } ? labeledBy.SemanticId.ToString(CultureInfo.InvariantCulture) : null,
		};
	}

	static MgSemanticCapabilities CapabilitiesFor(MgView view, MgSemanticRole role, bool inScroll)
	{
		var capabilities = role switch
		{
			MgSemanticRole.Button or MgSemanticRole.CheckBox or MgSemanticRole.Switch or MgSemanticRole.RadioButton
				or MgSemanticRole.Tab or MgSemanticRole.Link or MgSemanticRole.MenuItem or MgSemanticRole.TextField
				or MgSemanticRole.ComboBox => MgSemanticCapabilities.Activate,
			MgSemanticRole.Slider or MgSemanticRole.Stepper => MgSemanticCapabilities.Increment | MgSemanticCapabilities.Decrement,
			MgSemanticRole.Dialog or MgSemanticRole.Alert => MgSemanticCapabilities.Dismiss,
			_ => MgSemanticCapabilities.None,
		};
		if (view.Semantics.ActivatesOnTap || view.SemanticSelected is not null)
			capabilities |= MgSemanticCapabilities.Activate;
		if (view.IsFocusable && view.IsEffectivelyEnabled)
			capabilities |= MgSemanticCapabilities.Focus;
		if (view.AcceptsTextInput && view.SemanticTextSelection is not null && view is not Controls.MgTextBoxView { IsReadOnly: true })
			capabilities |= MgSemanticCapabilities.SetText;
		if (inScroll)
			capabilities |= MgSemanticCapabilities.Scroll;
		if (view.HasContextMenu)
			capabilities |= MgSemanticCapabilities.ShowMenu;
		if (view.SemanticCollection is not null && view is Controls.MgScrollView)
			capabilities |= MgSemanticCapabilities.ScrollToIndex;
		return capabilities;
	}

	/// <summary>
	/// The node's custom actions, in a stable order: the view's own (swipe items), its context menu's entries, then (for
	/// an item that merges what's inside it) those of its descendants. Their index is the action id.
	/// </summary>
	static List<(string Label, Func<bool> Invoke)> CustomActions(MgView view, bool includeDescendants)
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

	static void AddActionsOf(MgView view, List<(string Label, Func<bool> Invoke)> actions)
	{
		var own = new List<MgSemanticCustomAction>();
		view.AddSemanticCustomActions(own);
		actions.AddRange(own.Where(a => a.Label.Length > 0).Select(a => (a.Label, (Func<bool>)(() => view.OnSemanticCustomAction(a.Id)))));
		actions.AddRange(view.Semantics.ContextActions.Where(a => a.Label.Length > 0).Select(a => (a.Label, (Func<bool>)(() =>
		{
			a.Invoke();
			return true;
		}))));
	}

	static IEnumerable<MgView> Descendants(MgView view)
	{
		foreach (var child in view.Children)
		{
			yield return child;
			foreach (var descendant in Descendants(child))
				yield return descendant;
		}
	}

	/// <summary>Radio buttons, tabs and menu entries without a set position get their place among their siblings.</summary>
	static void AssignSetPositions(List<MgSemanticNode> nodes)
	{
		var groups = nodes
			.Select((n, i) => (Node: n, Index: i))
			.Where(x => x.Node.CollectionItem is null && x.Node.Role is MgSemanticRole.RadioButton or MgSemanticRole.Tab or MgSemanticRole.MenuItem)
			.GroupBy(x => (x.Node.ParentId, x.Node.Role, Owner: x.Node.VirtualIndex >= 0 ? x.Node.Source : null))
			.ToList();
		foreach (var group in groups)
		{
			var members = group.ToList();
			for (var i = 0; i < members.Count; i++)
				nodes[members[i].Index] = members[i].Node with { CollectionItem = new MgSemanticCollectionItem(i, members.Count) };
		}
	}

	static string FirstText(params string?[] candidates)
		=> candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? "";

	/// <summary>The window's tree as normalized JSON (see <see cref="MgAccessibilityDump"/>): what tests compare with the golden file.</summary>
	public static string DumpTree(MgRoot root, MgSemanticsOptions? options = null) => MgAccessibilityDump.DumpTree(root, options);

	// ── Acting on items (host bridges) ──────────────────────────────────────

	/// <summary>The id of the item holding keyboard focus, or null.</summary>
	public static string? FocusedId(MgRoot root)
		=> root.FocusedView is { } focused ? IdOf(focused) : null;

	/// <summary>The id a view's node has (or would have) in the tree.</summary>
	public static string IdOf(MgView view) => view.SemanticId.ToString(CultureInfo.InvariantCulture);

	/// <summary>
	/// Does <paramref name="action"/> on the item <paramref name="id"/> (from <see cref="Collect(MgRoot)"/>). Activation
	/// taps the item's center, as a finger would, so every control reacts as it does to touch. False when the item is gone
	/// or doesn't support it.
	/// </summary>
	public static bool Perform(MgRoot root, string id, MgSemanticAction action)
	{
		var (view, part) = Find(root, id);
		if (view is null)
			return false;
		if (action == MgSemanticAction.Dismiss)
			return root.DismissTopLayer();
		if (!view.IsEffectivelyEnabled)
			return false;
		if (part >= 0)
			return action switch
			{
				MgSemanticAction.Activate => ActivatePart(root, view, part),
				MgSemanticAction.Expand => PartExpanded(view, part) != true && ActivatePart(root, view, part),
				MgSemanticAction.Collapse => PartExpanded(view, part) == true && ActivatePart(root, view, part),
				MgSemanticAction.ShowOnScreen => ShowOnScreen(view),
				_ => false,
			};
		// Acting on an item scrolled out of view brings it into view first, as a native list would.
		if (action is not (MgSemanticAction.ShowOnScreen or >= MgSemanticAction.ScrollForward and <= MgSemanticAction.ScrollRight) && !HasArea(Visible(root, view, view.BoundsInRoot())))
			ShowOnScreen(view);
		if (action is MgSemanticAction.Expand or MgSemanticAction.Collapse)
		{
			var expanded = view.Semantics.Expanded ?? view.SemanticExpanded;
			if (expanded is null || expanded == (action == MgSemanticAction.Expand))
				return false;
			action = MgSemanticAction.Activate;
		}
		if (view.OnSemanticAction(action))
			return true;
		if (action == MgSemanticAction.Activate && view.Semantics.Tap is { } tap)
			return tap();
		return action switch
		{
			MgSemanticAction.Activate => Tap(root, Center(root, view)),
			MgSemanticAction.Focus => FocusView(root, view),
			MgSemanticAction.Increment => Adjust(view, 1),
			MgSemanticAction.Decrement => Adjust(view, -1),
			MgSemanticAction.ShowMenu => SecondaryClick(root, Center(root, view)),
			MgSemanticAction.ShowOnScreen => ShowOnScreen(view),
			_ => Scroll(view, action),
		};
	}

	/// <summary>Runs the custom action <paramref name="actionId"/> (from <see cref="MgSemanticNode.CustomActions"/>) of item <paramref name="id"/>.</summary>
	public static bool PerformCustomAction(MgRoot root, string id, int actionId)
	{
		var (view, part) = Find(root, id);
		if (view is null || part >= 0 || !view.IsEffectivelyEnabled)
			return false;
		var actions = CustomActions(view, MergesDescendants(view) && !HasInteractiveDescendant(view));
		return actionId >= 0 && actionId < actions.Count && actions[actionId].Invoke();
	}

	/// <summary>Brings the item at data index <paramref name="index"/> of list <paramref name="id"/> into view (realizing it).</summary>
	public static bool ScrollToIndex(MgRoot root, string id, int index)
		=> Find(root, id) is ({ } view, < 0) && view.SemanticScrollToIndex(index);

	/// <summary>Replaces a text field's text (VoiceOver editing, UI tests typing into the element).</summary>
	public static bool SetText(MgRoot root, string id, string text)
		=> Find(root, id) is ({ IsEffectivelyEnabled: true } view, < 0) && view.SemanticSetText(text);

	/// <summary>Moves a text field's selection (a caret when <paramref name="length"/> is 0).</summary>
	public static bool SetSelection(MgRoot root, string id, int start, int length)
		=> Find(root, id) is ({ } view, < 0) && view.SemanticSetTextSelection(start, length);

	/// <summary>The page position of the nearest scroll view around the item (for "page 2 of 5" after a scroll), or null.</summary>
	public static (int Page, int Pages)? ScrollPosition(MgRoot root, string id)
		=> Find(root, id).View is { } view && Ancestors(view).OfType<Controls.MgScrollView>().FirstOrDefault() is { } scroll ? scroll.PagePosition : null;

	/// <summary>A text view's text services (boundaries, range bounds, lines) for a field or a label, or null for any other item.</summary>
	public static IMgSemanticText? Text(MgRoot root, string id)
		=> Find(root, id) is ({ } view, < 0) ? view.SemanticTextContent : null;

	/// <summary>The view behind an item, for bridges that need more than the tree says (null when it's gone).</summary>
	public static MgView? ViewOf(MgRoot root, string id) => Find(root, id).View;

	static (MgView? View, int Part) Find(MgRoot root, string id)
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

	static MgView? FindView(MgView view, int semanticId)
	{
		if (view.HasSemanticId(semanticId))
			return view;
		return view.Children.Select(c => FindView(c, semanticId)).FirstOrDefault(v => v is not null);
	}

	static bool? PartExpanded(MgView view, int part)
	{
		var parts = new List<MgVirtualSemantic>();
		view.AddVirtualSemantics(parts);
		return part < parts.Count ? parts[part].Expanded : null;
	}

	static bool ActivatePart(MgRoot root, MgView view, int part)
	{
		var parts = new List<MgVirtualSemantic>();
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
	static Point Center(MgRoot root, MgView view)
	{
		var visible = Visible(root, view, view.BoundsInRoot());
		return HasArea(visible) ? visible.Center : view.BoundsInRoot().Center;
	}

	/// <summary>The part of <paramref name="rect"/> (window coordinates) inside the window and every clipping ancestor of <paramref name="view"/>.</summary>
	static Rect Visible(MgRoot root, MgView view, Rect rect)
		=> Ancestors(view).Where(a => a.ClipsToBounds).Aggregate(rect.Intersect(root.Bounds), (r, a) => r.Intersect(a.BoundsInRoot()));

	static bool Tap(MgRoot root, Point position)
	{
		root.ActivateAt(position);
		return true;
	}

	static bool SecondaryClick(MgRoot root, Point position)
	{
		const long pointer = -0x5E4C;
		root.OnPointerPressed(pointer, position, MgPointerDevice.Mouse, MgPointerButtons.Secondary, MgKeyModifiers.None);
		root.OnPointerReleased(pointer, position, MgPointerDevice.Mouse, MgPointerButtons.Secondary, MgKeyModifiers.None);
		return true;
	}

	static bool FocusView(MgRoot root, MgView view)
	{
		if (!view.IsFocusable)
			return false;
		root.Focus(view);
		return root.FocusedView == view;
	}

	/// <summary>A step of a ranged view (its range's step, else a twentieth), else the arrow keys it answers to.</summary>
	static bool Adjust(MgView view, int steps)
	{
		if (view.SemanticRange is { } range)
		{
			var step = range.Step > 0 ? range.Step : (range.Maximum - range.Minimum) / 20;
			var target = Math.Clamp(range.Current + steps * step, Math.Min(range.Minimum, range.Maximum), Math.Max(range.Minimum, range.Maximum));
			return !target.Equals(range.Current) && view.SemanticSetValue(target);
		}
		var key = steps > 0 ? "ArrowUp" : "ArrowDown";
		var e = new MgKeyEventArgs(key, MgKeyModifiers.None);
		view.RaiseKeyDown(e);
		view.RaiseKeyUp(new MgKeyEventArgs(key, MgKeyModifiers.None));
		return e.Handled;
	}

	/// <summary>A page of the nearest scroll view around the item that can move that way (vertical first; Left/Right only sideways ones).</summary>
	static bool Scroll(MgView view, MgSemanticAction action)
	{
		var sideways = action is MgSemanticAction.ScrollLeft or MgSemanticAction.ScrollRight;
		var forward = action is MgSemanticAction.ScrollForward or MgSemanticAction.ScrollRight;
		return Ancestors(view)
			.Where(a => a.SemanticScroll.HasFlag(MgSemanticScroll.Container) && (!sideways || a.SemanticScroll.HasFlag(MgSemanticScroll.Horizontal)))
			.Any(a => a.SemanticScrollPage(forward));
	}

	internal static bool ShowOnScreen(MgView view)
	{
		var scrolls = Ancestors(view).OfType<Controls.MgScrollView>().ToList();
		foreach (var scroll in scrolls)
			scroll.RevealRootRect(view.BoundsInRoot(), 8);
		return scrolls.Count > 0;
	}

	static IEnumerable<MgView> Ancestors(MgView view)
	{
		for (var v = view.Parent; v is not null; v = v.Parent)
			yield return v;
	}
}

/// <summary>MG_A11Y_DEBUG=1: logs the tree's heuristic decisions (unlabeled buttons, tap-only views) to stderr.</summary>
internal static class MgAccessibilityDebug
{
	public static readonly bool Enabled = Environment.GetEnvironmentVariable("MG_A11Y_DEBUG") is { Length: > 0 } v && v != "0";

	public static void Log(string message) => Console.Error.WriteLine($"[mg-a11y] {message}");
}
