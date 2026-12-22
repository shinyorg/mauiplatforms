using System.Globalization;

namespace Microsoft.Maui.Platform.Skia.Windows.Accessibility;

/// <summary>
/// The scene's semantics as UI Automation sees them: control types, property values, control patterns and runtime ids
/// of a <see cref="SkiaSemanticNode"/>. Platform-neutral (no COM), so it is unit-tested on any OS; the COM providers
/// (UiaElement) only convert what this returns.
/// </summary>
static class UiaMapping
{
	public const string FrameworkId = "MauiSkia";

	public static int ControlType(SkiaSemanticNode node) => node.Role switch
	{
		SkiaSemanticRole.Text => UiaControlType.Text,
		SkiaSemanticRole.Header => UiaControlType.Text,
		SkiaSemanticRole.Button => UiaControlType.Button,
		SkiaSemanticRole.TextField => UiaControlType.Edit,
		SkiaSemanticRole.CheckBox => UiaControlType.CheckBox,
		// WinUI's ToggleSwitch: a button with the Toggle pattern.
		SkiaSemanticRole.Switch => UiaControlType.Button,
		SkiaSemanticRole.Slider => UiaControlType.Slider,
		SkiaSemanticRole.ProgressBar => UiaControlType.ProgressBar,
		SkiaSemanticRole.Image => UiaControlType.Image,
		SkiaSemanticRole.Link => UiaControlType.Hyperlink,
		SkiaSemanticRole.List => UiaControlType.List,
		SkiaSemanticRole.ListItem => UiaControlType.ListItem,
		SkiaSemanticRole.Grid => UiaControlType.DataGrid,
		SkiaSemanticRole.Cell => UiaControlType.DataItem,
		SkiaSemanticRole.Tab => UiaControlType.TabItem,
		SkiaSemanticRole.TabList => UiaControlType.Tab,
		SkiaSemanticRole.RadioButton => UiaControlType.RadioButton,
		SkiaSemanticRole.RadioGroup => UiaControlType.Group,
		SkiaSemanticRole.Group => UiaControlType.Group,
		SkiaSemanticRole.ScrollView => UiaControlType.Pane,
		SkiaSemanticRole.Stepper => UiaControlType.Spinner,
		SkiaSemanticRole.MenuBar => UiaControlType.MenuBar,
		SkiaSemanticRole.Menu => UiaControlType.Menu,
		SkiaSemanticRole.MenuItem => UiaControlType.MenuItem,
		SkiaSemanticRole.ComboBox => UiaControlType.ComboBox,
		SkiaSemanticRole.Toolbar => UiaControlType.ToolBar,
		// ContentDialog's mapping: a window inside the window, marked IsDialog.
		SkiaSemanticRole.Dialog or SkiaSemanticRole.Alert => UiaControlType.Window,
		_ => UiaControlType.Custom,
	};

	/// <summary>The spoken type where the control type alone says it wrong; null lets UI Automation name the control type.</summary>
	public static string? LocalizedControlType(SkiaSemanticNode node) => node.Role switch
	{
		SkiaSemanticRole.Switch => "toggle switch",
		SkiaSemanticRole.Button when node.Checked is not null => "toggle button",
		SkiaSemanticRole.Header => "heading",
		SkiaSemanticRole.RadioGroup => "radio group",
		SkiaSemanticRole.Dialog => "dialog",
		SkiaSemanticRole.Alert => "alert",
		SkiaSemanticRole.Grid when node.Collection is { ColumnCount: > 1 } => "grid",
		_ => null,
	};

	/// <summary>
	/// A property's value: a string, int, bool or double (null: not set here, UI Automation uses its default).
	/// LabeledBy (an element) and the runtime id and bounds (arrays) are answered by the provider itself.
	/// </summary>
	public static object? Property(SkiaSemanticNode node, int propertyId) => propertyId switch
	{
		UiaProperty.ControlType => ControlType(node),
		UiaProperty.LocalizedControlType => LocalizedControlType(node),
		UiaProperty.Name => Name(node),
		UiaProperty.HelpText => HelpText(node),
		UiaProperty.FullDescription => node.ErrorText,
		UiaProperty.AutomationId => node.VirtualIndex < 0 && !string.IsNullOrEmpty(node.AutomationId) ? node.AutomationId : null,
		UiaProperty.ClassName => "MauiSkia." + node.Role.ToString(),
		UiaProperty.FrameworkId => FrameworkId,
		UiaProperty.IsEnabled => node.Enabled,
		UiaProperty.IsKeyboardFocusable => node.IsFocusable,
		UiaProperty.HasKeyboardFocus => node.IsFocused,
		UiaProperty.IsOffscreen => node.IsOffscreen,
		UiaProperty.IsPassword => node.IsPassword,
		UiaProperty.IsControlElement => true,
		UiaProperty.IsContentElement => IsContent(node),
		UiaProperty.IsRequiredForForm => node.IsRequired,
		UiaProperty.IsDataValidForForm => !node.IsInvalid,
		UiaProperty.ItemStatus => node.IsBusy ? "busy" : null,
		UiaProperty.PositionInSet => node.CollectionItem is { } item ? item.PositionInSet : null,
		UiaProperty.SizeOfSet => node.CollectionItem is { } set ? set.SetSize : null,
		UiaProperty.HeadingLevel => node.Role == SkiaSemanticRole.Header
			? UiaConst.HeadingLevel1 + Math.Clamp(node.HeadingLevel, 1, 9) - 1
			: UiaConst.HeadingLevelNone,
		UiaProperty.IsDialog => node.Role is SkiaSemanticRole.Dialog or SkiaSemanticRole.Alert,
		UiaProperty.LiveSetting => (int)node.LiveSetting,
		UiaProperty.LandmarkType => LandmarkType(node.Landmark),
		UiaProperty.Orientation => node.Role is SkiaSemanticRole.Slider or SkiaSemanticRole.ProgressBar ? UiaConst.OrientationHorizontal : null,
		_ => null,
	};

	/// <summary>A field's name is its label (its text is its Value); everything else reads its label.</summary>
	static string Name(SkiaSemanticNode node)
	{
		if (node.Role == SkiaSemanticRole.TextField && node.Label == node.Value && node.Placeholder is { Length: > 0 } placeholder)
			return placeholder;
		return node.Label;
	}

	static string? HelpText(SkiaSemanticNode node)
	{
		if (node.Hint is { Length: > 0 } hint)
			return hint;
		if (node.Role is SkiaSemanticRole.TextField or SkiaSemanticRole.ComboBox && node.Placeholder is { Length: > 0 } placeholder && placeholder != Name(node))
			return placeholder;
		return null;
	}

	/// <summary>Unlabeled containers that only structure the tree (a scroll pane, a plain group) aren't content.</summary>
	static bool IsContent(SkiaSemanticNode node)
		=> !(node.Label.Length == 0 && node.Role is SkiaSemanticRole.ScrollView or SkiaSemanticRole.Group);

	static object? LandmarkType(SkiaLandmark landmark) => landmark switch
	{
		SkiaLandmark.None => null,
		SkiaLandmark.Navigation => UiaConst.NavigationLandmark,
		SkiaLandmark.Main => UiaConst.MainLandmark,
		SkiaLandmark.Search => UiaConst.SearchLandmark,
		_ => UiaConst.CustomLandmark,
	};

	/// <summary>The control patterns of a node.</summary>
	public static UiaPatterns Patterns(SkiaSemanticNode node)
	{
		var patterns = UiaPatterns.None;
		var caps = node.Capabilities;
		var toggles = node.Role is SkiaSemanticRole.CheckBox or SkiaSemanticRole.Switch
			|| (node.Role == SkiaSemanticRole.Button && node.Checked is not null);
		if (toggles)
			patterns |= UiaPatterns.Toggle;
		// Radio buttons, tabs and list items are chosen (SelectionItem.Select); pickers open (ExpandCollapse); fields take text.
		var invokes = caps.HasFlag(SkiaSemanticCapabilities.Activate) && !toggles
			&& node.Role is not (SkiaSemanticRole.RadioButton or SkiaSemanticRole.Tab or SkiaSemanticRole.TextField or SkiaSemanticRole.ComboBox);
		if (invokes)
			patterns |= UiaPatterns.Invoke;
		if (node.Role == SkiaSemanticRole.TextField)
			patterns |= UiaPatterns.Value | UiaPatterns.Text;
		else if (node.Range is null && node.Role == SkiaSemanticRole.ComboBox)
			patterns |= UiaPatterns.Value;
		if (node.Range is not null)
			patterns |= UiaPatterns.RangeValue;
		if (IsSelectionContainer(node))
			patterns |= UiaPatterns.Selection;
		if (node.Selected is not null || node.Role == SkiaSemanticRole.RadioButton)
			patterns |= UiaPatterns.SelectionItem;
		if (node.Expanded is not null || caps.HasFlag(SkiaSemanticCapabilities.ExpandCollapse))
			patterns |= UiaPatterns.ExpandCollapse;
		if (node.Scroll.HasFlag(SkiaSemanticScroll.Container))
			patterns |= UiaPatterns.Scroll;
		if (node.IsOffscreen || caps.HasFlag(SkiaSemanticCapabilities.Scroll))
			patterns |= UiaPatterns.ScrollItem;
		return patterns;
	}

	public static bool IsSelectionContainer(SkiaSemanticNode node) => node.Role switch
	{
		SkiaSemanticRole.TabList or SkiaSemanticRole.RadioGroup => true,
		SkiaSemanticRole.List or SkiaSemanticRole.Grid => node.Collection is { SelectionMode: not SkiaSemanticSelectionMode.None },
		_ => false,
	};

	public static bool CanSelectMultiple(SkiaSemanticNode node) => node.Collection is { SelectionMode: SkiaSemanticSelectionMode.Multiple };

	/// <summary>A tab bar and a radio group always have one item chosen.</summary>
	public static bool IsSelectionRequired(SkiaSemanticNode node) => node.Role is SkiaSemanticRole.TabList or SkiaSemanticRole.RadioGroup;

	/// <summary>A radio button is selected when it is checked; anything else by its Selected state.</summary>
	public static bool IsSelected(SkiaSemanticNode node)
		=> node.Role == SkiaSemanticRole.RadioButton ? node.Checked == true : node.Selected == true;

	public static int ToggleState(SkiaSemanticNode node) => node.Checked switch
	{
		true => UiaConst.ToggleOn,
		false => UiaConst.ToggleOff,
		null => UiaConst.ToggleIndeterminate,
	};

	public static int ExpandCollapseState(SkiaSemanticNode node) => node.Expanded == true ? UiaConst.Expanded : UiaConst.Collapsed;

	/// <summary>A field's value as UI Automation may read it: a password's bullets, never its text.</summary>
	public static string Value(SkiaSemanticNode node)
		=> node.IsPassword ? new string('●', node.TextLength) : node.Value ?? "";

	/// <summary>Whether the Value pattern can set the text.</summary>
	public static bool ValueIsReadOnly(SkiaSemanticNode node)
		=> node.Role != SkiaSemanticRole.TextField || node.IsReadOnly || !node.Enabled || !node.Capabilities.HasFlag(SkiaSemanticCapabilities.SetText);

	/// <summary>A progress bar only reports; sliders and steppers can be set.</summary>
	public static bool RangeIsReadOnly(SkiaSemanticNode node)
		=> !node.Enabled || node.Role == SkiaSemanticRole.ProgressBar
			|| (node.Capabilities & (SkiaSemanticCapabilities.Increment | SkiaSemanticCapabilities.Decrement)) == 0;

	public static double SmallChange(SkiaSemanticRange range)
		=> range.Step > 0 ? range.Step : (range.Maximum - range.Minimum) / 100;

	public static double LargeChange(SkiaSemanticRange range)
		=> Math.Max(SmallChange(range), (range.Maximum - range.Minimum) / 10);

	/// <summary>
	/// A runtime id unique within the window: [AppendRuntimeId, the view's semantic id, its part + 1] (part 0 for the
	/// view's own node). Null for an id that isn't the core's.
	/// </summary>
	public static int[]? RuntimeId(string id)
	{
		var dot = id.IndexOf('.');
		var view = dot < 0 ? id : id[..dot];
		if (!int.TryParse(view, NumberStyles.None, CultureInfo.InvariantCulture, out var semanticId))
			return null;
		var part = 0;
		if (dot >= 0)
		{
			if (!int.TryParse(id.AsSpan(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out part))
				return null;
			part++;
		}
		return [UiaConst.AppendRuntimeId, semanticId, part];
	}

	/// <summary>
	/// The node a fragment navigation reaches, in the tree <paramref name="childrenOf"/> describes (null parent: the
	/// window). Parent of a top-level node is the root (returned as null with <paramref name="toRoot"/> set).
	/// </summary>
	public static SkiaSemanticNode? Navigate(SkiaSemanticNode? from, UiaNavigate direction, Func<string?, IReadOnlyList<SkiaSemanticNode>> childrenOf,
		Func<string, SkiaSemanticNode?> byId, out bool toRoot)
	{
		toRoot = false;
		switch (direction)
		{
			case UiaNavigate.Parent:
				if (from is null)
					return null;
				if (from.ParentId is { } parentId && byId(parentId) is { } parent)
					return parent;
				toRoot = true;
				return null;
			case UiaNavigate.FirstChild:
				return childrenOf(from?.Id).FirstOrDefault();
			case UiaNavigate.LastChild:
				return childrenOf(from?.Id).LastOrDefault();
			default:
				if (from is null)
					return null;
				var parentKey = from.ParentId is { } p && byId(p) is not null ? p : null;
				var siblings = childrenOf(parentKey);
				var index = IndexOf(siblings, from.Id);
				if (index < 0)
					return null;
				var next = direction == UiaNavigate.NextSibling ? index + 1 : index - 1;
				return next >= 0 && next < siblings.Count ? siblings[next] : null;
		}
	}

	static int IndexOf(IReadOnlyList<SkiaSemanticNode> nodes, string id)
	{
		for (var i = 0; i < nodes.Count; i++)
		{
			if (nodes[i].Id == id)
				return i;
		}
		return -1;
	}

	/// <summary>The nearest ancestor of <paramref name="node"/> that is a selection container, or null.</summary>
	public static SkiaSemanticNode? SelectionContainer(SkiaSemanticNode node, Func<string, SkiaSemanticNode?> byId)
	{
		for (var id = node.ParentId; id is not null && byId(id) is { } ancestor; id = ancestor.ParentId)
		{
			if (IsSelectionContainer(ancestor))
				return ancestor;
		}
		return null;
	}

	/// <summary>A scroll position as UI Automation's percentage (0-100), from the core's page position; NoScroll when it can't scroll.</summary>
	public static double ScrollPercent(SkiaSemanticScroll scroll, bool horizontal, (int Page, int Pages)? position)
	{
		if (!scroll.HasFlag(SkiaSemanticScroll.Container) || scroll.HasFlag(SkiaSemanticScroll.Horizontal) != horizontal)
			return UiaConst.NoScroll;
		if (!scroll.HasFlag(SkiaSemanticScroll.Forward) && !scroll.HasFlag(SkiaSemanticScroll.Backward))
			return UiaConst.NoScroll;
		if (!scroll.HasFlag(SkiaSemanticScroll.Backward))
			return 0;
		if (!scroll.HasFlag(SkiaSemanticScroll.Forward))
			return 100;
		if (position is { Pages: > 1 } p)
			return Math.Clamp((p.Page - 1) * 100.0 / (p.Pages - 1), 0, 100);
		return 50;
	}

	/// <summary>Whether the container scrolls along the axis at all.</summary>
	public static bool Scrollable(SkiaSemanticScroll scroll, bool horizontal)
		=> scroll.HasFlag(SkiaSemanticScroll.Container) && scroll.HasFlag(SkiaSemanticScroll.Horizontal) == horizontal
			&& (scroll & (SkiaSemanticScroll.Forward | SkiaSemanticScroll.Backward)) != 0;

	/// <summary>The scene action for one step of IScrollProvider.Scroll along an axis, or null for NoAmount.</summary>
	public static SkiaSemanticAction? ScrollAction(UiaScrollAmount amount, bool horizontal) => amount switch
	{
		UiaScrollAmount.LargeIncrement or UiaScrollAmount.SmallIncrement => horizontal ? SkiaSemanticAction.ScrollRight : SkiaSemanticAction.ScrollForward,
		UiaScrollAmount.LargeDecrement or UiaScrollAmount.SmallDecrement => horizontal ? SkiaSemanticAction.ScrollLeft : SkiaSemanticAction.ScrollBackward,
		_ => null,
	};
}

/// <summary>What a UI Automation text range walks: the text and its unit boundaries (the core's <see cref="ISkiaSemanticText"/>).</summary>
interface IUiaText
{
	string Text { get; }

	(int Start, int End) Boundary(int offset, SkiaTextGranularity unit);
}

/// <summary>The core's text services as the text-range arithmetic reads them.</summary>
sealed class SemanticTextSource(ISkiaSemanticText text) : IUiaText
{
	public string Text { get; } = text.SemanticTextValue;

	public (int Start, int End) Boundary(int offset, SkiaTextGranularity unit) => text.GetBoundary(offset, unit);
}

/// <summary>
/// ITextRangeProvider's arithmetic on [start, end) UTF-16 offsets: ExpandToEnclosingUnit, Move and MoveEndpointByUnit,
/// as UI Automation defines them. A range moves between unit starts; a degenerate range (a caret) may also sit at the
/// very end of the text.
/// </summary>
static class UiaTextNavigation
{
	public static SkiaTextGranularity Granularity(UiaTextUnit unit) => unit switch
	{
		UiaTextUnit.Character => SkiaTextGranularity.Character,
		UiaTextUnit.Word => SkiaTextGranularity.Word,
		UiaTextUnit.Line => SkiaTextGranularity.Line,
		UiaTextUnit.Paragraph => SkiaTextGranularity.Paragraph,
		// One format run (the text has one style), and pages aren't a thing in a field.
		_ => SkiaTextGranularity.Document,
	};

	static (int Start, int End) Unit(IUiaText text, int offset, SkiaTextGranularity unit)
	{
		var length = text.Text.Length;
		if (unit == SkiaTextGranularity.Document || length == 0)
			return (0, length);
		var b = text.Boundary(Math.Clamp(offset, 0, length - 1), unit);
		return (Math.Clamp(b.Start, 0, length), Math.Clamp(Math.Max(b.End, b.Start), 0, length));
	}

	/// <summary>The next unit start after <paramref name="position"/> (the text's end after the last unit), or -1 at the end.</summary>
	static int Next(IUiaText text, int position, SkiaTextGranularity unit)
	{
		var length = text.Text.Length;
		if (position >= length)
			return -1;
		var end = Unit(text, position, unit).End;
		return end > position ? end : position + 1;
	}

	/// <summary>The unit start before <paramref name="position"/>, or -1 at the start.</summary>
	static int Previous(IUiaText text, int position, SkiaTextGranularity unit)
	{
		if (position <= 0)
			return -1;
		var start = Unit(text, position - 1, unit).Start;
		return start < position ? start : position - 1;
	}

	public static (int Start, int End) ExpandToEnclosingUnit(IUiaText text, int start, int end, UiaTextUnit unit)
	{
		var g = Granularity(unit);
		var length = text.Text.Length;
		if (g == SkiaTextGranularity.Document || length == 0)
			return (0, length);
		return Unit(text, Math.Min(start, length - 1), g);
	}

	/// <summary>Moves the range by <paramref name="count"/> units; returns how many it moved (the range is unchanged when 0).</summary>
	public static int Move(IUiaText text, ref int start, ref int end, UiaTextUnit unit, int count)
	{
		if (count == 0)
			return 0;
		var g = Granularity(unit);
		var length = text.Text.Length;
		var degenerate = start == end;
		var position = start < length ? Unit(text, start, g).Start : length;
		var moved = 0;
		if (count > 0)
		{
			var more = true;
			while (more && moved < count)
			{
				var next = Next(text, position, g);
				// A range that spans a unit stops at the last unit; a caret may go past it, to the end.
				more = next >= 0 && (next < length || degenerate);
				if (more)
				{
					position = next;
					moved++;
				}
			}
		}
		else
		{
			var more = true;
			while (more && moved > count)
			{
				var previous = Previous(text, position, g);
				more = previous >= 0;
				if (more)
				{
					position = previous;
					moved--;
				}
			}
		}
		if (moved == 0)
			return 0;
		start = position;
		end = degenerate ? position : position < length ? Unit(text, position, g).End : length;
		return moved;
	}

	/// <summary>Moves one end of the range by <paramref name="count"/> units; the other end follows when they would cross.</summary>
	public static int MoveEndpointByUnit(IUiaText text, ref int start, ref int end, bool moveStart, UiaTextUnit unit, int count)
	{
		var g = Granularity(unit);
		var position = moveStart ? start : end;
		var moved = 0;
		var more = count != 0;
		while (more)
		{
			var target = count > 0 ? Next(text, position, g) : Previous(text, position, g);
			more = target >= 0;
			if (more)
			{
				position = target;
				moved += count > 0 ? 1 : -1;
				more = moved != count;
			}
		}
		if (moveStart)
		{
			start = position;
			end = Math.Max(end, start);
		}
		else
		{
			end = position;
			start = Math.Min(start, end);
		}
		return moved;
	}
}
