using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>What changed about one node between two reads of the tree (several flags at once).</summary>
[Flags]
public enum ImpellerSemanticChangeKind
{
	None = 0,
	/// <summary>Label or hint.</summary>
	Name = 1,
	/// <summary>Value (a field's text, a picker's choice, a slider's text).</summary>
	Value = 2,
	/// <summary>Checked, selected, enabled, expanded, busy, read-only, required or invalid.</summary>
	State = 4,
	/// <summary>A range's value or bounds.</summary>
	Range = 8,
	/// <summary>A field's selection or caret.</summary>
	TextSelection = 16,
	Bounds = 32,
	/// <summary>A live region's label or value changed: speak it (polite or assertive, per <see cref="ImpellerSemanticNode.LiveSetting"/>).</summary>
	LiveRegion = 64,
	Role = 128,
	/// <summary>Collection size or the item's position in its set.</summary>
	Collection = 256,
	/// <summary>Capabilities or custom actions.</summary>
	Actions = 512,
	/// <summary>Moved in or out of view inside a scroll view.</summary>
	Offscreen = 1024,
}

/// <summary>One node's change: the node as it is now, what changed, and for a text field's edit, the edit.</summary>
public readonly record struct ImpellerSemanticNodeChange(ImpellerSemanticNode Node, ImpellerSemanticChangeKind Kind, ImpellerTextChange? Text = null);

/// <summary>An edit of a field's text: at <paramref name="Start"/>, <paramref name="Removed"/> characters became <paramref name="Added"/> ones (Android's text-changed event, UIA's TextChanged).</summary>
public readonly record struct ImpellerTextChange(int Start, int Removed, int Added, string Before);

/// <summary>The layer assistive technology is confined to changed: a dialog or modal page opened, or closed.</summary>
/// <param name="Opened">True when a layer opened over the previous one, false when one closed.</param>
/// <param name="RootId">The first node of the new layer (the dialog's node), null when it's empty.</param>
/// <param name="Title">The new layer's title (the dialog's or modal page's), for a pane title or an announcement.</param>
public sealed record ImpellerScreenChange(bool Opened, string? RootId, string? Title);

/// <summary>
/// A change of a window's accessibility tree, as <see cref="ImpellerSemanticsMonitor"/> reports it: node by node and property
/// by property, so a bridge maps each kind to one platform event and never compares trees itself.
/// </summary>
public sealed class ImpellerSemanticChanges
{
	/// <summary>Ids that came into the tree.</summary>
	public IReadOnlyList<string> Added { get; init; } = [];

	/// <summary>Ids that are no longer in the tree.</summary>
	public IReadOnlyList<string> Removed { get; init; } = [];

	/// <summary>Parents (null: the top) whose list of children changed: items came, went or were reordered.</summary>
	public IReadOnlyList<string?> ChildrenChanged { get; init; } = [];

	/// <summary>Nodes that are in both trees and changed, with what changed.</summary>
	public IReadOnlyList<ImpellerSemanticNodeChange> Nodes { get; init; } = [];

	/// <summary>The item holding keyboard focus changed (<see cref="FocusMovedTo"/>, null when nothing has it).</summary>
	public bool FocusMoved { get; init; }

	public ImpellerSemanticNode? FocusMovedTo { get; init; }

	/// <summary>A dialog or modal page opened or closed (null when the layer didn't change).</summary>
	public ImpellerScreenChange? Screen { get; init; }

	/// <summary>Nothing changed but bounds (a scroll, an animation).</summary>
	public bool BoundsOnly => Added.Count == 0 && Removed.Count == 0 && ChildrenChanged.Count == 0 && !FocusMoved && Screen is null
		&& Nodes.All(n => (n.Kind & ~(ImpellerSemanticChangeKind.Bounds | ImpellerSemanticChangeKind.Offscreen)) == 0);

	// ── The summary the first bridges used (derived from the above) ─────────

	/// <summary>Items came, went, were reordered or changed role: bridges post their "layout changed".</summary>
	public bool StructureChanged { get; init; }

	/// <summary>Only the items' bounds changed (a scroll, an animation): bridges that read frames live need not announce it.</summary>
	public bool BoundsChanged { get; init; }

	/// <summary>Items whose value, label, checked, selected, enabled or expanded state changed.</summary>
	public IReadOnlyList<ImpellerSemanticNode> ValueChanged { get; init; } = [];

	/// <summary>Text fields whose selection or caret moved.</summary>
	public IReadOnlyList<ImpellerSemanticNode> SelectionChanged { get; init; } = [];

	/// <summary>Same as <see cref="FocusMoved"/>.</summary>
	public bool FocusChanged => FocusMoved;

	/// <summary>Same as <see cref="FocusMovedTo"/>.</summary>
	public ImpellerSemanticNode? Focused => FocusMovedTo;

	/// <summary>Same as <see cref="Screen"/> not being null.</summary>
	public bool ScreenChanged => Screen is not null;

	/// <summary>The change of node <paramref name="id"/>, if it changed.</summary>
	public ImpellerSemanticNodeChange? Of(string id) => Nodes.Where(n => n.Node.Id == id).Select(n => (ImpellerSemanticNodeChange?)n).FirstOrDefault();
}

/// <summary>What the app asks of assistive technology through the bridge.</summary>
public enum ImpellerSemanticRequestKind
{
	/// <summary>Speak <see cref="ImpellerSemanticRequest.Text"/> (SemanticScreenReader.Announce).</summary>
	Announce,
	/// <summary>Move the screen reader's cursor to <see cref="ImpellerSemanticRequest.NodeId"/> (SetSemanticFocus).</summary>
	MoveAccessibilityFocus,
}

/// <summary>A request from the app to assistive technology, raised by <see cref="ImpellerSemanticsMonitor.Requested"/>.</summary>
public sealed class ImpellerSemanticRequest
{
	public required ImpellerSemanticRequestKind Kind { get; init; }

	/// <summary>For an announcement: what to say.</summary>
	public string? Text { get; init; }

	/// <summary>For an announcement: polite (queued) or assertive (interrupting).</summary>
	public ImpellerLiveSetting Politeness { get; init; } = ImpellerLiveSetting.Polite;

	/// <summary>For a focus move: the node (the view's, or its nearest ancestor's that is in the tree).</summary>
	public string? NodeId { get; init; }

	public ImpellerSemanticNode? Node { get; init; }

	/// <summary>Set by a bridge that carried the request out.</summary>
	public bool Handled { get; set; }
}

/// <summary>
/// Keeps a window's accessibility tree for a host bridge: <see cref="Nodes"/> is read again lazily after the scene
/// changed, and while <see cref="IsActive"/> (assistive technology is listening) the tree is diffed a moment after
/// frames settle and <see cref="Changed"/> reports, node by node, what changed. <see cref="Requested"/> carries the
/// app's announcements and focus requests. One per window, shared by every bridge; call it on the UI thread.
/// </summary>
public sealed class ImpellerSemanticsMonitor : IDisposable
{
	readonly ImpellerRoot _root;
	readonly ImpellerSemanticsOptions _options;
	readonly TimeSpan _delay;
	IReadOnlyList<ImpellerSemanticNode> _nodes = [];
	Dictionary<string, ImpellerSemanticNode> _byId = new();
	Dictionary<string, List<ImpellerSemanticNode>> _children = new();
	bool _dirty = true;
	bool _scheduled;
	bool _disposed;
	object? _layer;
	int _layerDepth;
	bool _reportedOnce;
	IReadOnlyList<ImpellerSemanticNode> _reported = [];

	public ImpellerSemanticsMonitor(ImpellerRoot root, ImpellerSemanticsOptions options)
	{
		_root = root;
		_options = options;
		_delay = options.Delay ?? TimeSpan.FromMilliseconds(150);
		root.FrameRendered += OnSceneChanged;
		root.LayoutUpdated += OnSceneChanged;
		root.SemanticRequested += OnRequested;
	}

	/// <param name="includeOffscreen">Also read scroll view content scrolled out of view (see <see cref="ImpellerSemanticsOptions.IncludeOffscreen"/>).</param>
	public ImpellerSemanticsMonitor(ImpellerRoot root, TimeSpan? delay = null, bool includeOffscreen = false)
		: this(root, new ImpellerSemanticsOptions(IncludeScrollContainers: false, includeOffscreen, delay))
	{
	}

	public ImpellerRoot Root => _root;

	public ImpellerSemanticsOptions Options => _options;

	/// <summary>Report changes (assistive technology has asked for the tree). Reading <see cref="Nodes"/> doesn't need it.</summary>
	public bool IsActive { get; set; }

	/// <summary>Raised on the UI thread a moment after the tree changed, while <see cref="IsActive"/>.</summary>
	public event EventHandler<ImpellerSemanticChanges>? Changed;

	/// <summary>
	/// The app asked assistive technology for something (an announcement, a focus move), whether or not
	/// <see cref="IsActive"/>. Set <see cref="ImpellerSemanticRequest.Handled"/> when the bridge did it; an unhandled
	/// announcement falls back to the host's Essentials implementation.
	/// </summary>
	public event EventHandler<ImpellerSemanticRequest>? Requested;

	/// <summary>The tree as it is now (read again when the scene changed since): an immutable snapshot, in reading order.</summary>
	public IReadOnlyList<ImpellerSemanticNode> Nodes
	{
		get
		{
			Refresh();
			return _nodes;
		}
	}

	/// <summary>The item with this id in <see cref="Nodes"/>, or null.</summary>
	public ImpellerSemanticNode? this[string id]
	{
		get
		{
			Refresh();
			return _byId.GetValueOrDefault(id);
		}
	}

	/// <summary>The children of a node (null: the top-level nodes), in reading order.</summary>
	public IReadOnlyList<ImpellerSemanticNode> ChildrenOf(string? parentId)
	{
		Refresh();
		return _children.TryGetValue(parentId ?? "", out var children) ? children : [];
	}

	/// <summary>The topmost on-screen node under a point (window units), preferring items over the containers around them.</summary>
	public ImpellerSemanticNode? HitTest(Point windowPoint)
		=> ImpellerSemanticActions.HitTest(Nodes.Where(n => !n.IsOffscreen).ToList(), windowPoint);

	/// <summary>The node holding keyboard focus, or null.</summary>
	public ImpellerSemanticNode? Focused => Nodes.FirstOrDefault(n => n.IsFocused);

	/// <summary>Marks the tree stale (a bridge did something the scene may not draw at once).</summary>
	public void Invalidate() => OnSceneChanged(null, EventArgs.Empty);

	/// <summary>Diffs now (instead of after the delay) and raises <see cref="Changed"/> if anything changed; returns the changes.</summary>
	public ImpellerSemanticChanges? Flush()
	{
		_dirty = true;
		return ReportCore();
	}

	void Refresh()
	{
		if (!_dirty)
			return;
		_dirty = false;
		_nodes = ImpellerAccessibility.Collect(_root, _options);
		var byId = new Dictionary<string, ImpellerSemanticNode>(_nodes.Count);
		var children = new Dictionary<string, List<ImpellerSemanticNode>>();
		foreach (var node in _nodes)
		{
			byId[node.Id] = node;
			var key = node.ParentId ?? "";
			if (!children.TryGetValue(key, out var list))
				children[key] = list = new List<ImpellerSemanticNode>();
			list.Add(node);
		}
		_byId = byId;
		_children = children;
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
		ReportCore();
	}

	ImpellerSemanticChanges? ReportCore()
	{
		if (_disposed)
			return null;
		try
		{
			var previous = _reported;
			var current = Nodes;
			var layer = _root.SemanticLayerKey;
			var depth = _root.SemanticLayerDepth;
			var screen = _reportedOnce && !ReferenceEquals(layer, _layer)
				? new ImpellerScreenChange(depth >= _layerDepth, current.FirstOrDefault()?.Id, _root.SemanticLayerTitle)
				: null;
			_layer = layer;
			_layerDepth = depth;
			_reportedOnce = true;
			_reported = current;
			var changes = Diff(previous, current, screen);
			if (changes is not null)
				Changed?.Invoke(this, changes);
			return changes;
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("accessibility update", ex);
			return null;
		}
	}

	/// <summary>Compares two reads of the tree.</summary>
	public static ImpellerSemanticChanges? Diff(IReadOnlyList<ImpellerSemanticNode> previous, IReadOnlyList<ImpellerSemanticNode> current, ImpellerScreenChange? screen = null)
	{
		var old = new Dictionary<string, ImpellerSemanticNode>(previous.Count);
		foreach (var node in previous)
			old[node.Id] = node;
		var ids = current.Select(n => n.Id).ToHashSet();
		var added = current.Where(n => !old.ContainsKey(n.Id)).Select(n => n.Id).ToList();
		var removed = previous.Where(n => !ids.Contains(n.Id)).Select(n => n.Id).ToList();
		var changed = current
			.Where(n => old.ContainsKey(n.Id))
			.Select(n => Compare(old[n.Id], n))
			.Where(c => c.Kind != ImpellerSemanticChangeKind.None)
			.ToList();
		var childrenChanged = ChildLists(previous, current);
		var oldFocus = previous.FirstOrDefault(n => n.IsFocused)?.Id;
		var focused = current.FirstOrDefault(n => n.IsFocused);
		var focusMoved = oldFocus != focused?.Id;
		var structure = previous.Count != current.Count
			|| previous.Zip(current).Any(p => p.First.Id != p.Second.Id || p.First.Role != p.Second.Role);
		if (!structure && changed.Count == 0 && !focusMoved && screen is null)
			return null;
		const ImpellerSemanticChangeKind valueKinds = ImpellerSemanticChangeKind.Name | ImpellerSemanticChangeKind.Value | ImpellerSemanticChangeKind.State | ImpellerSemanticChangeKind.Range;
		return new ImpellerSemanticChanges
		{
			Added = added,
			Removed = removed,
			ChildrenChanged = childrenChanged,
			Nodes = changed,
			FocusMoved = focusMoved,
			FocusMovedTo = focused,
			Screen = screen,
			StructureChanged = structure,
			BoundsChanged = !structure && changed.Any(c => c.Kind.HasFlag(ImpellerSemanticChangeKind.Bounds)),
			ValueChanged = changed.Where(c => (c.Kind & valueKinds) != 0).Select(c => c.Node).ToList(),
			SelectionChanged = changed.Where(c => c.Kind.HasFlag(ImpellerSemanticChangeKind.TextSelection) && c.Node.TextSelection is not null).Select(c => c.Node).ToList(),
		};
	}

	static ImpellerSemanticNodeChange Compare(ImpellerSemanticNode a, ImpellerSemanticNode b)
	{
		var kind = ImpellerSemanticChangeKind.None;
		if (a.Label != b.Label || a.Hint != b.Hint || a.Placeholder != b.Placeholder || a.HeadingLevel != b.HeadingLevel)
			kind |= ImpellerSemanticChangeKind.Name;
		if (a.Value != b.Value || a.TextLength != b.TextLength)
			kind |= ImpellerSemanticChangeKind.Value;
		if (a.Checked != b.Checked || a.Selected != b.Selected || a.Enabled != b.Enabled || a.Expanded != b.Expanded || a.IsBusy != b.IsBusy
			|| a.IsReadOnly != b.IsReadOnly || a.IsRequired != b.IsRequired || a.ErrorText != b.ErrorText || a.IsFocusable != b.IsFocusable)
			kind |= ImpellerSemanticChangeKind.State;
		if (a.Range != b.Range)
			kind |= ImpellerSemanticChangeKind.Range;
		if (a.TextSelection != b.TextSelection)
			kind |= ImpellerSemanticChangeKind.TextSelection;
		if (!SameBounds(a.Bounds, b.Bounds))
			kind |= ImpellerSemanticChangeKind.Bounds;
		if (a.Role != b.Role)
			kind |= ImpellerSemanticChangeKind.Role;
		if (a.Collection != b.Collection || a.CollectionItem != b.CollectionItem)
			kind |= ImpellerSemanticChangeKind.Collection;
		if (a.Capabilities != b.Capabilities || !a.CustomActions.SequenceEqual(b.CustomActions))
			kind |= ImpellerSemanticChangeKind.Actions;
		if (a.IsOffscreen != b.IsOffscreen)
			kind |= ImpellerSemanticChangeKind.Offscreen;
		if (b.LiveSetting != ImpellerLiveSetting.Off && (kind & (ImpellerSemanticChangeKind.Name | ImpellerSemanticChangeKind.Value)) != 0)
			kind |= ImpellerSemanticChangeKind.LiveRegion;
		var text = kind.HasFlag(ImpellerSemanticChangeKind.Value) && b.IsEditable && !b.IsPassword ? TextChange(a.Value ?? "", b.Value ?? "") : (ImpellerTextChange?)null;
		return new ImpellerSemanticNodeChange(b, kind, text);
	}

	/// <summary>The edit that turns <paramref name="before"/> into <paramref name="after"/>: the common prefix and suffix are kept.</summary>
	public static ImpellerTextChange TextChange(string before, string after)
	{
		var prefix = 0;
		while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix])
			prefix++;
		var suffix = 0;
		while (suffix < before.Length - prefix && suffix < after.Length - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
			suffix++;
		return new ImpellerTextChange(prefix, before.Length - prefix - suffix, after.Length - prefix - suffix, before);
	}

	static List<string?> ChildLists(IReadOnlyList<ImpellerSemanticNode> previous, IReadOnlyList<ImpellerSemanticNode> current)
	{
		static Dictionary<string, List<string>> Lists(IReadOnlyList<ImpellerSemanticNode> nodes)
		{
			var lists = new Dictionary<string, List<string>>();
			foreach (var node in nodes)
			{
				var key = node.ParentId ?? "";
				if (!lists.TryGetValue(key, out var list))
					lists[key] = list = new List<string>();
				list.Add(node.Id);
			}
			return lists;
		}
		var before = Lists(previous);
		var after = Lists(current);
		return before.Keys.Union(after.Keys)
			.Where(k => !before.TryGetValue(k, out var b) || !after.TryGetValue(k, out var a) || !b.SequenceEqual(a))
			.Select(k => k.Length == 0 ? null : k)
			.ToList();
	}

	static bool SameBounds(Rect a, Rect b)
		=> Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) < 0.5 && Math.Abs(a.Width - b.Width) < 0.5 && Math.Abs(a.Height - b.Height) < 0.5;

	void OnRequested(object? sender, ImpellerSemanticRequest request)
	{
		if (_disposed || Requested is null)
			return;
		var resolved = request;
		if (request.Kind == ImpellerSemanticRequestKind.MoveAccessibilityFocus && request.NodeId is { } id)
		{
			Invalidate();
			var node = Resolve(id);
			resolved = new ImpellerSemanticRequest { Kind = request.Kind, NodeId = node?.Id ?? id, Node = node };
		}
		Requested.Invoke(this, resolved);
		request.Handled |= resolved.Handled;
	}

	/// <summary>The node of a view id, or of its nearest ancestor in the tree (a label merged into its list item).</summary>
	ImpellerSemanticNode? Resolve(string id)
	{
		if (this[id] is { } node)
			return node;
		var view = ImpellerAccessibility.ViewOf(_root, id);
		for (var v = view?.Parent; v is not null; v = v.Parent)
		{
			if (this[ImpellerAccessibility.IdOf(v)] is { } ancestor)
				return ancestor;
		}
		return null;
	}

	public void Dispose()
	{
		_disposed = true;
		_root.FrameRendered -= OnSceneChanged;
		_root.LayoutUpdated -= OnSceneChanged;
		_root.SemanticRequested -= OnRequested;
	}
}
