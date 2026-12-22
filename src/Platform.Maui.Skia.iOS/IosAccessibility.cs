using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// VoiceOver (and XCUITest, which reads the same tree) on iOS: the window's drawn scene exposed through
/// UIAccessibility. The Metal view is an accessibility container whose elements are one
/// <see cref="IosAccessibilityElement"/> per item of the scene's semantics tree (<see cref="SkiaAccessibility"/>),
/// kept by id so VoiceOver's place survives updates. Content scrolled out of view is included, so swiping to it
/// scrolls it in. Once assistive technology has asked for the elements, changes are posted (layout and screen
/// changed).
/// </summary>
sealed class IosAccessibility : IDisposable
{
	readonly UIView _view;
	readonly IosSkiaWindowHost _host;
	readonly SkiaSemanticsMonitor _monitor;
	readonly Dictionary<string, IosAccessibilityElement> _elements = new();
	readonly Dictionary<string, IosAccessibilityContainer> _containers = new();
	IReadOnlyList<SkiaSemanticNode>? _synced;
	NSObject[] _items = [];
	IosAccessibilityElement? _first;

	public IosAccessibility(UIView view, IosSkiaWindowHost host, SkiaRoot root)
	{
		_view = view;
		_host = host;
		_monitor = new SkiaSemanticsMonitor(root, SkiaSemanticsOptions.Flat);
		_monitor.Changed += OnChanged;
		_monitor.Requested += OnRequested;
	}

	internal UIView View => _view;

	internal SkiaRoot Root => _monitor.Root;

	/// <summary>The container's elements, in reading order: asking for them turns change notifications on.</summary>
	public NSObject[] Elements(IEnumerable<UIView> nativeViews)
	{
		_monitor.IsActive = true;
		Sync();
		var native = nativeViews.ToArray();
		return native.Length == 0 ? _items : [.. _items, .. native];
	}

	internal SkiaSemanticNode? Current(string id) => _monitor[id];

	/// <summary>Runs a bridge action on the scene, then reads the tree again next time it is asked for.</summary>
	internal bool Act(Func<SkiaRoot, bool> action)
	{
		var done = action(_monitor.Root);
		_monitor.Invalidate();
		return done;
	}

	/// <summary>A rectangle in the scene (window units) in screen coordinates, as UIAccessibility wants frames.</summary>
	internal CGRect ToScreen(Rect rect)
	{
		var insets = _host.ContentInsets;
		var inView = new CGRect(rect.X + insets.Left, rect.Y + insets.Top, rect.Width, rect.Height);
		return _view.Window is null ? inView : UIAccessibility.ConvertFrameToScreenCoordinates(inView, _view);
	}

	void Sync()
	{
		var nodes = _monitor.Nodes;
		if (ReferenceEquals(nodes, _synced))
			return;
		_synced = nodes;
		// Nested as the tree is: a list, dialog, tab bar or labeled group is a container (VoiceOver says "list start",
		// reads the group's name on the way in, and the rotor can jump between containers) holding its items. Containers
		// that only structure the tree stay out and their items move up to the nearest container that is kept.
		var nested = SkiaAccessibility.Nest(nodes);
		var elementIds = new HashSet<string>(nested.Count);
		var containerIds = new HashSet<string>();
		var contents = new Dictionary<string, List<NSObject>>();
		var top = new List<NSObject>();
		_first = null;
		foreach (var (node, parentId, hasChildren) in nested)
		{
			var parent = parentId is null ? null : _containers.GetValueOrDefault(parentId);
			var list = parent is null ? top : contents[parent.Node.Id];
			IosAccessibilityContainer? container = null;
			if (hasChildren)
			{
				containerIds.Add(node.Id);
				if (!_containers.TryGetValue(node.Id, out container))
				{
					container = new IosAccessibilityContainer(this, node);
					_containers[node.Id] = container;
				}
				container.Node = node;
				container.AccessibilityContainer = (NSObject?)parent ?? _view;
				contents[node.Id] = new List<NSObject>();
				list.Add(container);
			}
			// A container is no element of its own: an item that holds others but also reads or acts (a row with a
			// button in it, a tappable card) is the first element inside its container.
			if (container is null || ReadsOnItsOwn(node))
			{
				elementIds.Add(node.Id);
				if (!_elements.TryGetValue(node.Id, out var element))
				{
					element = new IosAccessibilityElement(this, node);
					_elements[node.Id] = element;
				}
				element.Node = node;
				element.AccessibilityContainer = (NSObject?)container ?? (NSObject?)parent ?? _view;
				(container is null ? list : contents[node.Id]).Add(element);
				_first ??= element;
			}
		}
		foreach (var stale in _elements.Keys.Where(id => !elementIds.Contains(id)).ToList())
			_elements.Remove(stale);
		foreach (var stale in _containers.Keys.Where(id => !containerIds.Contains(id)).ToList())
			_containers.Remove(stale);
		foreach (var container in _containers.Values)
			container.Items = contents[container.Node.Id].ToArray();
		_items = top.ToArray();
	}

	/// <summary>Whether a node that holds others still needs an element of its own: it acts, or it isn't just a container.</summary>
	static bool ReadsOnItsOwn(SkiaSemanticNode node)
		=> node.Capabilities.HasFlag(SkiaSemanticCapabilities.Activate) || node.CustomActions.Count > 0
			|| (!SkiaAccessibility.IsContainer(node.Role) && node.Label.Length > 0);

	void OnChanged(object? sender, SkiaSemanticChanges changes)
	{
		Sync();
		// VoiceOver has no live regions: a live region's update is announced.
		foreach (var change in changes.Nodes.Where(c => c.Kind.HasFlag(SkiaSemanticChangeKind.LiveRegion)))
			Announce(change.Node.Value is { Length: > 0 } value && value != change.Node.Label ? $"{change.Node.Label}, {value}" : change.Node.Label);
		var focused = changes.Focused is { } f ? _elements.GetValueOrDefault(f.Id) : null;
		if (changes.ScreenChanged)
		{
			// A dialog or modal page opened or closed: VoiceOver starts over on it (the first item, or the field taking focus).
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, (NSObject?)focused ?? _first);
			return;
		}
		// Keyboard focus moved to a text field (the app focused it, or Tab): VoiceOver follows it, as with native fields.
		if (changes.FocusChanged && focused is { Node.Role: SkiaSemanticRole.TextField })
		{
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, focused);
			return;
		}
		if (changes.StructureChanged)
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, null);
	}

	/// <summary>The app's requests: announcements (SemanticScreenReader.Announce) and moving VoiceOver's cursor (SetSemanticFocus).</summary>
	void OnRequested(object? sender, SkiaSemanticRequest request)
	{
		switch (request.Kind)
		{
			case SkiaSemanticRequestKind.Announce when request.Text is { Length: > 0 } text:
				Announce(text);
				request.Handled = true;
				break;
			case SkiaSemanticRequestKind.MoveAccessibilityFocus when request.NodeId is { } id:
				Sync();
				if (_elements.GetValueOrDefault(id) is { } element)
				{
					UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, element);
					request.Handled = true;
				}
				break;
		}
	}

	static void Announce(string text)
	{
		if (!string.IsNullOrEmpty(text))
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
	}

	public void Dispose()
	{
		_monitor.Changed -= OnChanged;
		_monitor.Requested -= OnRequested;
		_monitor.Dispose();
		_elements.Clear();
		_containers.Clear();
		_items = [];
		_first = null;
	}
}

/// <summary>
/// A list, dialog, tab bar, radio group, menu, toolbar or labeled group of the drawn scene: a UIAccessibility container
/// holding its items, so VoiceOver announces where a list starts and ends, reads a group's name on the way in, and the
/// rotor's "containers" moves between them.
/// </summary>
sealed class IosAccessibilityContainer : UIAccessibilityElement
{
	readonly IosAccessibility _bridge;

	public IosAccessibilityContainer(IosAccessibility bridge, SkiaSemanticNode node) : base(bridge.View)
	{
		_bridge = bridge;
		Node = node;
	}

	public SkiaSemanticNode Node { get; set; }

	/// <summary>The items inside, in reading order (elements and nested containers).</summary>
	public NSObject[] Items { get; set; } = [];

	public override bool IsAccessibilityElement { get => false; set { } }

	public override CGRect AccessibilityFrame { get => _bridge.ToScreen((_bridge.Current(Node.Id) ?? Node).Bounds); set { } }

	public override string? AccessibilityLabel { get => Node.Label.Length > 0 ? Node.Label : null; set { } }

	public override string? AccessibilityIdentifier { get => Node.AutomationId; set { } }

	[Export("accessibilityElements")]
	public NSObject[] ContainerElements => Items;

	[Export("accessibilityContainerType")]
	public UIAccessibilityContainerType ContainerType => Node.Role switch
	{
		SkiaSemanticRole.List or SkiaSemanticRole.Grid => UIAccessibilityContainerType.List,
		_ when Node.Landmark != SkiaLandmark.None => UIAccessibilityContainerType.Landmark,
		_ => UIAccessibilityContainerType.SemanticGroup,
	};

	/// <summary>A dialog keeps VoiceOver inside it.</summary>
	[Export("accessibilityViewIsModal")]
	public bool ViewIsModal => Node.IsModal;

	/// <summary>Scroll-to-visible for an item inside (see <see cref="IosAccessibilityElement.AccessibilityScrollToVisible"/>).</summary>
	[Export("accessibilityScrollToVisibleWithChild:")]
	public bool AccessibilityScrollToVisible(NSObject child) => child is IosAccessibilityElement element && element.AccessibilityScrollToVisible();
}

/// <summary>One item of the drawn scene as VoiceOver sees it: label, value, traits, frame and actions.</summary>
sealed class IosAccessibilityElement : UIAccessibilityElement
{
	static ulong? s_textFieldTraits;
	static ulong? s_secureTextFieldTraits;

	readonly IosAccessibility _bridge;

	public IosAccessibilityElement(IosAccessibility bridge, SkiaSemanticNode node) : base(bridge.View)
	{
		_bridge = bridge;
		Node = node;
	}

	public SkiaSemanticNode Node { get; set; }

	/// <summary>The item as the scene has it now (an action may have changed it since the last sync).</summary>
	SkiaSemanticNode Fresh => _bridge.Current(Node.Id) ?? Node;

	public override bool IsAccessibilityElement { get => true; set { } }

	public override CGRect AccessibilityFrame { get => _bridge.ToScreen(Fresh.Bounds); set { } }

	public override string? AccessibilityIdentifier { get => Node.AutomationId; set { } }

	public override string? AccessibilityLabel
	{
		get
		{
			var node = Fresh;
			// A field's label falls back to its placeholder; VoiceOver reads the placeholder itself when the field is empty.
			return node.Label;
		}
		set { }
	}

	public override string? AccessibilityHint { get => Node.Hint; set { } }

	public override string? AccessibilityValue
	{
		get
		{
			var node = Fresh;
			return node.Role switch
			{
				SkiaSemanticRole.TextField => node.IsPassword ? new string('•', node.TextLength) : node.Value,
				SkiaSemanticRole.CheckBox or SkiaSemanticRole.Switch => node.Checked == true ? "1" : "0",
				SkiaSemanticRole.Header or SkiaSemanticRole.Text or SkiaSemanticRole.Image => null,
				_ => node.Value,
			};
		}
		set { }
	}

	public override ulong AccessibilityTraits
	{
		get
		{
			var node = Fresh;
			var traits = node.Role switch
			{
				SkiaSemanticRole.Button or SkiaSemanticRole.MenuItem or SkiaSemanticRole.ComboBox => UIAccessibilityTrait.Button,
				// A list item or cell reads its merged texts, as a button when it selects.
				SkiaSemanticRole.ListItem or SkiaSemanticRole.Cell when node.Capabilities.HasFlag(SkiaSemanticCapabilities.Activate) => UIAccessibilityTrait.Button,
				SkiaSemanticRole.CheckBox or SkiaSemanticRole.Switch => UIAccessibilityTrait.Button,
				SkiaSemanticRole.RadioButton or SkiaSemanticRole.Tab => UIAccessibilityTrait.Button | (node.Checked == true || node.Selected == true ? UIAccessibilityTrait.Selected : 0),
				SkiaSemanticRole.Link => UIAccessibilityTrait.Link,
				SkiaSemanticRole.Image => UIAccessibilityTrait.Image,
				SkiaSemanticRole.Header => UIAccessibilityTrait.Header,
				SkiaSemanticRole.Slider or SkiaSemanticRole.Stepper => UIAccessibilityTrait.Adjustable,
				SkiaSemanticRole.ProgressBar => UIAccessibilityTrait.UpdatesFrequently,
				SkiaSemanticRole.TextField => UIAccessibilityTrait.None,
				SkiaSemanticRole.Group or SkiaSemanticRole.List or SkiaSemanticRole.MenuBar or SkiaSemanticRole.ScrollView or SkiaSemanticRole.Grid
					or SkiaSemanticRole.Dialog or SkiaSemanticRole.Alert or SkiaSemanticRole.Toolbar or SkiaSemanticRole.TabList or SkiaSemanticRole.Menu
					or SkiaSemanticRole.RadioGroup => UIAccessibilityTrait.None,
				_ => UIAccessibilityTrait.StaticText,
			};
			if (node.Selected == true)
				traits |= UIAccessibilityTrait.Selected;
			if (!node.Enabled)
				traits |= UIAccessibilityTrait.NotEnabled;
			var value = (ulong)traits;
			if (node.Role is SkiaSemanticRole.CheckBox or SkiaSemanticRole.Switch && OperatingSystem.IsIOSVersionAtLeast(17))
				value |= UIAccessibilityTraits.ToggleButton.GetConstantValue() ?? 0;
			if (node.Role == SkiaSemanticRole.TextField)
				value |= node.IsPassword ? SecureTextFieldTraits : TextFieldTraits;
			// Being edited (the scene's focused field, the keyboard typing into it): what a first-responder UITextField
			// adds, and what tells VoiceOver and XCUITest the field has keyboard focus.
			if (node.Role == SkiaSemanticRole.TextField && node.IsFocused && _bridge.Root.IsTextInputFocused)
				value |= IsEditingTrait;
			return value;
		}
		set { }
	}

	/// <summary>
	/// What a UITextField reports: UIKit's text entry trait isn't public, so it is borrowed from a field that is never
	/// shown. VoiceOver then treats the item as a text field ("text field, double tap to edit") and UI tests as one.
	/// </summary>
	/// <summary>UIKit's private "is editing" trait (UIAccessibilityTraitIsEditing, 1 &lt;&lt; 21), as WebKit and Flutter also set it.</summary>
	const ulong IsEditingTrait = 1UL << 21;

	static ulong TextFieldTraits => s_textFieldTraits ??= (ulong)new UITextField().AccessibilityTraits;

	static ulong SecureTextFieldTraits => s_secureTextFieldTraits ??= (ulong)new UITextField { SecureTextEntry = true }.AccessibilityTraits;

	// ── Actions ─────────────────────────────────────────────────────────────

	/// <summary>Double tap: taps the drawn control (a text field takes focus with the caret at the end).</summary>
	[Export("accessibilityActivate")]
	public bool AccessibilityActivate() => _bridge.Act(root => SkiaAccessibility.Perform(root, Node.Id, SkiaSemanticAction.Activate));

	public override void AccessibilityIncrement() => _bridge.Act(root => SkiaAccessibility.Perform(root, Node.Id, SkiaSemanticAction.Increment));

	public override void AccessibilityDecrement() => _bridge.Act(root => SkiaAccessibility.Perform(root, Node.Id, SkiaSemanticAction.Decrement));

	/// <summary>Three-finger swipes: a page of the scroll view around the item, then "page 2 of 5".</summary>
	public override bool AccessibilityScroll(UIAccessibilityScrollDirection direction)
	{
		var action = direction switch
		{
			// Swiping up reveals what's below, as on a UIScrollView.
			UIAccessibilityScrollDirection.Up or UIAccessibilityScrollDirection.Next => SkiaSemanticAction.ScrollForward,
			UIAccessibilityScrollDirection.Down or UIAccessibilityScrollDirection.Previous => SkiaSemanticAction.ScrollBackward,
			UIAccessibilityScrollDirection.Left => SkiaSemanticAction.ScrollRight,
			_ => SkiaSemanticAction.ScrollLeft,
		};
		if (!_bridge.Act(root => SkiaAccessibility.Perform(root, Node.Id, action)))
			return false;
		var position = SkiaAccessibility.ScrollPosition(_bridge.Root, Node.Id);
		var text = position is { } p ? $"Page {p.Page} of {p.Pages}" : null;
		UIAccessibility.PostNotification(UIAccessibilityPostNotification.PageScrolled, text is null ? null : new NSString(text));
		return true;
	}

	/// <summary>
	/// Scroll-to-visible from assistive technology and UI tests (XCUITest performs it before tapping an element that is
	/// out of view; Voice Control too). UIKit's informal selector, the one Flutter's iOS embedding answers as well.
	/// </summary>
	[Export("accessibilityScrollToVisible")]
	public bool AccessibilityScrollToVisible()
	{
		var shown = _bridge.Act(root => SkiaAccessibility.Perform(root, Node.Id, SkiaSemanticAction.ShowOnScreen));
		return shown || !Fresh.IsOffscreen;
	}

	/// <summary>The two-finger scrub: Escape to the scene (closes a dialog, menu or popup).</summary>
	public override bool AccessibilityPerformEscape()
	{
		var root = _bridge.Root;
		var handled = root.OnKeyDown("Escape", SkiaKeyModifiers.None);
		root.OnKeyUp("Escape", SkiaKeyModifiers.None);
		return handled;
	}

	/// <summary>
	/// VoiceOver moved here: an item scrolled out of view is scrolled in, and a focusable control (not a text field,
	/// whose keyboard would come up) takes the scene's keyboard focus so hardware keys act on it.
	/// </summary>
	public override void AccessibilityElementDidBecomeFocused()
	{
		var node = Fresh;
		if (node.IsOffscreen)
		{
			_bridge.Act(root => SkiaAccessibility.Perform(root, node.Id, SkiaSemanticAction.ShowOnScreen));
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, this);
		}
		if (node.Capabilities.HasFlag(SkiaSemanticCapabilities.Focus) && node.Role != SkiaSemanticRole.TextField && !_bridge.Root.IsTextInputFocused)
			_bridge.Act(root => SkiaAccessibility.Perform(root, node.Id, SkiaSemanticAction.Focus));
	}
}
