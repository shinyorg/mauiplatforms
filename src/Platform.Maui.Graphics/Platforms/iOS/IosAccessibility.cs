using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform.MauiGraphics.iOS;

/// <summary>
/// VoiceOver (and XCUITest, which reads the same tree) on iOS: the window's drawn scene exposed through
/// UIAccessibility. The Metal view is an accessibility container whose elements are one
/// <see cref="IosAccessibilityElement"/> per item of the scene's semantics tree (<see cref="MgAccessibility"/>),
/// kept by id so VoiceOver's place survives updates. Content scrolled out of view is included, so swiping to it
/// scrolls it in. Once assistive technology has asked for the elements, changes are posted (layout and screen
/// changed).
/// </summary>
sealed class IosAccessibility : IDisposable
{
	readonly UIView _view;
	readonly IosMgWindowHost _host;
	readonly MgSemanticsMonitor _monitor;
	readonly Dictionary<string, IosAccessibilityElement> _elements = new();
	IReadOnlyList<MgSemanticNode>? _synced;
	NSObject[] _items = [];

	public IosAccessibility(UIView view, IosMgWindowHost host, MgRoot root)
	{
		_view = view;
		_host = host;
		_monitor = new MgSemanticsMonitor(root, MgSemanticsOptions.Flat);
		_monitor.Changed += OnChanged;
		_monitor.Requested += OnRequested;
	}

	internal UIView View => _view;

	internal MgRoot Root => _monitor.Root;

	/// <summary>The container's elements, in reading order: asking for them turns change notifications on.</summary>
	public NSObject[] Elements(IEnumerable<UIView> nativeViews)
	{
		_monitor.IsActive = true;
		Sync();
		var native = nativeViews.ToArray();
		return native.Length == 0 ? _items : [.. _items, .. native];
	}

	internal MgSemanticNode? Current(string id) => _monitor[id];

	/// <summary>Runs a bridge action on the scene, then reads the tree again next time it is asked for.</summary>
	internal bool Act(Func<MgRoot, bool> action)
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
		var ids = new HashSet<string>(nodes.Count);
		var items = new List<NSObject>(nodes.Count);
		// Flat here (containers are the iOS bridge's next step): nodes that only structure the tree stay out.
		foreach (var node in nodes.Where(n => !MgAccessibility.IsStructural(n)))
		{
			ids.Add(node.Id);
			if (!_elements.TryGetValue(node.Id, out var element))
			{
				element = new IosAccessibilityElement(this, node);
				_elements[node.Id] = element;
			}
			element.Node = node;
			items.Add(element);
		}
		foreach (var stale in _elements.Keys.Where(id => !ids.Contains(id)).ToList())
			_elements.Remove(stale);
		_items = items.ToArray();
	}

	void OnChanged(object? sender, MgSemanticChanges changes)
	{
		Sync();
		// VoiceOver has no live regions: a live region's update is announced.
		foreach (var change in changes.Nodes.Where(c => c.Kind.HasFlag(MgSemanticChangeKind.LiveRegion)))
			Announce(change.Node.Value is { Length: > 0 } value && value != change.Node.Label ? $"{change.Node.Label}, {value}" : change.Node.Label);
		var focused = changes.Focused is { } f ? _elements.GetValueOrDefault(f.Id) : null;
		if (changes.ScreenChanged)
		{
			// A dialog or modal page opened or closed: VoiceOver starts over on it (the first item, or the field taking focus).
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, (NSObject?)focused ?? _items.FirstOrDefault());
			return;
		}
		// Keyboard focus moved to a text field (the app focused it, or Tab): VoiceOver follows it, as with native fields.
		if (changes.FocusChanged && focused is { Node.Role: MgSemanticRole.TextField })
		{
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, focused);
			return;
		}
		if (changes.StructureChanged)
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, null);
	}

	/// <summary>The app's requests: announcements (SemanticScreenReader.Announce) and moving VoiceOver's cursor (SetSemanticFocus).</summary>
	void OnRequested(object? sender, MgSemanticRequest request)
	{
		switch (request.Kind)
		{
			case MgSemanticRequestKind.Announce when request.Text is { Length: > 0 } text:
				Announce(text);
				request.Handled = true;
				break;
			case MgSemanticRequestKind.MoveAccessibilityFocus when request.NodeId is { } id:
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
		_items = [];
	}
}

/// <summary>One item of the drawn scene as VoiceOver sees it: label, value, traits, frame and actions.</summary>
sealed class IosAccessibilityElement : UIAccessibilityElement
{
	static ulong? s_textFieldTraits;
	static ulong? s_secureTextFieldTraits;

	readonly IosAccessibility _bridge;

	public IosAccessibilityElement(IosAccessibility bridge, MgSemanticNode node) : base(bridge.View)
	{
		_bridge = bridge;
		Node = node;
	}

	public MgSemanticNode Node { get; set; }

	/// <summary>The item as the scene has it now (an action may have changed it since the last sync).</summary>
	MgSemanticNode Fresh => _bridge.Current(Node.Id) ?? Node;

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
				MgSemanticRole.TextField => node.IsPassword ? new string('•', node.TextLength) : node.Value,
				MgSemanticRole.CheckBox or MgSemanticRole.Switch => node.Checked == true ? "1" : "0",
				MgSemanticRole.Header or MgSemanticRole.Text or MgSemanticRole.Image => null,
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
				MgSemanticRole.Button or MgSemanticRole.MenuItem or MgSemanticRole.ComboBox => UIAccessibilityTrait.Button,
				// A list item or cell reads its merged texts, as a button when it selects.
				MgSemanticRole.ListItem or MgSemanticRole.Cell when node.Capabilities.HasFlag(MgSemanticCapabilities.Activate) => UIAccessibilityTrait.Button,
				MgSemanticRole.CheckBox or MgSemanticRole.Switch => UIAccessibilityTrait.Button,
				MgSemanticRole.RadioButton or MgSemanticRole.Tab => UIAccessibilityTrait.Button | (node.Checked == true || node.Selected == true ? UIAccessibilityTrait.Selected : 0),
				MgSemanticRole.Link => UIAccessibilityTrait.Link,
				MgSemanticRole.Image => UIAccessibilityTrait.Image,
				MgSemanticRole.Header => UIAccessibilityTrait.Header,
				MgSemanticRole.Slider or MgSemanticRole.Stepper => UIAccessibilityTrait.Adjustable,
				MgSemanticRole.ProgressBar => UIAccessibilityTrait.UpdatesFrequently,
				MgSemanticRole.TextField => UIAccessibilityTrait.None,
				MgSemanticRole.Group or MgSemanticRole.List or MgSemanticRole.MenuBar or MgSemanticRole.ScrollView or MgSemanticRole.Grid
					or MgSemanticRole.Dialog or MgSemanticRole.Alert or MgSemanticRole.Toolbar or MgSemanticRole.TabList or MgSemanticRole.Menu
					or MgSemanticRole.RadioGroup => UIAccessibilityTrait.None,
				_ => UIAccessibilityTrait.StaticText,
			};
			if (node.Selected == true)
				traits |= UIAccessibilityTrait.Selected;
			if (!node.Enabled)
				traits |= UIAccessibilityTrait.NotEnabled;
			var value = (ulong)traits;
			if (node.Role is MgSemanticRole.CheckBox or MgSemanticRole.Switch && OperatingSystem.IsIOSVersionAtLeast(17))
				value |= UIAccessibilityTraits.ToggleButton.GetConstantValue() ?? 0;
			if (node.Role == MgSemanticRole.TextField)
				value |= node.IsPassword ? SecureTextFieldTraits : TextFieldTraits;
			// Being edited (the scene's focused field, the keyboard typing into it): what a first-responder UITextField
			// adds, and what tells VoiceOver and XCUITest the field has keyboard focus.
			if (node.Role == MgSemanticRole.TextField && node.IsFocused && _bridge.Root.IsTextInputFocused)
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
	public bool AccessibilityActivate() => _bridge.Act(root => MgAccessibility.Perform(root, Node.Id, MgSemanticAction.Activate));

	public override void AccessibilityIncrement() => _bridge.Act(root => MgAccessibility.Perform(root, Node.Id, MgSemanticAction.Increment));

	public override void AccessibilityDecrement() => _bridge.Act(root => MgAccessibility.Perform(root, Node.Id, MgSemanticAction.Decrement));

	/// <summary>Three-finger swipes: a page of the scroll view around the item, then "page 2 of 5".</summary>
	public override bool AccessibilityScroll(UIAccessibilityScrollDirection direction)
	{
		var action = direction switch
		{
			// Swiping up reveals what's below, as on a UIScrollView.
			UIAccessibilityScrollDirection.Up or UIAccessibilityScrollDirection.Next => MgSemanticAction.ScrollForward,
			UIAccessibilityScrollDirection.Down or UIAccessibilityScrollDirection.Previous => MgSemanticAction.ScrollBackward,
			UIAccessibilityScrollDirection.Left => MgSemanticAction.ScrollRight,
			_ => MgSemanticAction.ScrollLeft,
		};
		if (!_bridge.Act(root => MgAccessibility.Perform(root, Node.Id, action)))
			return false;
		var position = MgAccessibility.ScrollPosition(_bridge.Root, Node.Id);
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
		var shown = _bridge.Act(root => MgAccessibility.Perform(root, Node.Id, MgSemanticAction.ShowOnScreen));
		return shown || !Fresh.IsOffscreen;
	}

	/// <summary>The two-finger scrub: Escape to the scene (closes a dialog, menu or popup).</summary>
	public override bool AccessibilityPerformEscape()
	{
		var root = _bridge.Root;
		var handled = root.OnKeyDown("Escape", MgKeyModifiers.None);
		root.OnKeyUp("Escape", MgKeyModifiers.None);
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
			_bridge.Act(root => MgAccessibility.Perform(root, node.Id, MgSemanticAction.ShowOnScreen));
			UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, this);
		}
		if (node.Capabilities.HasFlag(MgSemanticCapabilities.Focus) && node.Role != MgSemanticRole.TextField && !_bridge.Root.IsTextInputFocused)
			_bridge.Act(root => MgAccessibility.Perform(root, node.Id, MgSemanticAction.Focus));
	}
}
