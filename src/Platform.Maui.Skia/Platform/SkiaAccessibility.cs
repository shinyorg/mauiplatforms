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
	// Optional extras for bridges with richer models (Android's node provider, Apple's); the web mirror reads few of them.

	/// <summary>The drawn view the node reads (for a virtual part, the view that owns it); actions go to it.</summary>
	internal SkiaView? Source { get; init; }

	/// <summary>Id of the nearest emitted ancestor node (a group, list or scroll container), or null at the top.</summary>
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
	/// Scrolled out of view inside a scroll view (only read with <c>includeOffscreen</c>): <see cref="Bounds"/> are its
	/// whole bounds, outside the viewport; <see cref="SkiaSemanticAction.ShowOnScreen"/> scrolls it in.
	/// </summary>
	public bool IsOffscreen { get; init; }
}

/// <summary>A part of a drawn view that reads as an item of its own (see <see cref="SkiaView.AddVirtualSemantics"/>).</summary>
public readonly record struct SkiaVirtualSemantic(SkiaSemanticRole Role, string Label, Rect Bounds, bool? Selected)
{
	/// <summary>False for a disabled part (a greyed-out menu item).</summary>
	public bool Enabled { get; init; } = true;
}

/// <summary>What an item of the accessibility tree supports; host bridges expose the matching platform actions.</summary>
[Flags]
public enum SkiaSemanticCapabilities
{
	None = 0,
	/// <summary>Click / double tap: a tap at the item's center.</summary>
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
}

/// <summary>Implemented by drawn text editors so bridges can map text ranges to the screen (VoiceOver's cursor, reading by line).</summary>
public interface ISkiaSemanticText
{
	/// <summary>The bounding box of a range of the text, in window coordinates (null when it isn't laid out).</summary>
	Rect? GetSemanticRangeBounds(int start, int length);

	/// <summary>The line holding character <paramref name="index"/> (0 for a single-line field).</summary>
	int GetSemanticLine(int index);

	/// <summary>The characters of line <paramref name="line"/>.</summary>
	(int Start, int Length) GetSemanticLineRange(int line);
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

/// <summary>
/// Reads a window's scene as an accessibility tree for a host bridge (ARIA in the browser, TalkBack, NSAccessibility,
/// UIAccessibility): what assistive technology can reach right now (the top modal or overlay when one is up), in
/// drawing order, skipping what's hidden, clipped away, excluded or decorative. <see cref="SkiaSemanticActions"/>
/// acts on its nodes; bridges that keep ids act with <see cref="Perform"/>, <see cref="SetText"/> and
/// <see cref="SetSelection"/>, and follow changes with <see cref="SkiaSemanticsMonitor"/>.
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
	{
		var nodes = new List<SkiaSemanticNode>();
		foreach (var layer in root.SemanticLayers())
			Visit(layer, new VisitArea(root.Bounds, root.Bounds, false, includeOffscreen, includeScrollContainers), nodes, null);
		return nodes;
	}

	/// <param name="Clip">What an item must reach into to be read at all.</param>
	/// <param name="Visible">What is on screen (smaller than <paramref name="Clip"/> inside scroll views when offscreen items are read).</param>
	readonly record struct VisitArea(Rect Clip, Rect Visible, bool InScroll, bool IncludeOffscreen, bool ScrollContainers);

	static readonly Rect Unbounded = new(-1e7, -1e7, 2e7, 2e7);

	static bool HasArea(Rect r) => r.Width > 0 && r.Height > 0;

	static void Visit(SkiaView view, VisitArea area, List<SkiaSemanticNode> nodes, string? parentId)
	{
		if (!view.IsVisible || view.Opacity <= 0 || view.Semantics.IsExcluded)
			return;
		var bounds = view.BoundsInRoot();
		var reachable = bounds.Intersect(area.Clip);
		if (view.ClipsToBounds && !HasArea(reachable))
			return;

		var role = EffectiveRole(view);
		var scroll = area.ScrollContainers ? view.SemanticScroll : SkiaSemanticScroll.None;
		if (role is null && scroll.HasFlag(SkiaSemanticScroll.Container))
			role = SkiaSemanticRole.ScrollView;
		var placed = role is not null ? Place(bounds, area) : null;
		var node = role is { } r && placed is { } p ? Node(view, r, p.Bounds, area.InScroll) : null;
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
			.Select(x => new SkiaSemanticNode($"{view.SemanticId}.{x.i}", x.v.Role, x.v.Label, null, null, null, x.v.Selected, 0, view.IsEffectivelyEnabled && x.v.Enabled, null, x.placed!.Value.Bounds)
			{
				Source = view,
				ParentId = ownerId,
				VirtualIndex = x.i,
				Capabilities = (VirtualActivates(x.v.Role) ? SkiaSemanticCapabilities.Activate : SkiaSemanticCapabilities.None) | scrollCapability,
				IsOffscreen = x.placed!.Value.Offscreen,
			}));

		// Controls read as one item: their insides (a button's label, a field's text) aren't separate.
		if (role is { } leaf && !IsContainer(leaf))
			return;
		var childParent = node is not null && IsContainer(node.Role) ? node.Id : parentId;
		var childArea = ChildArea(view, bounds, reachable, area);
		// A child that blocks what's beneath it (an open flyout's scrim) hides the siblings drawn before it.
		var children = view.Children.ToList();
		var firstReachable = children.FindLastIndex(c => c.IsVisible && c.SemanticBlocksBelow);
		foreach (var child in children.Skip(Math.Max(0, firstReachable)))
			Visit(child, childArea, nodes, childParent);
	}

	static bool IsContainer(SkiaSemanticRole role) => role is SkiaSemanticRole.Group or SkiaSemanticRole.List or SkiaSemanticRole.ScrollView or SkiaSemanticRole.MenuBar;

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
		=> role is not (SkiaSemanticRole.Text or SkiaSemanticRole.Header or SkiaSemanticRole.Image or SkiaSemanticRole.Group or SkiaSemanticRole.List or SkiaSemanticRole.MenuBar or SkiaSemanticRole.ScrollView);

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

	static SkiaSemanticNode? Node(SkiaView view, SkiaSemanticRole role, Rect shown, bool inScroll)
	{
		var semantics = view.Semantics;
		var labeledBy = semantics.LabeledBy?.Invoke();
		var label = FirstText(semantics.Description, labeledBy?.SemanticText, view.SemanticText, role == SkiaSemanticRole.TextField ? view.SemanticPlaceholder : null);
		if (label.Length == 0 && role is SkiaSemanticRole.Text or SkiaSemanticRole.Header or SkiaSemanticRole.Group or SkiaSemanticRole.MenuBar)
			return null;
		var root = view.Root;
		var textBox = view as Controls.SkiaTextBoxView;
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
			Capabilities = CapabilitiesFor(view, role, inScroll),
			AutomationId = view.AutomationId,
			IsMultiline = textBox?.IsMultiline ?? false,
			IsReadOnly = textBox?.IsReadOnly ?? false,
			TextLength = textBox?.Text.Length ?? 0,
		};
	}

	static SkiaSemanticCapabilities CapabilitiesFor(SkiaView view, SkiaSemanticRole role, bool inScroll)
	{
		var capabilities = role switch
		{
			SkiaSemanticRole.Button or SkiaSemanticRole.CheckBox or SkiaSemanticRole.Switch or SkiaSemanticRole.RadioButton
				or SkiaSemanticRole.Tab or SkiaSemanticRole.Link or SkiaSemanticRole.MenuItem or SkiaSemanticRole.TextField => SkiaSemanticCapabilities.Activate,
			SkiaSemanticRole.Slider or SkiaSemanticRole.Stepper => SkiaSemanticCapabilities.Increment | SkiaSemanticCapabilities.Decrement,
			_ => SkiaSemanticCapabilities.None,
		};
		if (view.IsFocusable && view.IsEffectivelyEnabled)
			capabilities |= SkiaSemanticCapabilities.Focus;
		if (view.AcceptsTextInput && view.SemanticTextSelection is not null && view is not Controls.SkiaTextBoxView { IsReadOnly: true })
			capabilities |= SkiaSemanticCapabilities.SetText;
		if (inScroll)
			capabilities |= SkiaSemanticCapabilities.Scroll;
		if (view.HasContextMenu)
			capabilities |= SkiaSemanticCapabilities.ShowMenu;
		return capabilities;
	}

	static string FirstText(params string?[] candidates)
		=> candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? "";

	// ── Acting on items (host bridges) ──────────────────────────────────────

	/// <summary>The id of the item holding keyboard focus, or null.</summary>
	public static string? FocusedId(SkiaRoot root)
		=> root.FocusedView is { } focused ? focused.SemanticId.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

	/// <summary>
	/// Does <paramref name="action"/> on the item <paramref name="id"/> (from <see cref="Collect"/>). Activation taps
	/// the item's center, as a finger would, so every control reacts as it does to touch. False when the item is gone
	/// or doesn't support it.
	/// </summary>
	public static bool Perform(SkiaRoot root, string id, SkiaSemanticAction action)
	{
		var (view, part) = Find(root, id);
		if (view is null || !view.IsEffectivelyEnabled)
			return false;
		if (part >= 0)
			return action switch
			{
				SkiaSemanticAction.Activate => ActivatePart(root, view, part),
				SkiaSemanticAction.ShowOnScreen => ShowOnScreen(view),
				_ => false,
			};
		// Acting on an item scrolled out of view brings it into view first, as a native list would.
		if (action is not (SkiaSemanticAction.ShowOnScreen or >= SkiaSemanticAction.ScrollForward and <= SkiaSemanticAction.ScrollRight) && !HasArea(Visible(root, view, view.BoundsInRoot())))
			ShowOnScreen(view);
		if (view.OnSemanticAction(action))
			return true;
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

	/// <summary>Replaces a text field's text (VoiceOver editing, UI tests typing into the element).</summary>
	public static bool SetText(SkiaRoot root, string id, string text)
		=> Find(root, id) is ({ IsEffectivelyEnabled: true } view, < 0) && view.SemanticSetText(text);

	/// <summary>Moves a text field's selection (a caret when <paramref name="length"/> is 0).</summary>
	public static bool SetSelection(SkiaRoot root, string id, int start, int length)
		=> Find(root, id) is ({ } view, < 0) && view.SemanticSetTextSelection(start, length);

	/// <summary>The page position of the nearest scroll view around the item (for "page 2 of 5" after a scroll), or null.</summary>
	public static (int Page, int Pages)? ScrollPosition(SkiaRoot root, string id)
		=> Find(root, id).View is { } view && Ancestors(view).OfType<Controls.SkiaScrollView>().FirstOrDefault() is { } scroll ? scroll.PagePosition : null;

	/// <summary>A text field's editing services (range bounds, lines), or null for any other item.</summary>
	public static ISkiaSemanticText? Text(SkiaRoot root, string id)
		=> Find(root, id).View as ISkiaSemanticText;

	/// <summary>The view behind an item, for bridges that need more than the tree says (null when it's gone).</summary>
	public static SkiaView? ViewOf(SkiaRoot root, string id) => Find(root, id).View;

	static (SkiaView? View, int Part) Find(SkiaRoot root, string id)
	{
		var dot = id.IndexOf('.');
		var viewPart = dot < 0 ? id : id[..dot];
		var part = -1;
		if (dot >= 0 && !int.TryParse(id.AsSpan(dot + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out part))
			return (null, -1);
		if (!int.TryParse(viewPart, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var semanticId))
			return (null, -1);
		return (FindView(root, semanticId), part);
	}

	static SkiaView? FindView(SkiaView view, int semanticId)
	{
		if (view.HasSemanticId(semanticId))
			return view;
		return view.Children.Select(c => FindView(c, semanticId)).FirstOrDefault(v => v is not null);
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

	static bool ShowOnScreen(SkiaView view)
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

/// <summary>A change of a window's accessibility tree, as <see cref="SkiaSemanticsMonitor"/> reports it.</summary>
public sealed class SkiaSemanticChanges
{
	/// <summary>Items came, went, were reordered or changed role: bridges post their "layout changed".</summary>
	public bool StructureChanged { get; init; }

	/// <summary>Only the items' bounds changed (a scroll, an animation): bridges that read frames live need not announce it.</summary>
	public bool BoundsChanged { get; init; }

	/// <summary>Items whose value, label, checked or selected state changed.</summary>
	public IReadOnlyList<SkiaSemanticNode> ValueChanged { get; init; } = [];

	/// <summary>Text fields whose selection or caret moved.</summary>
	public IReadOnlyList<SkiaSemanticNode> SelectionChanged { get; init; } = [];

	/// <summary>The item holding keyboard focus changed (<see cref="Focused"/>, null when nothing has it).</summary>
	public bool FocusChanged { get; init; }

	public SkiaSemanticNode? Focused { get; init; }

	/// <summary>Ids that are no longer in the tree.</summary>
	public IReadOnlyList<string> Removed { get; init; } = [];

	/// <summary>The modal or overlay layer assistive technology is confined to changed (a dialog opened or closed): a new screen.</summary>
	public bool ScreenChanged { get; init; }
}

/// <summary>
/// Keeps a window's accessibility tree for a host bridge: <see cref="Nodes"/> is read again lazily after the scene
/// changed, and while <see cref="IsActive"/> (assistive technology is listening) the tree is diffed a moment after
/// frames settle and <see cref="Changed"/> reports what to announce. Shared by the native bridges (macOS, iOS,
/// Android, ...); call it on the UI thread.
/// </summary>
public sealed class SkiaSemanticsMonitor : IDisposable
{
	readonly SkiaRoot _root;
	readonly TimeSpan _delay;
	readonly bool _includeOffscreen;
	IReadOnlyList<SkiaSemanticNode> _nodes = [];
	Dictionary<string, SkiaSemanticNode> _byId = new();
	bool _dirty = true;
	bool _scheduled;
	bool _disposed;
	object? _layer;
	IReadOnlyList<SkiaSemanticNode> _reported = [];

	/// <param name="includeOffscreen">Also read scroll view content scrolled out of view (see <see cref="SkiaAccessibility.Collect(SkiaRoot, bool, bool)"/>).</param>
	public SkiaSemanticsMonitor(SkiaRoot root, TimeSpan? delay = null, bool includeOffscreen = false)
	{
		_root = root;
		_includeOffscreen = includeOffscreen;
		_delay = delay ?? TimeSpan.FromMilliseconds(150);
		root.FrameRendered += OnSceneChanged;
		root.LayoutUpdated += OnSceneChanged;
	}

	public SkiaRoot Root => _root;

	/// <summary>Report changes (assistive technology has asked for the tree). Reading <see cref="Nodes"/> doesn't need it.</summary>
	public bool IsActive { get; set; }

	/// <summary>Raised on the UI thread a moment after the tree changed, while <see cref="IsActive"/>.</summary>
	public event EventHandler<SkiaSemanticChanges>? Changed;

	/// <summary>The tree as it is now (read again when the scene changed since).</summary>
	public IReadOnlyList<SkiaSemanticNode> Nodes
	{
		get
		{
			Refresh();
			return _nodes;
		}
	}

	/// <summary>The item with this id in <see cref="Nodes"/>, or null.</summary>
	public SkiaSemanticNode? this[string id]
	{
		get
		{
			Refresh();
			return _byId.GetValueOrDefault(id);
		}
	}

	/// <summary>Marks the tree stale (a bridge did something the scene may not draw at once).</summary>
	public void Invalidate() => OnSceneChanged(null, EventArgs.Empty);

	void Refresh()
	{
		if (!_dirty)
			return;
		_dirty = false;
		_nodes = SkiaAccessibility.Collect(_root, includeScrollContainers: false, _includeOffscreen);
		var byId = new Dictionary<string, SkiaSemanticNode>(_nodes.Count);
		foreach (var node in _nodes)
			byId[node.Id] = node;
		_byId = byId;
	}

	void OnSceneChanged(object? sender, EventArgs e)
	{
		_dirty = true;
		if (!IsActive || _scheduled || _disposed)
			return;
		var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread();
		if (dispatcher is null)
			return;
		_scheduled = true;
		dispatcher.DispatchDelayed(_delay, Report);
	}

	void Report()
	{
		_scheduled = false;
		if (_disposed)
			return;
		try
		{
			var previous = _reported;
			var current = Nodes;
			var layer = _root.SemanticLayerKey;
			var screenChanged = _layer is not null && !ReferenceEquals(layer, _layer);
			_layer = layer;
			_reported = current;
			var changes = Diff(previous, current, screenChanged);
			if (changes is not null)
				Changed?.Invoke(this, changes);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("accessibility update", ex);
		}
	}

	static SkiaSemanticChanges? Diff(IReadOnlyList<SkiaSemanticNode> previous, IReadOnlyList<SkiaSemanticNode> current, bool screenChanged)
	{
		var old = previous.ToDictionary(n => n.Id);
		var structure = previous.Count != current.Count
			|| previous.Zip(current).Any(p => p.First.Id != p.Second.Id || p.First.Role != p.Second.Role);
		var moved = !structure && previous.Zip(current).Any(p => !SameBounds(p.First.Bounds, p.Second.Bounds));
		var matched = current.Where(n => old.ContainsKey(n.Id)).Select(n => (Old: old[n.Id], New: n)).ToList();
		var values = matched
			.Where(p => p.Old.Value != p.New.Value || p.Old.Label != p.New.Label || p.Old.Checked != p.New.Checked || p.Old.Selected != p.New.Selected || p.Old.Enabled != p.New.Enabled)
			.Select(p => p.New)
			.ToList();
		var selections = matched
			.Where(p => p.New.TextSelection is not null && p.Old.TextSelection != p.New.TextSelection)
			.Select(p => p.New)
			.ToList();
		var oldFocus = previous.FirstOrDefault(n => n.IsFocused)?.Id;
		var focused = current.FirstOrDefault(n => n.IsFocused);
		var focusChanged = oldFocus != focused?.Id;
		var ids = current.Select(n => n.Id).ToHashSet();
		var removed = previous.Where(n => !ids.Contains(n.Id)).Select(n => n.Id).ToList();
		if (!structure && !moved && values.Count == 0 && selections.Count == 0 && !focusChanged && !screenChanged)
			return null;
		return new SkiaSemanticChanges
		{
			StructureChanged = structure,
			BoundsChanged = moved,
			ValueChanged = values,
			SelectionChanged = selections,
			FocusChanged = focusChanged,
			Focused = focused,
			Removed = removed,
			ScreenChanged = screenChanged,
		};
	}

	static bool SameBounds(Rect a, Rect b)
		=> Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) < 0.5 && Math.Abs(a.Width - b.Width) < 0.5 && Math.Abs(a.Height - b.Height) < 0.5;

	public void Dispose()
	{
		_disposed = true;
		_root.FrameRendered -= OnSceneChanged;
		_root.LayoutUpdated -= OnSceneChanged;
	}
}
