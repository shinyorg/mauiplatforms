using System.Globalization;
using System.Text;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Views.Accessibility;
using Microsoft.Maui.Graphics;
using AAction = Android.Views.Accessibility.Action;
using ARect = Android.Graphics.Rect;
using Environment = System.Environment;
using Math = System.Math;
using NodeAction = Android.Views.Accessibility.AccessibilityNodeInfo.AccessibilityAction;
using View = Android.Views.View;

namespace Microsoft.Maui.Platform.Skia.Android;

/// <summary>
/// TalkBack's view of a window's drawn scene: an <see cref="AccessibilityNodeProvider"/> on the surface view whose
/// virtual views are the nodes of <see cref="SkiaAccessibility"/> (scroll containers included, so scroll actions have a
/// target). Explore by touch hit-tests the tree; actions go to <see cref="SkiaSemanticActions"/>; after frames the tree
/// is re-read (only while an accessibility service is on) and the changes are announced as accessibility events.
/// Nothing extra is drawn: TalkBack draws its focus rectangle from the bounds.
/// </summary>
sealed class SkiaAccessibilityProvider : AccessibilityNodeProvider
{
	const int HostId = -1; // AccessibilityNodeProvider.HOST_VIEW_ID
	const int NoNode = int.MinValue;
	static readonly TimeSpan SyncDelay = TimeSpan.FromMilliseconds(100);

	readonly SkiaSurfaceView _view;
	readonly AndroidSkiaWindowHost _host;
	readonly Dictionary<string, int> _ids = new();
	IReadOnlyList<SkiaSemanticNode> _nodes = [];
	Dictionary<int, SkiaSemanticNode> _byVirtualId = new();
	Dictionary<string, List<int>> _children = new();
	IReadOnlyList<SkiaSemanticNode> _announced = [];
	string _announcedSignature = "";
	bool _dirty = true;
	long _refreshedAt;
	int _nextId = 1;
	int _accessibilityFocus = NoNode;
	int _hovered = NoNode;
	bool _syncScheduled;

	public SkiaAccessibilityProvider(SkiaSurfaceView view, AndroidSkiaWindowHost host)
	{
		_view = view;
		_host = host;
	}

	AccessibilityManager? Manager => _view.Context?.GetSystemService(global::Android.Content.Context.AccessibilityService) as AccessibilityManager;

	bool ServicesOn => Manager?.IsEnabled == true;

	// ── The tree ────────────────────────────────────────────────────────────

	/// <summary>Re-reads the scene's tree.</summary>
	void Refresh()
	{
		_dirty = false;
		_refreshedAt = Environment.TickCount64;
		if (_host.Root is not { } root)
		{
			_nodes = [];
			_byVirtualId = new();
			_children = new();
			return;
		}
		var nodes = SkiaAccessibility.Collect(root, includeScrollContainers: true);
		_nodes = nodes;
		_byVirtualId = nodes.ToDictionary(n => VirtualId(n.Id));
		_children = nodes
			.GroupBy(n => n.ParentId ?? "")
			.ToDictionary(g => g.Key, g => g.Select(n => VirtualId(n.Id)).ToList());
	}

	/// <summary>
	/// Re-reads the tree when a frame was drawn since the last read (at most once per frame interval, so a service
	/// walking the nodes of an animating page doesn't re-read it for every node).
	/// </summary>
	void EnsureTree()
	{
		if (_nodes.Count == 0 || _dirty && Environment.TickCount64 - _refreshedAt >= 16)
			Refresh();
	}

	int VirtualId(string id)
	{
		if (_ids.TryGetValue(id, out var value))
			return value;
		value = _nextId++;
		_ids[id] = value;
		return value;
	}

	static string Signature(IReadOnlyList<SkiaSemanticNode> nodes)
	{
		var text = new StringBuilder();
		foreach (var n in nodes)
			text.Append(n.Id).Append('|').Append((int)n.Role).Append('|').Append(n.Label).Append('|').Append(n.Value).Append('|')
				.Append(n.Checked).Append(n.Selected).Append(n.Enabled).Append(n.IsFocused).Append('|').Append(n.Bounds.ToString())
				.Append('|').Append(n.Range?.Current.ToString(CultureInfo.InvariantCulture)).Append('|').Append(n.TextSelection?.ToString())
				.Append('|').Append((int)n.Scroll).Append('\n');
		return text.ToString();
	}

	// ── Frames: announce what changed ───────────────────────────────────────

	/// <summary>A frame was drawn: soon after, re-read the tree and tell TalkBack what changed.</summary>
	internal void OnFrame()
	{
		_dirty = true;
		if (_syncScheduled || !ServicesOn)
			return;
		_syncScheduled = true;
		_view.PostDelayed(Sync, (long)SyncDelay.TotalMilliseconds);
	}

	void Sync()
	{
		_syncScheduled = false;
		try
		{
			if (!ServicesOn)
				return;
			Refresh();
			var signature = Signature(_nodes);
			if (signature == _announcedSignature)
				return;
			var previous = _announced;
			_announced = _nodes;
			_announcedSignature = signature;
			Announce(previous);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("accessibility sync", ex);
		}
	}

	void Announce(IReadOnlyList<SkiaSemanticNode> previous)
	{
		var before = previous.ToDictionary(n => n.Id);
		var changes = _nodes
			.Where(n => before.ContainsKey(n.Id))
			.Select(n => (Old: before[n.Id], New: n))
			.ToList();

		foreach (var (old, now) in changes.Where(c => c.New.IsEditable && c.New.Value != c.Old.Value && !c.New.IsPassword))
			SendTextChanged(old, now);
		foreach (var (_, now) in changes.Where(c => c.New.IsEditable && c.New.IsFocused && c.New.TextSelection != c.Old.TextSelection))
			SendSelectionChanged(now);
		foreach (var (_, now) in changes.Where(c => c.New.Selected == true && c.Old.Selected != true))
			Send(VirtualId(now.Id), EventTypes.ViewSelected);
		var state = OperatingSystem.IsAndroidVersionAtLeast(30) ? ContentChangeTypes.StateDescription : ContentChangeTypes.Undefined;
		foreach (var (_, now) in changes.Where(c => c.New.Checked != c.Old.Checked || c.New.Range?.Current != c.Old.Range?.Current))
			SendContentChanged(VirtualId(now.Id), state);
		var focused = _nodes.FirstOrDefault(n => n.IsFocused);
		if (focused is not null && !(before.TryGetValue(focused.Id, out var was) && was.IsFocused))
			Send(VirtualId(focused.Id), EventTypes.ViewFocused);

		// The node TalkBack is on went away (a page changed): its focus is gone too.
		if (_accessibilityFocus != NoNode && !_byVirtualId.ContainsKey(_accessibilityFocus))
		{
			Send(_accessibilityFocus, EventTypes.ViewAccessibilityFocusCleared);
			_accessibilityFocus = NoNode;
		}
		SendContentChanged(HostId, ContentChangeTypes.Subtree);

		// Most of the screen is new (a page was pushed, a modal or flyout opened): a window change to TalkBack, which
		// then reads the new content from the top as it does for a new activity or dialog.
		if (previous.Count > 0 && changes.Count * 2 < _nodes.Count)
			Send(HostId, EventTypes.WindowStateChanged);
	}

	// ── AccessibilityNodeProvider ───────────────────────────────────────────

	public override AccessibilityNodeInfo? CreateAccessibilityNodeInfo(int virtualViewId)
	{
		try
		{
			if (virtualViewId == HostId)
			{
				// The host node is asked for first on every pass over the tree: read it fresh.
				Refresh();
				return HostInfo();
			}
			EnsureTree();
			return _byVirtualId.TryGetValue(virtualViewId, out var node) ? NodeInfo(virtualViewId, node) : null;
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("accessibility node", ex);
			return null;
		}
	}

	AccessibilityNodeInfo HostInfo()
	{
#pragma warning disable CA1422, CS0618 // Obtain is deprecated from API 33 for the constructor, which needs API 30.
		var info = AccessibilityNodeInfo.Obtain(_view)!;
#pragma warning restore CA1422, CS0618
		_view.InitializeHostNodeInfo(info);
		foreach (var child in _children.GetValueOrDefault("") ?? [])
			info.AddChild(_view, child);
		return info;
	}

	AccessibilityNodeInfo NodeInfo(int id, SkiaSemanticNode node)
	{
#pragma warning disable CA1422, CS0618
		var info = AccessibilityNodeInfo.Obtain(_view, id)!;
#pragma warning restore CA1422, CS0618
		info.PackageName = _view.Context?.PackageName;
		info.ClassName = ClassName(node);
		info.SetSource(_view, id);
		var parent = node.ParentId is { } parentId && _ids.TryGetValue(parentId, out var p) ? p : HostId;
		info.SetParent(_view, parent);
		foreach (var child in _children.GetValueOrDefault(node.Id) ?? [])
			info.AddChild(_view, child);

		var bounds = ToPixels(node.Bounds);
		var parentBounds = parent != HostId && _byVirtualId.TryGetValue(parent, out var parentNode) ? ToPixels(parentNode.Bounds) : new ARect(0, 0, _view.Width, _view.Height);
#pragma warning disable CA1422, CS0618 // Bounds in parent is deprecated, but older services and uiautomator still read it.
		info.SetBoundsInParent(new ARect(bounds.Left - parentBounds.Left, bounds.Top - parentBounds.Top, bounds.Right - parentBounds.Left, bounds.Bottom - parentBounds.Top));
#pragma warning restore CA1422, CS0618
		var location = new int[2];
		_view.GetLocationOnScreen(location);
		bounds.Offset(location[0], location[1]);
		info.SetBoundsInScreen(bounds);
		info.VisibleToUser = true;
		info.Enabled = node.Enabled;
		// AutomationId as the resource id, as MAUI's Android backend exposes it to UI tests (Appium, UiAutomator).
		if (node.VirtualIndex < 0 && node.Source?.AutomationId is { Length: > 0 } automationId)
			info.ViewIdResourceName = automationId;

		DescribeText(info, node);
		DescribeState(info, node);
		AddActions(info, id, node);
		return info;
	}

	static void DescribeText(AccessibilityNodeInfo info, SkiaSemanticNode node)
	{
		switch (node.Role)
		{
			case SkiaSemanticRole.TextField:
				info.Text = node.IsPassword ? null : node.Value;
				info.HintText = WithHint(node.Placeholder ?? "", node.Hint);
				// A name of its own (Description, LabeledBy) reads with the text; the placeholder alone is the hint.
				if (node.Label.Length > 0 && node.Label != node.Placeholder)
					info.ContentDescription = node.Label;
				break;
			case SkiaSemanticRole.Image:
			case SkiaSemanticRole.ScrollView:
			case SkiaSemanticRole.Group:
				info.ContentDescription = WithHint(node.Label, node.Hint);
				break;
			case SkiaSemanticRole.Slider:
			case SkiaSemanticRole.ProgressBar:
				info.ContentDescription = WithHint(node.Label, node.Hint);
				if (OperatingSystem.IsAndroidVersionAtLeast(30) && node.Range is null && node.Value is { } value)
					info.StateDescription = value;
				break;
			default:
				info.Text = node.Label.Length > 0 ? node.Label : null;
				if (node.Hint is not null)
					info.ContentDescription = WithHint(node.Label, node.Hint);
				break;
		}
	}

	static string? WithHint(string label, string? hint)
	{
		var parts = new[] { label, hint }.Where(s => !string.IsNullOrEmpty(s)).ToArray();
		return parts.Length == 0 ? null : string.Join(", ", parts);
	}

	void DescribeState(AccessibilityNodeInfo info, SkiaSemanticNode node)
	{
		if (node.Checked is { } isChecked)
		{
			info.Checkable = true;
#pragma warning disable CA1422, CS0618 // setChecked(boolean) gives way to setChecked(int) in API 36.
			info.Checked = isChecked;
#pragma warning restore CA1422, CS0618
		}
		if (node.Selected is { } selected)
			info.Selected = selected;
		if (OperatingSystem.IsAndroidVersionAtLeast(28) && node.Role == SkiaSemanticRole.Header)
			info.Heading = true;
#pragma warning disable CA1422, CS0618 // RangeInfo.Obtain gives way to a constructor from API 33 (the constructor needs it).
		if (node.Range is { } range)
			info.SetRangeInfo(AccessibilityNodeInfo.RangeInfo.Obtain(node.Role == SkiaSemanticRole.ProgressBar ? RangeType.Percent : RangeType.Float, (float)range.Minimum, (float)range.Maximum, (float)range.Current));
#pragma warning restore CA1422, CS0618
		// No CollectionInfo: the tree only has what's on screen (lists virtualize), so a count would be wrong.
		if (node.Role == SkiaSemanticRole.ScrollView)
			info.Scrollable = node.Scroll.HasFlag(SkiaSemanticScroll.Forward) || node.Scroll.HasFlag(SkiaSemanticScroll.Backward);
		if (node.IsEditable)
		{
			info.Editable = true;
			info.Password = node.IsPassword;
			info.InputType = node.IsPassword ? InputTypes.ClassText | InputTypes.TextVariationPassword : InputTypes.ClassText;
			if (node.TextSelection is { } selection)
				info.SetTextSelection(selection.Start, selection.Start + selection.Length);
		}
		info.Focusable = node.IsFocusable;
		info.Focused = node.IsFocused;
		info.AccessibilityFocused = _accessibilityFocus == VirtualId(node.Id);
	}

	static bool IsClickable(SkiaSemanticNode node) => node.Enabled && node.Role is SkiaSemanticRole.Button or SkiaSemanticRole.CheckBox
		or SkiaSemanticRole.Switch or SkiaSemanticRole.RadioButton or SkiaSemanticRole.Link or SkiaSemanticRole.Tab or SkiaSemanticRole.TextField;

	void AddActions(AccessibilityNodeInfo info, int id, SkiaSemanticNode node)
	{
		AddAction(info, _accessibilityFocus == id ? NodeAction.ActionClearAccessibilityFocus : NodeAction.ActionAccessibilityFocus);
		if (IsClickable(node))
		{
			info.Clickable = true;
			info.LongClickable = true;
			AddAction(info, NodeAction.ActionClick);
			AddAction(info, NodeAction.ActionLongClick);
		}
		if (node.IsFocusable)
			AddAction(info, node.IsFocused ? NodeAction.ActionClearFocus : NodeAction.ActionFocus);
		if (node.Role == SkiaSemanticRole.Slider && node.Range is { } range && node.Enabled)
		{
			if (range.Current < Math.Max(range.Minimum, range.Maximum))
				AddAction(info, NodeAction.ActionScrollForward);
			if (range.Current > Math.Min(range.Minimum, range.Maximum))
				AddAction(info, NodeAction.ActionScrollBackward);
			AddAction(info, NodeAction.ActionSetProgress);
		}
		if (node.Role == SkiaSemanticRole.ScrollView)
		{
			var horizontal = node.Scroll.HasFlag(SkiaSemanticScroll.Horizontal);
			if (node.Scroll.HasFlag(SkiaSemanticScroll.Forward))
			{
				AddAction(info, NodeAction.ActionScrollForward);
				AddAction(info, horizontal ? NodeAction.ActionScrollRight : NodeAction.ActionScrollDown);
			}
			if (node.Scroll.HasFlag(SkiaSemanticScroll.Backward))
			{
				AddAction(info, NodeAction.ActionScrollBackward);
				AddAction(info, horizontal ? NodeAction.ActionScrollLeft : NodeAction.ActionScrollUp);
			}
		}
		if (node.IsEditable && node.Enabled)
		{
			AddAction(info, NodeAction.ActionSetText);
			AddAction(info, NodeAction.ActionSetSelection);
		}
	}

	static void AddAction(AccessibilityNodeInfo info, NodeAction? action)
	{
		if (action is not null)
			info.AddAction(action);
	}

	static string ClassName(SkiaSemanticNode node) => node.Role switch
	{
		SkiaSemanticRole.Button or SkiaSemanticRole.Link => "android.widget.Button",
		SkiaSemanticRole.TextField => "android.widget.EditText",
		SkiaSemanticRole.CheckBox => "android.widget.CheckBox",
		SkiaSemanticRole.Switch => "android.widget.Switch",
		SkiaSemanticRole.RadioButton => "android.widget.RadioButton",
		SkiaSemanticRole.Slider => "android.widget.SeekBar",
		SkiaSemanticRole.ProgressBar => "android.widget.ProgressBar",
		SkiaSemanticRole.Image => "android.widget.ImageView",
		SkiaSemanticRole.Tab => "android.app.ActionBar$Tab",
		SkiaSemanticRole.List => "android.widget.ListView",
		SkiaSemanticRole.Group => "android.view.ViewGroup",
		SkiaSemanticRole.ScrollView => node.Scroll.HasFlag(SkiaSemanticScroll.Horizontal) ? "android.widget.HorizontalScrollView" : "android.widget.ScrollView",
		_ => "android.widget.TextView",
	};

	/// <summary>Scene units (window) to pixels in the surface view.</summary>
	ARect ToPixels(Rect bounds)
	{
		var (left, top) = _host.Origin;
		return new ARect(
			left + _host.ToPixels(bounds.Left),
			top + _host.ToPixels(bounds.Top),
			left + _host.ToPixels(bounds.Right),
			top + _host.ToPixels(bounds.Bottom));
	}

	public override AccessibilityNodeInfo? FindFocus(NodeFocus focus)
	{
		EnsureTree();
		var id = focus == NodeFocus.Accessibility
			? _accessibilityFocus
			: _nodes.Where(n => n.IsFocused).Select(n => VirtualId(n.Id)).DefaultIfEmpty(NoNode).First();
		return id != NoNode && _byVirtualId.TryGetValue(id, out var node) ? NodeInfo(id, node) : null;
	}

	public override IList<AccessibilityNodeInfo>? FindAccessibilityNodeInfosByText(string? text, int virtualViewId)
	{
		EnsureTree();
		if (string.IsNullOrEmpty(text))
			return [];
		return _nodes
			.Where(n => n.Label.Contains(text, StringComparison.OrdinalIgnoreCase) || (n.Value?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false))
			.Select(n => NodeInfo(VirtualId(n.Id), n))
			.ToList();
	}

	public override bool PerformAction(int virtualViewId, [global::Android.Runtime.GeneratedEnum] AAction action, Bundle? arguments)
	{
		try
		{
			if (virtualViewId == HostId)
				return _view.PerformHostAction(action, arguments);
			EnsureTree();
			if (!_byVirtualId.TryGetValue(virtualViewId, out var node))
				return false;
			var done = Perform(virtualViewId, node, (int)action, arguments);
			if (done)
				OnFrame();
			return done;
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("accessibility action", ex);
			return false;
		}
	}

	bool Perform(int id, SkiaSemanticNode node, int action, Bundle? arguments)
	{
		var root = _host.Root;
		if (root is null)
			return false;
		var horizontal = node.Scroll.HasFlag(SkiaSemanticScroll.Horizontal);
		if (action == IdOf(NodeAction.ActionAccessibilityFocus))
			return SetAccessibilityFocus(id);
		if (action == IdOf(NodeAction.ActionClearAccessibilityFocus))
			return ClearAccessibilityFocus(id);
		if (action == IdOf(NodeAction.ActionClick))
			return SkiaSemanticActions.Activate(root, node);
		if (action == IdOf(NodeAction.ActionLongClick))
			return SkiaSemanticActions.LongPress(root, node);
		if (action == IdOf(NodeAction.ActionFocus))
			return SkiaSemanticActions.Focus(root, node);
		if (action == IdOf(NodeAction.ActionClearFocus))
			return SkiaSemanticActions.ClearFocus(root, node);
		if (action == IdOf(NodeAction.ActionSetProgress))
			return arguments is not null && SkiaSemanticActions.SetValue(node, arguments.GetFloat(AccessibilityNodeInfo.ActionArgumentProgressValue));
		if (action == IdOf(NodeAction.ActionSetText))
			return SkiaSemanticActions.SetText(node, arguments?.GetCharSequence(AccessibilityNodeInfo.ActionArgumentSetTextCharsequence) ?? "");
		if (action == IdOf(NodeAction.ActionSetSelection))
		{
			var start = arguments?.GetInt(AccessibilityNodeInfo.ActionArgumentSelectionStartInt, -1) ?? -1;
			var end = arguments?.GetInt(AccessibilityNodeInfo.ActionArgumentSelectionEndInt, -1) ?? -1;
			return start >= 0 && SkiaSemanticActions.SetTextSelection(node, Math.Min(start, end < 0 ? start : end), Math.Abs((end < 0 ? start : end) - start));
		}
		var forward = action == IdOf(NodeAction.ActionScrollForward) || action == (horizontal ? IdOf(NodeAction.ActionScrollRight) : IdOf(NodeAction.ActionScrollDown));
		var backward = action == IdOf(NodeAction.ActionScrollBackward) || action == (horizontal ? IdOf(NodeAction.ActionScrollLeft) : IdOf(NodeAction.ActionScrollUp));
		if (!forward && !backward)
			return false;
		if (node.Range is not null)
			return SkiaSemanticActions.Adjust(node, forward ? 1 : -1);
		return SkiaSemanticActions.ScrollPage(node, forward);
	}

	static int IdOf(NodeAction? action) => action?.Id ?? 0;

	bool SetAccessibilityFocus(int id)
	{
		if (_accessibilityFocus == id)
			return false;
		if (_accessibilityFocus != NoNode)
			Send(_accessibilityFocus, EventTypes.ViewAccessibilityFocusCleared);
		_accessibilityFocus = id;
		Send(id, EventTypes.ViewAccessibilityFocused);
		return true;
	}

	bool ClearAccessibilityFocus(int id)
	{
		if (_accessibilityFocus != id)
			return false;
		_accessibilityFocus = NoNode;
		Send(id, EventTypes.ViewAccessibilityFocusCleared);
		return true;
	}

	// ── Explore by touch ────────────────────────────────────────────────────

	/// <summary>
	/// A hover while touch exploration is on (TalkBack turns a finger on the screen into hovers): tells TalkBack which
	/// node is under it, and TalkBack moves its focus there. A mouse's hover still goes on to the scene as well.
	/// </summary>
	internal bool OnHover(MotionEvent e)
	{
		if (Manager is not { IsEnabled: true, IsTouchExplorationEnabled: true })
			return false;
		var mouse = e.GetToolType(0) == MotionEventToolType.Mouse;
		switch (e.ActionMasked)
		{
			case MotionEventActions.HoverEnter:
			case MotionEventActions.HoverMove:
				EnsureTree();
				var hit = SkiaSemanticActions.HitTest(_nodes, _host.ToScene(e.GetX(), e.GetY()));
				SetHovered(hit is null ? NoNode : VirtualId(hit.Id));
				return hit is not null && !mouse;
			case MotionEventActions.HoverExit:
				SetHovered(NoNode);
				return !mouse;
		}
		return false;
	}

	void SetHovered(int id)
	{
		if (_hovered == id)
			return;
		var previous = _hovered;
		_hovered = id;
		if (id != NoNode)
			Send(id, EventTypes.ViewHoverEnter);
		if (previous != NoNode)
			Send(previous, EventTypes.ViewHoverExit);
	}

	// ── Events ──────────────────────────────────────────────────────────────

	AccessibilityEvent? NewEvent(int id, EventTypes type)
	{
#pragma warning disable CA1422, CS0618 // Obtain is deprecated from API 33 for the constructor, which needs API 30.
		var e = AccessibilityEvent.Obtain(type);
#pragma warning restore CA1422, CS0618
		if (e is null)
			return null;
		e.PackageName = _view.Context?.PackageName;
		if (id == HostId)
		{
			e.SetSource(_view);
			e.ClassName = "android.view.SurfaceView";
			return e;
		}
		e.SetSource(_view, id);
		if (_byVirtualId.TryGetValue(id, out var node))
		{
			e.ClassName = ClassName(node);
			e.Enabled = node.Enabled;
			e.ContentDescription = node.Role == SkiaSemanticRole.TextField ? node.Label : null;
			var text = node.Role == SkiaSemanticRole.TextField ? (node.IsPassword ? null : node.Value) : node.Label;
			if (!string.IsNullOrEmpty(text))
				e.Text?.Add(new Java.Lang.String(text));
			if (node.Checked is { } isChecked)
				e.Checked = isChecked;
		}
		return e;
	}

	void Send(int id, EventTypes type)
	{
		Dispatch(NewEvent(id, type));
	}

	void SendContentChanged(int id, ContentChangeTypes change)
	{
		var e = NewEvent(id, EventTypes.WindowContentChanged);
		if (e is null)
			return;
		e.ContentChangeTypes = change;
		Dispatch(e);
	}

	void SendTextChanged(SkiaSemanticNode old, SkiaSemanticNode now)
	{
		var e = NewEvent(VirtualId(now.Id), EventTypes.ViewTextChanged);
		if (e is null)
			return;
		var before = old.Value ?? "";
		var after = now.Value ?? "";
		var prefix = 0;
		while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix])
			prefix++;
		var suffix = 0;
		while (suffix < before.Length - prefix && suffix < after.Length - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
			suffix++;
		e.FromIndex = prefix;
		e.RemovedCount = before.Length - prefix - suffix;
		e.AddedCount = after.Length - prefix - suffix;
		e.BeforeText = before;
		Dispatch(e);
	}

	void SendSelectionChanged(SkiaSemanticNode node)
	{
		if (node.TextSelection is not { } selection)
			return;
		var e = NewEvent(VirtualId(node.Id), EventTypes.ViewTextSelectionChanged);
		if (e is null)
			return;
		e.FromIndex = selection.Start;
		e.ToIndex = selection.Start + selection.Length;
		e.ItemCount = node.Value?.Length ?? 0;
		Dispatch(e);
	}

	void Dispatch(AccessibilityEvent? e)
	{
		if (e is not null && ServicesOn && _view.Parent is { } parent)
			parent.RequestSendAccessibilityEvent(_view, e);
	}
}
