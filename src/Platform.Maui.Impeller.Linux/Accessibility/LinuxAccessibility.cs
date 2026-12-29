using Microsoft.Maui.Graphics;
using static Microsoft.Maui.Platform.Impeller.Linux.Accessibility.LinuxA11yNative;

namespace Microsoft.Maui.Platform.Impeller.Linux.Accessibility;

/// <summary>
/// Orca and other AT-SPI clients on Linux: the window's drawn scene exposed through GTK 4's own accessibility. Each
/// item of the semantics tree (<see cref="ImpellerSemanticsMonitor"/>) is an invisible proxy widget
/// (<see cref="LinuxA11yTypes"/>) in a layer over the GL area, nested as the tree is (groups hold their items), kept by
/// id so a screen reader's place survives updates. GTK's AT-SPI backend exports them like any widget; the proxies
/// answer role, name, description, states, value, bounds, text and actions from the node, and the monitor's changes
/// become GTK accessible updates (which GTK turns into AT-SPI events).
/// </summary>
sealed class LinuxAccessibility : IDisposable
{
	static readonly Dictionary<nint, LinuxAccessibleNode> Proxies = new();

	readonly ImpellerSemanticsMonitor _monitor;
	readonly Gtk.Widget _surface;
	readonly nint _layer;
	readonly nint _overlay;
	readonly Dictionary<string, LinuxAccessibleNode> _nodes = new();
	string? _focusedId;
	bool _disposed;

	LinuxAccessibility(Gtk.Widget surface, Gtk.Overlay overlay, ImpellerRoot root)
	{
		_surface = surface;
		LinuxA11yTypes.EnsureRegistered();
		LinuxA11yTypes.Lookup ??= handle => Proxies.GetValueOrDefault(handle);
		_layer = LinuxA11yTypes.Create(LinuxA11yTypes.NodeType, Gtk.AccessibleRole.Generic);
		foreach (var action in LinuxA11yTypes.Actions)
			SetActionEnabled(_layer, action, false);
		_overlay = overlay.Handle.DangerousGetHandle();
		OverlayAddOverlay(_overlay, _layer);
		_monitor = new ImpellerSemanticsMonitor(root, includeOffscreen: true);
		_monitor.Changed += OnChanged;
		// GTK registers every widget on the accessibility bus whether a screen reader runs or not, so the proxies are
		// kept up to date from the start (an AT that connects later finds the tree ready).
		_monitor.IsActive = true;
		_monitor.Invalidate();
	}

	/// <summary>
	/// The bridge for one window, or null when accessibility is off: GTK_A11Y=none, MAUI_IMPELLER_A11Y=0, or GTK older than
	/// 4.14 (GtkAccessibleText and the platform-state API the bridge needs).
	/// </summary>
	public static LinuxAccessibility? TryCreate(Gtk.Widget surface, Gtk.Overlay overlay, ImpellerRoot root)
	{
		if (string.Equals(Environment.GetEnvironmentVariable("GTK_A11Y"), "none", StringComparison.OrdinalIgnoreCase))
			return null;
		if (Environment.GetEnvironmentVariable("MAUI_IMPELLER_A11Y") is "0" or "false" or "off")
			return null;
		if (GetMinorVersion() < 14)
			return null;
		return new LinuxAccessibility(surface, overlay, root);
	}

	internal ImpellerRoot Root => _monitor.Root;

	internal ImpellerSemanticNode? Current(string id) => _monitor[id];

	/// <summary>Runs an action on the scene, then reads the tree again the next time it's asked for.</summary>
	internal bool Act(Func<ImpellerRoot, bool> action)
	{
		var done = action(_monitor.Root);
		_monitor.Invalidate();
		return done;
	}

	// ── Keeping the proxies in step with the tree ───────────────────────────

	void OnChanged(object? sender, ImpellerSemanticChanges changes)
	{
		if (_disposed)
			return;
		if (changes.FocusChanged)
			_focusedId = changes.Focused?.Id;
		Sync();
	}

	void Sync()
	{
		var nodes = _monitor.Nodes;
		var seen = new HashSet<string>(nodes.Count);
		var lastChild = new Dictionary<nint, nint>();
		foreach (var node in nodes)
		{
			seen.Add(node.Id);
			var parent = node.ParentId is { } parentId ? _nodes.GetValueOrDefault(parentId) : null;
			var parentHandle = parent?.Handle ?? _layer;
			var type = TypeFor(node);
			var role = LinuxA11yRoles.Role(node);
			if (_nodes.TryGetValue(node.Id, out var existing) && (existing.Type != type || existing.Role != role))
			{
				Destroy(existing);
				existing = null;
			}
			var proxy = existing ?? Add(node, type, role);
			Place(proxy.Handle, parentHandle, lastChild.GetValueOrDefault(parentHandle));
			lastChild[parentHandle] = proxy.Handle;
			proxy.Parent = parent;
			proxy.Update(node);
		}
		foreach (var stale in _nodes.Values.Where(n => !seen.Contains(n.Node.Id)).ToList())
			Destroy(stale);
		SyncFocus();
	}

	static nuint TypeFor(ImpellerSemanticNode node)
	{
		if (node.Role == ImpellerSemanticRole.TextField)
			return LinuxA11yTypes.TextType;
		return node.Range is not null && node.Role is ImpellerSemanticRole.Slider or ImpellerSemanticRole.Stepper or ImpellerSemanticRole.ProgressBar
			? LinuxA11yTypes.RangeType
			: LinuxA11yTypes.NodeType;
	}

	LinuxAccessibleNode Add(ImpellerSemanticNode node, nuint type, Gtk.AccessibleRole role)
	{
		var handle = LinuxA11yTypes.Create(type, role);
		var proxy = new LinuxAccessibleNode(this, handle, type, role, node);
		Proxies[handle] = proxy;
		_nodes[node.Id] = proxy;
		return proxy;
	}

	/// <summary>Puts a proxy under <paramref name="parent"/>, right after <paramref name="previous"/> (0: first).</summary>
	static void Place(nint widget, nint parent, nint previous)
	{
		var current = WidgetGetParent(widget);
		if (current != parent)
		{
			if (current != 0)
				FixedRemove(current, widget);
			FixedPut(parent, widget, 0, 0);
		}
		if (WidgetGetPrevSibling(widget) != previous)
			WidgetInsertAfter(widget, parent, previous);
	}

	void Destroy(LinuxAccessibleNode proxy)
	{
		_nodes.Remove(proxy.Node.Id);
		Proxies.Remove(proxy.Handle);
		// GTK would leave the window with no focus widget, and keys would no longer reach the scene.
		if (WidgetHasFocus(proxy.Handle) != 0)
			_surface.GrabFocus();
		var parent = WidgetGetParent(proxy.Handle);
		if (parent != 0)
			FixedRemove(parent, proxy.Handle);
		proxy.Release();
		ObjectUnref(proxy.Handle);
	}

	/// <summary>
	/// GTK focus follows the scene's keyboard focus: the focused item's proxy holds it (the GL area when nothing in the
	/// scene is focused). GTK 4.14 only emits AT-SPI focus events (object:state-changed:focused, Focus) when a widget's
	/// GTK focus changes, and has no public call to emit them otherwise (gtk_accessible_update_platform_state is 4.18),
	/// so the proxy really takes focus. Keys still reach the scene: the host's key controller is on the overlay, the
	/// common ancestor of the GL area and the proxies, so key events bubble to it from either.
	/// </summary>
	void SyncFocus()
	{
		var surface = _surface.Handle.DangerousGetHandle();
		var target = _focusedId is { } id && _nodes.TryGetValue(id, out var node) && node.Node.IsFocusable ? node.Handle : 0;
		var window = WidgetGetRoot(_overlay);
		var current = window == 0 ? 0 : WindowGetFocus(window);
		// Only move focus GTK has within the scene (or nowhere): never take it from another widget.
		var ours = current == 0 || current == surface || Proxies.ContainsKey(current);
		if (!ours || current == (target != 0 ? target : surface))
			return;
		if (target != 0)
			WidgetGrabFocus(target);
		else
			_surface.GrabFocus();
	}

	internal static unsafe void SetActionEnabled(nint widget, string action, bool enabled)
	{
		var name = Utf8Dup(action);
		WidgetActionSetEnabled(widget, name, enabled ? 1 : 0);
		Free(name);
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_monitor.Changed -= OnChanged;
		_monitor.Dispose();
		foreach (var proxy in _nodes.Values.ToList())
			Destroy(proxy);
		if (WidgetGetParent(_layer) == _overlay)
			OverlayRemoveOverlay(_overlay, _layer);
		ObjectUnref(_layer);
	}
}

/// <summary>One proxy: the item it stands for, and what it last told GTK (so only changes are sent).</summary>
sealed unsafe class LinuxAccessibleNode
{
	readonly LinuxAccessibility _bridge;
	readonly Dictionary<int, object?> _properties = new();
	readonly Dictionary<int, object?> _states = new();
	readonly Dictionary<int, object?> _relations = new();
	readonly Dictionary<string, bool> _actions = new();
	byte* _textUtf8;
	ImpellerTextSelection? _selection;
	bool? _focusable;

	public LinuxAccessibleNode(LinuxAccessibility bridge, nint handle, nuint type, Gtk.AccessibleRole role, ImpellerSemanticNode node)
	{
		_bridge = bridge;
		Handle = handle;
		Type = type;
		Role = role;
		Node = node;
		Text = TextOf(node);
		_selection = node.TextSelection;
	}

	public nint Handle { get; }
	public nuint Type { get; }
	public Gtk.AccessibleRole Role { get; }
	public ImpellerSemanticNode Node { get; private set; }
	public LinuxAccessibleNode? Parent { get; set; }

	/// <summary>A text field's text as AT-SPI reads it (bullets for a password), kept until a change is announced.</summary>
	public string Text { get; private set; }

	bool IsTextField => Node.Role == ImpellerSemanticRole.TextField;

	public bool IsWritable => IsTextField && Node.Capabilities.HasFlag(ImpellerSemanticCapabilities.SetText) && Node.Enabled;

	static string TextOf(ImpellerSemanticNode node)
		=> node.Role != ImpellerSemanticRole.TextField ? "" : node.IsPassword ? new string('•', node.TextLength) : node.Value ?? "";

	public byte* TextUtf8
	{
		get
		{
			if (_textUtf8 is null)
				_textUtf8 = Utf8Dup(Text);
			return _textUtf8;
		}
	}

	void SetText(string text)
	{
		if (text == Text)
			return;
		if (_textUtf8 is not null)
			Free(_textUtf8);
		_textUtf8 = null;
		Text = text;
	}

	/// <summary>The bounds relative to the accessible parent (the parent item, or the layer over the scene).</summary>
	public Rect RelativeBounds
	{
		get
		{
			var b = Node.Bounds;
			var origin = Parent?.Node.Bounds.Location ?? Point.Zero;
			return new Rect(b.X - origin.X, b.Y - origin.Y, b.Width, b.Height);
		}
	}

	public bool PlatformState(Gtk.AccessiblePlatformState state) => state switch
	{
		Gtk.AccessiblePlatformState.Focusable => Node.IsFocusable,
		Gtk.AccessiblePlatformState.Focused => WidgetHasFocus(Handle) != 0,
		_ => false,
	};

	public uint CaretCharacters
	{
		get
		{
			var s = _selection ?? default;
			return (uint)LinuxA11yText.ToCharacters(Text, s.Start + s.Length);
		}
	}

	public (uint Start, uint Length)? SelectionCharacters
	{
		get
		{
			if (_selection is not { Length: > 0 } s)
				return null;
			var start = LinuxA11yText.ToCharacters(Text, s.Start);
			var end = LinuxA11yText.ToCharacters(Text, s.Start + s.Length);
			return ((uint)start, (uint)(end - start));
		}
	}

	/// <summary>Characters <paramref name="start"/> to <paramref name="end"/> as laid out, relative to the item's bounds.</summary>
	public Rect? RangeBounds(uint start, uint end)
	{
		if (ImpellerAccessibility.Text(_bridge.Root, Node.Id) is not { } text)
			return null;
		var s = LinuxA11yText.ToUtf16(Text, start);
		var e = LinuxA11yText.ToUtf16(Text, Math.Max(start, end));
		if (text.GetSemanticRangeBounds(s, e - s) is not { } r)
			return null;
		return new Rect(r.X - Node.Bounds.X, r.Y - Node.Bounds.Y, r.Width, r.Height);
	}

	public (int Start, int Length)? LineAt(int utf16)
	{
		if (ImpellerAccessibility.Text(_bridge.Root, Node.Id) is not { } text)
			return null;
		return text.GetSemanticLineRange(text.GetSemanticLine(utf16));
	}

	// ── Pushing the node to GTK ─────────────────────────────────────────────

	public void Update(ImpellerSemanticNode node)
	{
		Node = node;
		if (_focusable != node.IsFocusable)
		{
			_focusable = node.IsFocusable;
			WidgetSetFocusable(Handle, node.IsFocusable ? 1 : 0);
		}
		SetProperty(Gtk.AccessibleProperty.Label, node.Label.Length > 0 ? node.Label : null);
		SetProperty(Gtk.AccessibleProperty.Description, node.Hint);
		if (node.Role == ImpellerSemanticRole.TextField)
		{
			SetProperty(Gtk.AccessibleProperty.Placeholder, node.Placeholder);
			SetProperty(Gtk.AccessibleProperty.MultiLine, node.IsMultiline);
			SetProperty(Gtk.AccessibleProperty.ReadOnly, node.IsReadOnly || !node.Enabled);
		}
		if (node.Role == ImpellerSemanticRole.Header)
			SetProperty(Gtk.AccessibleProperty.Level, Math.Max(1, node.HeadingLevel));
		if (node.Range is { } range)
		{
			SetProperty(Gtk.AccessibleProperty.ValueMin, range.Minimum);
			SetProperty(Gtk.AccessibleProperty.ValueMax, range.Maximum);
			SetProperty(Gtk.AccessibleProperty.ValueNow, range.Current);
			SetProperty(Gtk.AccessibleProperty.ValueText, node.Value);
		}
		else if (node.Role != ImpellerSemanticRole.TextField && node.Value is { Length: > 0 } value && node.Value != node.Label)
		{
			SetProperty(Gtk.AccessibleProperty.ValueText, value);
		}
		if (node.Role == ImpellerSemanticRole.Stepper)
			SetProperty(Gtk.AccessibleProperty.ReadOnly, true);
		SetProperty(Gtk.AccessibleProperty.HasPopup, node.Capabilities.HasFlag(ImpellerSemanticCapabilities.ShowMenu) ? true : null);
		// "Boolean or undefined" states are collected as ints, like Selected.
		SetState(Gtk.AccessibleState.Expanded, node.Expanded is { } expanded ? (expanded ? 1 : 0) : null);
		SetState(Gtk.AccessibleState.Busy, node.IsBusy ? true : null);
		SetProperty(Gtk.AccessibleProperty.Required, node.IsRequired ? true : null);
		SetProperty(Gtk.AccessibleProperty.Modal, node.IsModal ? true : null);

		// Lists and grids: their size from the data (virtualized items included), each item's place in it. GTK's AT-SPI
		// backend exports these as the posinset / setsize / rowcount ... object attributes Orca reads ("3 of 200").
		var collection = node.Collection;
		SetRelation(Gtk.AccessibleRelation.RowCount, collection is { } rows && node.Role is ImpellerSemanticRole.Grid ? rows.RowCount : null);
		SetRelation(Gtk.AccessibleRelation.ColCount, collection is { } columns && node.Role is ImpellerSemanticRole.Grid ? columns.ColumnCount : null);
		var item = node.CollectionItem;
		var inGrid = item is { Row: >= 0 } && node.Role == ImpellerSemanticRole.Cell;
		SetRelation(Gtk.AccessibleRelation.PosInSet, item is { } p && !inGrid ? p.PositionInSet : null);
		SetRelation(Gtk.AccessibleRelation.SetSize, item is { } s && !inGrid ? s.SetSize : null);
		SetRelation(Gtk.AccessibleRelation.RowIndex, inGrid ? item!.Value.Row + 1 : null);
		SetRelation(Gtk.AccessibleRelation.ColIndex, inGrid && item!.Value.Column >= 0 ? item.Value.Column + 1 : null);

		SetState(Gtk.AccessibleState.Disabled, !node.Enabled);
		var toggles = node.Role is ImpellerSemanticRole.CheckBox or ImpellerSemanticRole.Switch or ImpellerSemanticRole.RadioButton;
		if (toggles)
			SetState(Gtk.AccessibleState.Checked, node.Checked == true ? 1 : 0);
		else if (node.Role == ImpellerSemanticRole.Button && node.Checked is { } pressed)
			SetState(Gtk.AccessibleState.Pressed, pressed ? 1 : 0);
		SetState(Gtk.AccessibleState.Selected, node.Selected is { } selected ? (selected ? 1 : 0) : null);

		var caps = node.Capabilities;
		SetAction("click", caps.HasFlag(ImpellerSemanticCapabilities.Activate) && node.Enabled);
		SetAction("increment", caps.HasFlag(ImpellerSemanticCapabilities.Increment) && node.Enabled);
		SetAction("decrement", caps.HasFlag(ImpellerSemanticCapabilities.Decrement) && node.Enabled);
		SetAction("showmenu", caps.HasFlag(ImpellerSemanticCapabilities.ShowMenu) && node.Enabled);
		SetAction("focus", caps.HasFlag(ImpellerSemanticCapabilities.Focus));
		SetAction("scroll-into-view", node.IsOffscreen);

		if (IsTextField)
			UpdateText(TextOf(node), node.TextSelection);
	}

	/// <summary>Announces a text change (removal before the text changes, insertion after, as GTK asks) and caret moves.</summary>
	void UpdateText(string text, ImpellerTextSelection? selection)
	{
		if (text != Text)
		{
			var old = Text;
			var prefix = 0;
			while (prefix < old.Length && prefix < text.Length && old[prefix] == text[prefix])
				prefix++;
			var suffix = 0;
			while (suffix < old.Length - prefix && suffix < text.Length - prefix && old[old.Length - 1 - suffix] == text[text.Length - 1 - suffix])
				suffix++;
			var start = (uint)LinuxA11yText.ToCharacters(old, prefix);
			if (old.Length - suffix > prefix)
				AccessibleTextUpdateContents(Handle, (int)Gtk.AccessibleTextContentChange.Remove, start, (uint)LinuxA11yText.ToCharacters(old, old.Length - suffix));
			SetText(text);
			if (text.Length - suffix > prefix)
				AccessibleTextUpdateContents(Handle, (int)Gtk.AccessibleTextContentChange.Insert, start, (uint)LinuxA11yText.ToCharacters(text, text.Length - suffix));
		}
		if (selection != _selection)
		{
			var anchorMoved = selection?.Start != _selection?.Start;
			_selection = selection;
			AccessibleTextUpdateCaretPosition(Handle);
			if (anchorMoved || selection is { Length: > 0 })
				AccessibleTextUpdateSelectionBound(Handle);
		}
	}

	void SetProperty(Gtk.AccessibleProperty property, object? value)
	{
		var key = (int)property;
		var had = _properties.TryGetValue(key, out var old);
		if (had && Equals(old, value))
			return;
		if (!had && value is null)
			return;
		_properties[key] = value;
		if (value is null)
		{
			AccessibleResetProperty(Handle, key);
			return;
		}
		GValue v = default;
		Fill(&v, value);
		AccessibleUpdatePropertyValue(Handle, 1, &key, &v);
		ValueUnset(&v);
	}

	/// <summary>Integer relations (positions and counts); null resets one.</summary>
	void SetRelation(Gtk.AccessibleRelation relation, int? value)
	{
		var key = (int)relation;
		var had = _relations.TryGetValue(key, out var old);
		if (had && Equals(old, value))
			return;
		if (!had && value is null)
			return;
		_relations[key] = value;
		if (value is not { } number)
		{
			AccessibleResetRelation(Handle, key);
			return;
		}
		GValue v = default;
		Fill(&v, number);
		AccessibleUpdateRelationValue(Handle, 1, &key, &v);
		ValueUnset(&v);
	}

	/// <summary>States: booleans as booleans; tristate / undefined-able ones as ints (GTK collects those with g_value_get_int).</summary>
	void SetState(Gtk.AccessibleState state, object? value)
	{
		var key = (int)state;
		var had = _states.TryGetValue(key, out var old);
		if (had && Equals(old, value))
			return;
		if (!had && value is null)
			return;
		_states[key] = value;
		if (value is null)
		{
			AccessibleResetState(Handle, key);
			return;
		}
		GValue v = default;
		Fill(&v, value);
		AccessibleUpdateStateValue(Handle, 1, &key, &v);
		ValueUnset(&v);
	}

	static void Fill(GValue* v, object value)
	{
		switch (value)
		{
			case string s:
				ValueInit(v, GTypeString);
				var utf8 = Utf8Dup(s);
				ValueSetString(v, utf8);
				Free(utf8);
				break;
			case bool b:
				ValueInit(v, GTypeBoolean);
				ValueSetBoolean(v, b ? 1 : 0);
				break;
			case int i:
				ValueInit(v, GTypeInt);
				ValueSetInt(v, i);
				break;
			case double d:
				ValueInit(v, GTypeDouble);
				ValueSetDouble(v, d);
				break;
		}
	}

	void SetAction(string action, bool enabled)
	{
		if (_actions.TryGetValue(action, out var old) && old == enabled)
			return;
		_actions[action] = enabled;
		LinuxAccessibility.SetActionEnabled(Handle, action, enabled);
	}

	// ── Requests from assistive technology ──────────────────────────────────

	public void DoAction(string name)
	{
		var action = name switch
		{
			"click" => ImpellerSemanticAction.Activate,
			"increment" => ImpellerSemanticAction.Increment,
			"decrement" => ImpellerSemanticAction.Decrement,
			"showmenu" => ImpellerSemanticAction.ShowMenu,
			"focus" => ImpellerSemanticAction.Focus,
			_ => ImpellerSemanticAction.ShowOnScreen,
		};
		var id = Node.Id;
		_bridge.Act(root => ImpellerAccessibility.Perform(root, id, action));
	}

	public bool SetValue(double value)
	{
		var current = _bridge.Current(Node.Id) ?? Node;
		return _bridge.Act(_ => ImpellerSemanticActions.SetValue(current, value));
	}

	/// <summary>Replaces the text; the change is announced now (the scene redraws a moment later).</summary>
	public void ReplaceText(string text)
	{
		if (!IsWritable)
			return;
		var id = Node.Id;
		if (_bridge.Act(root => ImpellerAccessibility.SetText(root, id, text)))
			UpdateText(text, new ImpellerTextSelection(text.Length, 0));
	}

	public int InsertText(string inserted, int position)
	{
		if (!IsWritable || Node.IsPassword)
			return position;
		var at = LinuxA11yText.ToUtf16(Text, Math.Max(0, position));
		ReplaceText(Text.Insert(at, inserted));
		return position + LinuxA11yText.CharCount(inserted);
	}

	public void DeleteText(int start, int end)
	{
		if (!IsWritable || Node.IsPassword)
			return;
		var s = LinuxA11yText.ToUtf16(Text, Math.Max(0, start));
		var e = end < 0 ? Text.Length : LinuxA11yText.ToUtf16(Text, end);
		if (e > s)
			ReplaceText(Text.Remove(s, e - s));
	}

	public void SetSelection(int start, int end)
	{
		var s = LinuxA11yText.ToUtf16(Text, Math.Max(0, Math.Min(start, end)));
		var e = LinuxA11yText.ToUtf16(Text, Math.Max(0, Math.Max(start, end)));
		var id = Node.Id;
		_bridge.Act(root => ImpellerAccessibility.SetSelection(root, id, s, e - s));
	}

	public void Release()
	{
		if (_textUtf8 is not null)
			Free(_textUtf8);
		_textUtf8 = null;
	}
}

/// <summary>The scene's roles as GTK accessible roles (which GTK maps to AT-SPI roles).</summary>
static class LinuxA11yRoles
{
	public static Gtk.AccessibleRole Role(ImpellerSemanticNode node) => node.Role switch
	{
		ImpellerSemanticRole.Text => Gtk.AccessibleRole.Label,
		ImpellerSemanticRole.Button => node.Checked is not null ? Gtk.AccessibleRole.ToggleButton : Gtk.AccessibleRole.Button,
		ImpellerSemanticRole.TextField => Gtk.AccessibleRole.TextBox,
		ImpellerSemanticRole.CheckBox => Gtk.AccessibleRole.Checkbox,
		ImpellerSemanticRole.Switch => Gtk.AccessibleRole.Switch,
		ImpellerSemanticRole.Slider => Gtk.AccessibleRole.Slider,
		ImpellerSemanticRole.ProgressBar => Gtk.AccessibleRole.ProgressBar,
		ImpellerSemanticRole.Image => Gtk.AccessibleRole.Img,
		ImpellerSemanticRole.Header => Gtk.AccessibleRole.Heading,
		ImpellerSemanticRole.Link => Gtk.AccessibleRole.Link,
		ImpellerSemanticRole.List => Gtk.AccessibleRole.List,
		ImpellerSemanticRole.Tab => Gtk.AccessibleRole.Tab,
		ImpellerSemanticRole.RadioButton => Gtk.AccessibleRole.Radio,
		ImpellerSemanticRole.Group or ImpellerSemanticRole.ScrollView => Landmark(node.Landmark) ?? Gtk.AccessibleRole.Group,
		ImpellerSemanticRole.Stepper => Gtk.AccessibleRole.SpinButton,
		ImpellerSemanticRole.MenuBar => Gtk.AccessibleRole.MenuBar,
		ImpellerSemanticRole.MenuItem => Gtk.AccessibleRole.MenuItem,
		ImpellerSemanticRole.ListItem => Gtk.AccessibleRole.ListItem,
		ImpellerSemanticRole.Grid => Gtk.AccessibleRole.Grid,
		ImpellerSemanticRole.Cell => Gtk.AccessibleRole.GridCell,
		ImpellerSemanticRole.Dialog => Gtk.AccessibleRole.Dialog,
		ImpellerSemanticRole.Alert => Gtk.AccessibleRole.AlertDialog,
		ImpellerSemanticRole.ComboBox => Gtk.AccessibleRole.ComboBox,
		ImpellerSemanticRole.Menu => Gtk.AccessibleRole.Menu,
		ImpellerSemanticRole.TabList => Gtk.AccessibleRole.TabList,
		ImpellerSemanticRole.Toolbar => Gtk.AccessibleRole.Toolbar,
		ImpellerSemanticRole.RadioGroup => Gtk.AccessibleRole.RadioGroup,
		_ => Gtk.AccessibleRole.Generic,
	};

	/// <summary>A group that marks a landmark reads as it (GTK exports these as AT-SPI landmark roles).</summary>
	static Gtk.AccessibleRole? Landmark(ImpellerLandmark landmark) => landmark switch
	{
		ImpellerLandmark.Navigation => Gtk.AccessibleRole.Navigation,
		ImpellerLandmark.Main => Gtk.AccessibleRole.Main,
		ImpellerLandmark.Search => Gtk.AccessibleRole.Search,
		ImpellerLandmark.Banner => Gtk.AccessibleRole.Banner,
		ImpellerLandmark.Region => Gtk.AccessibleRole.Region,
		_ => null,
	};
}
