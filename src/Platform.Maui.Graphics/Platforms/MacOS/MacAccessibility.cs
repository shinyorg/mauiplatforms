using AppKit;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using ObjCRuntime;

namespace Microsoft.Maui.Platform.MauiGraphics.MacOS;

/// <summary>
/// VoiceOver on the Mac: the window's drawn scene exposed through NSAccessibility. The Metal view's accessibility
/// children are one <see cref="MacAccessibilityElement"/> per item of the scene's semantics tree
/// (<see cref="MgAccessibility"/>), kept by id so VoiceOver's place survives updates; their frames follow the
/// window. Once an assistive app has asked for the tree, changes are posted as NSAccessibility notifications (layout,
/// value, focus, selected text).
/// </summary>
sealed class MacAccessibility : IDisposable
{
	static readonly NSString LayoutChanged = new("AXLayoutChanged");
	static readonly NSString ValueChanged = new("AXValueChanged");
	static readonly NSString FocusedChanged = new("AXFocusedUIElementChanged");
	static readonly NSString SelectedTextChanged = new("AXSelectedTextChanged");
	static readonly NSString ElementDestroyed = new("AXUIElementDestroyed");
	static readonly NSString TitleChanged = new("AXTitleChanged");

	readonly NSView _view;
	readonly MgSemanticsMonitor _monitor;
	readonly Dictionary<string, MacAccessibilityElement> _elements = new();
	IReadOnlyList<MgSemanticNode>? _synced;
	NSObject[] _children = [];

	public MacAccessibility(NSView view, MgRoot root)
	{
		_view = view;
		_monitor = new MgSemanticsMonitor(root, MgSemanticsOptions.Flat);
		_monitor.Changed += OnChanged;
		_monitor.Requested += OnRequested;
	}

	internal NSView View => _view;

	internal MgRoot Root => _monitor.Root;

	/// <summary>The items, in reading order: asking for them turns change notifications on.</summary>
	public NSObject[] Children
	{
		get
		{
			_monitor.IsActive = true;
			Sync();
			return _children;
		}
	}

	/// <summary>The item at a point in screen coordinates (the topmost one: overlays draw last), or null.</summary>
	public NSObject? HitTest(CGPoint screenPoint)
	{
		_monitor.IsActive = true;
		Sync();
		var point = FromScreen(screenPoint);
		var hit = MgSemanticActions.HitTest(_monitor.Nodes.Where(n => !n.IsOffscreen).ToList(), point);
		return hit is null ? null : _elements.GetValueOrDefault(hit.Id);
	}

	/// <summary>The item holding the scene's keyboard focus, or null.</summary>
	public NSObject? Focused
	{
		get
		{
			Sync();
			var focused = _monitor.Nodes.FirstOrDefault(n => n.IsFocused);
			return focused is null ? null : _elements.GetValueOrDefault(focused.Id);
		}
	}

	internal MgSemanticNode? Current(string id) => _monitor[id];

	/// <summary>Runs a bridge action on the scene, then reads the tree again next time it is asked for.</summary>
	internal bool Act(Func<MgRoot, bool> action)
	{
		var done = action(_monitor.Root);
		_monitor.Invalidate();
		return done;
	}

	void Sync()
	{
		var nodes = _monitor.Nodes;
		if (ReferenceEquals(nodes, _synced))
			return;
		_synced = nodes;
		var ids = new HashSet<string>(nodes.Count);
		var children = new List<NSObject>(nodes.Count + 1);
		// The items are flat here (hierarchy is the macOS bridge's next step): containers that only structure the
		// tree (an unnamed list, tab list or toolbar) stay out, as they did before the core emitted them.
		foreach (var node in nodes.Where(n => !MgAccessibility.IsStructural(n)))
		{
			ids.Add(node.Id);
			if (!_elements.TryGetValue(node.Id, out var element))
			{
				element = new MacAccessibilityElement(this, node);
				_elements[node.Id] = element;
			}
			element.Node = node;
			children.Add(element);
		}
		foreach (var stale in _elements.Keys.Where(id => !ids.Contains(id)).ToList())
		{
			var element = _elements[stale];
			_elements.Remove(stale);
			NSAccessibility.PostNotification(element, ElementDestroyed);
		}
		_children = children.ToArray();
	}

	void OnChanged(object? sender, MgSemanticChanges changes)
	{
		Sync();
		if (changes.StructureChanged || changes.ScreenChanged)
			NSAccessibility.PostNotification(_view, LayoutChanged);
		const MgSemanticChangeKind valueKinds = MgSemanticChangeKind.Value | MgSemanticChangeKind.State | MgSemanticChangeKind.Range;
		foreach (var change in changes.Nodes.Where(c => _elements.ContainsKey(c.Node.Id)))
		{
			var element = _elements[change.Node.Id];
			// One notification per kind of change: the value (and state) for value changes, the title for name changes.
			if ((change.Kind & valueKinds) != 0)
				NSAccessibility.PostNotification(element, ValueChanged);
			if (change.Kind.HasFlag(MgSemanticChangeKind.Name))
				NSAccessibility.PostNotification(element, TitleChanged);
			if (change.Kind.HasFlag(MgSemanticChangeKind.TextSelection) && change.Node.TextSelection is not null)
				NSAccessibility.PostNotification(element, SelectedTextChanged);
			// VoiceOver only speaks value changes of the item it is on: a live region's update is announced.
			if (change.Kind.HasFlag(MgSemanticChangeKind.LiveRegion))
				Announce(LiveText(change.Node), change.Node.LiveSetting);
		}
		if (changes.FocusChanged)
		{
			var focused = changes.Focused is { } f ? _elements.GetValueOrDefault(f.Id) : null;
			// Nothing focused in the scene: the window has it, as with native views.
			NSAccessibility.PostNotification((NSObject?)focused ?? (NSObject?)_view.Window ?? _view, FocusedChanged);
		}
	}

	static string LiveText(MgSemanticNode node)
		=> node.Value is { Length: > 0 } value && value != node.Label ? $"{node.Label}, {value}" : node.Label;

	/// <summary>The app's requests: announcements (SemanticScreenReader.Announce) and moving VoiceOver's cursor (SetSemanticFocus).</summary>
	void OnRequested(object? sender, MgSemanticRequest request)
	{
		switch (request.Kind)
		{
			case MgSemanticRequestKind.Announce when request.Text is { Length: > 0 } text:
				Announce(text, request.Politeness);
				request.Handled = true;
				break;
			case MgSemanticRequestKind.MoveAccessibilityFocus when request.NodeId is { } id:
				Sync();
				if (_elements.GetValueOrDefault(id) is { } element)
				{
					// A layout change naming the element moves VoiceOver's cursor to it.
					var info = new NSDictionary(new NSString("AXUIElementsKey"), NSArray.FromObjects(element));
					NSAccessibility.PostNotification(_view, LayoutChanged, info);
					request.Handled = true;
				}
				break;
		}
	}

	static void Announce(string text, MgLiveSetting politeness)
	{
		if (string.IsNullOrEmpty(text))
			return;
		// NSAccessibilityPriorityHigh (90) interrupts; medium (50) waits its turn.
		var info = NSDictionary.FromObjectsAndKeys(
			[new NSString(text), NSNumber.FromInt32(politeness == MgLiveSetting.Assertive ? 90 : 50)],
			[new NSString("AXAnnouncementKey"), new NSString("AXPriorityKey")]);
		NSAccessibility.PostNotification(NSApplication.SharedApplication, new NSString("AXAnnouncementRequested"), info);
	}

	/// <summary>A rectangle in the scene (window units) in screen coordinates (bottom-left origin), as NSAccessibility wants frames.</summary>
	internal CGRect ToScreen(Rect rect)
	{
		if (_view.Window is not { } window)
			return CGRect.Empty;
		var inWindow = _view.ConvertRectToView(new CGRect(rect.X, rect.Y, rect.Width, rect.Height), null);
		return window.ConvertRectToScreen(inWindow);
	}

	Point FromScreen(CGPoint screenPoint)
	{
		if (_view.Window is not { } window)
			return new Point(-1, -1);
		var inWindow = window.ConvertPointFromScreen(screenPoint);
		var inView = _view.ConvertPointFromView(inWindow, null);
		return new Point(inView.X, inView.Y);
	}

	public void Dispose()
	{
		_monitor.Changed -= OnChanged;
		_monitor.Requested -= OnRequested;
		_monitor.Dispose();
		_elements.Clear();
		_children = [];
	}
}

/// <summary>One item of the drawn scene as VoiceOver sees it: role, label, value, frame, actions and text editing.</summary>
sealed class MacAccessibilityElement : NSAccessibilityElement
{
	readonly MacAccessibility _bridge;

	public MacAccessibilityElement(MacAccessibility bridge, MgSemanticNode node)
	{
		_bridge = bridge;
		Node = node;
	}

	public MgSemanticNode Node { get; set; }

	/// <summary>The item as the scene has it now (an action may have changed it since the last sync).</summary>
	MgSemanticNode Fresh => _bridge.Current(Node.Id) ?? Node;

	bool IsText => Node.Role == MgSemanticRole.TextField;

	public override bool AccessibilityElement { get => true; set { } }

	public override NSObject? AccessibilityParent { get => _bridge.View; set { } }

	public override CGRect AccessibilityFrame { get => _bridge.ToScreen(Fresh.Bounds); set { } }

	public override string? AccessibilityRole
	{
		get => Node.Role switch
		{
			MgSemanticRole.Button => NSAccessibilityRoles.ButtonRole,
			MgSemanticRole.TextField => Node.IsMultiline ? NSAccessibilityRoles.TextAreaRole : NSAccessibilityRoles.TextFieldRole,
			MgSemanticRole.CheckBox or MgSemanticRole.Switch => NSAccessibilityRoles.CheckBoxRole,
			MgSemanticRole.RadioButton or MgSemanticRole.Tab => NSAccessibilityRoles.RadioButtonRole,
			MgSemanticRole.Slider => NSAccessibilityRoles.SliderRole,
			MgSemanticRole.Stepper => NSAccessibilityRoles.IncrementorRole,
			MgSemanticRole.ProgressBar => NSAccessibilityRoles.ProgressIndicatorRole,
			MgSemanticRole.Image => NSAccessibilityRoles.ImageRole,
			MgSemanticRole.Header => NSAccessibilityRoles.HeadingRole,
			MgSemanticRole.Link => NSAccessibilityRoles.LinkRole,
			MgSemanticRole.List => NSAccessibilityRoles.ListRole,
			MgSemanticRole.Grid => NSAccessibilityRoles.GridRole,
			MgSemanticRole.ComboBox => NSAccessibilityRoles.PopUpButtonRole,
			MgSemanticRole.Group or MgSemanticRole.ScrollView or MgSemanticRole.Dialog or MgSemanticRole.Alert or MgSemanticRole.Toolbar
				or MgSemanticRole.TabList or MgSemanticRole.RadioGroup or MgSemanticRole.Menu => NSAccessibilityRoles.GroupRole,
			// A list item or cell reads its merged texts; it presses when it selects.
			MgSemanticRole.ListItem or MgSemanticRole.Cell when Node.Capabilities.HasFlag(MgSemanticCapabilities.Activate) => NSAccessibilityRoles.ButtonRole,
			MgSemanticRole.MenuBar => "AXMenuBar",
			MgSemanticRole.MenuItem => NSAccessibilityRoles.MenuItemRole,
			_ => NSAccessibilityRoles.StaticTextRole,
		};
		set { }
	}

	public override string? AccessibilitySubrole
	{
		get => Node.Role switch
		{
			MgSemanticRole.Switch => "AXSwitch",
			MgSemanticRole.Tab => "AXTabButton",
			MgSemanticRole.TextField when Node.IsPassword => "AXSecureTextField",
			MgSemanticRole.Dialog or MgSemanticRole.Alert => "AXDialog",
			_ => null,
		};
		set { }
	}

	public override string? AccessibilityRoleDescription
	{
		get => Node.Role switch
		{
			MgSemanticRole.Switch => "switch",
			MgSemanticRole.Tab => "tab",
			MgSemanticRole.Stepper => "stepper",
			_ => NSAccessibility.GetRoleDescription(new NSString(AccessibilityRole ?? ""), AccessibilitySubrole is { } subrole ? new NSString(subrole) : null),
		};
		set { }
	}

	// Static text and headings read their text as the value, as AppKit's labels do; everything else is described by its label.
	public override string? AccessibilityLabel
	{
		get => Node.Role is MgSemanticRole.Text ? null : Fresh.Label;
		set { }
	}

	public override string? AccessibilityTitle
	{
		get => Node.Role is MgSemanticRole.Button or MgSemanticRole.MenuItem or MgSemanticRole.CheckBox or MgSemanticRole.RadioButton or MgSemanticRole.Tab or MgSemanticRole.Link
			or MgSemanticRole.ComboBox ? Fresh.Label : null;
		set { }
	}

	public override string? AccessibilityHelp { get => Node.Hint; set { } }

	public override string? AccessibilityIdentifier { get => Node.AutomationId; set { } }

	public override string? AccessibilityPlaceholderValue { get => IsText ? Node.Placeholder : null; set { } }

	public override bool AccessibilityEnabled { get => Fresh.Enabled; set { } }

	public override bool AccessibilitySelected { get => Fresh.Selected == true; set { } }

	public override bool AccessibilityFocused
	{
		get => Fresh.IsFocused;
		set
		{
			if (value)
				_bridge.Act(root => MgAccessibility.Perform(root, Node.Id, MgSemanticAction.Focus));
		}
	}

	public override NSObject? AccessibilityValue
	{
		get
		{
			var node = Fresh;
			return node.Role switch
			{
				MgSemanticRole.TextField => new NSString(node.IsPassword ? new string('•', TextLength(node)) : node.Value ?? ""),
				MgSemanticRole.Text => new NSString(node.Label),
				MgSemanticRole.Header => NSNumber.FromInt32(node.HeadingLevel > 0 ? node.HeadingLevel : 1),
				MgSemanticRole.CheckBox or MgSemanticRole.Switch or MgSemanticRole.RadioButton => NSNumber.FromInt32(node.Checked == true ? 1 : 0),
				MgSemanticRole.Tab or MgSemanticRole.MenuItem => node.Selected is { } selected ? NSNumber.FromInt32(selected ? 1 : 0) : null,
				MgSemanticRole.Slider or MgSemanticRole.ProgressBar => Number(node),
				_ => node.Value is { } value ? new NSString(value) : null,
			};
		}
		set
		{
			if (IsText && value is not null)
				_bridge.Act(root => MgAccessibility.SetText(root, Node.Id, value.ToString()));
		}
	}

	public override string? AccessibilityValueDescription
	{
		get => Node.Role is MgSemanticRole.Slider or MgSemanticRole.Stepper or MgSemanticRole.ProgressBar ? Fresh.Value : null;
		set { }
	}

	public override NSObject? AccessibilityMinValue { get => Ranged ? NSNumber.FromDouble(0) : null; set { } }

	public override NSObject? AccessibilityMaxValue { get => Ranged ? NSNumber.FromDouble(100) : null; set { } }

	bool Ranged => Node.Role is MgSemanticRole.Slider or MgSemanticRole.ProgressBar && Node.RangeFraction is not null;

	/// <summary>Ranged values as a percentage of their range (min 0, max 100), so VoiceOver can say how far along they are.</summary>
	static NSObject? Number(MgSemanticNode node)
	{
		if (node.RangeFraction is { } fraction)
			return NSNumber.FromDouble(Math.Round(fraction * 100, 2));
		return node.Value is { } value ? new NSString(value) : null;
	}

	static int TextLength(MgSemanticNode node) => node.TextLength;

	// ── Actions ─────────────────────────────────────────────────────────────

	public override bool AccessibilityPerformPress() => Perform(MgSemanticAction.Activate);

	public override bool AccessibilityPerformIncrement() => Perform(MgSemanticAction.Increment);

	public override bool AccessibilityPerformDecrement() => Perform(MgSemanticAction.Decrement);

	public override bool AccessibilityPerformShowMenu() => Perform(MgSemanticAction.ShowMenu);

	bool Perform(MgSemanticAction action) => _bridge.Act(root => MgAccessibility.Perform(root, Node.Id, action));

	/// <summary>
	/// The legacy action entry point, which AppKit still uses for AXScrollToVisible (VoiceOver moving to an item scrolled
	/// out of view): scroll it in. The other actions go to their accessibilityPerform* methods above.
	/// </summary>
	[Export("accessibilityPerformAction:")]
	public void PerformLegacyAction(NSString action)
	{
		switch (action.ToString())
		{
			case "AXScrollToVisible":
				Perform(MgSemanticAction.ShowOnScreen);
				break;
			case "AXPress":
				AccessibilityPerformPress();
				break;
			case "AXIncrement":
				AccessibilityPerformIncrement();
				break;
			case "AXDecrement":
				AccessibilityPerformDecrement();
				break;
			case "AXShowMenu":
				AccessibilityPerformShowMenu();
				break;
		}
	}

	public override bool IsAccessibilitySelectorAllowed(Selector selector)
	{
		var actions = Node.Capabilities;
		return selector.Name switch
		{
			"accessibilityPerformPress" => actions.HasFlag(MgSemanticCapabilities.Activate),
			"accessibilityPerformIncrement" => actions.HasFlag(MgSemanticCapabilities.Increment),
			"accessibilityPerformDecrement" => actions.HasFlag(MgSemanticCapabilities.Decrement),
			"accessibilityPerformShowMenu" => actions.HasFlag(MgSemanticCapabilities.ShowMenu),
			"setAccessibilityValue:" => actions.HasFlag(MgSemanticCapabilities.SetText),
			"setAccessibilitySelectedTextRange:" => IsText,
			"setAccessibilityFocused:" => actions.HasFlag(MgSemanticCapabilities.Focus),
			_ => base.IsAccessibilitySelectorAllowed(selector),
		};
	}

	// ── Text fields: VoiceOver reads by character, word and line, and moves the caret ──

	public override nint AccessibilityNumberOfCharacters { get => IsText ? TextLength(Fresh) : 0; set { } }

	public override NSRange AccessibilitySelectedTextRange
	{
		get => IsText && Fresh.TextSelection is { } selection ? new NSRange(selection.Start, selection.Length) : new NSRange(0, 0);
		set
		{
			if (IsText)
				_bridge.Act(root => MgAccessibility.SetSelection(root, Node.Id, (int)value.Location, (int)value.Length));
		}
	}

	public override string? AccessibilitySelectedText
	{
		get
		{
			if (!IsText || Fresh is not { TextSelection: { } selection, IsPassword: false, Value: { } text })
				return null;
			var start = Math.Clamp(selection.Start, 0, text.Length);
			return text.Substring(start, Math.Clamp(selection.Length, 0, text.Length - start));
		}
		set { }
	}

	public override NSRange AccessibilityVisibleCharacterRange { get => new(0, IsText ? TextLength(Fresh) : 0); set { } }

	public override nint AccessibilityInsertionPointLineNumber
	{
		get => IsText && Fresh.TextSelection is { } selection ? (MgAccessibility.Text(_bridge.Root, Node.Id)?.GetSemanticLine(selection.Start + selection.Length) ?? 0) : 0;
		set { }
	}

	public override string? GetAccessibilityString(NSRange range)
	{
		if (!IsText || Fresh is not { IsPassword: false, Value: { } text })
			return null;
		var start = (int)Math.Clamp(range.Location, 0, text.Length);
		return text.Substring(start, (int)Math.Clamp(range.Length, 0, text.Length - start));
	}

	public override NSAttributedString? GetAccessibilityAttributedString(NSRange range)
		=> GetAccessibilityString(range) is { } text ? new NSAttributedString(text) : null;

	public override CGRect GetAccessibilityFrame(NSRange range)
	{
		if (!IsText || MgAccessibility.Text(_bridge.Root, Node.Id)?.GetSemanticRangeBounds((int)range.Location, (int)range.Length) is not { } bounds)
			return AccessibilityFrame;
		return _bridge.ToScreen(bounds);
	}

	public override nint GetAccessibilityLine(nint index)
		=> IsText ? MgAccessibility.Text(_bridge.Root, Node.Id)?.GetSemanticLine((int)index) ?? 0 : 0;

	public override NSRange GetAccessibilityRangeForLine(nint line)
	{
		if (!IsText || MgAccessibility.Text(_bridge.Root, Node.Id) is not { } text)
			return new NSRange(0, 0);
		var (start, length) = text.GetSemanticLineRange((int)line);
		return new NSRange(start, length);
	}

	public override NSRange GetAccessibilityRange(nint index)
		=> IsText && index >= 0 && index < TextLength(Fresh) ? new NSRange(index, 1) : new NSRange(NSRange.NotFound, 0);
}
