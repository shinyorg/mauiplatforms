using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Windows.Accessibility;

/// <summary>
/// The window's fragment root. The HWND's own provider (<c>UiaHostProviderFromHwnd</c>) gives it the window's name,
/// bounds and Window pattern; its children are the scene's top-level items.
/// </summary>
[GeneratedComClass]
sealed unsafe partial class UiaRoot : IRawElementProviderSimple, IRawElementProviderFragment, IRawElementProviderFragmentRoot
{
	readonly WindowsAccessibility _bridge;

	public UiaRoot(WindowsAccessibility bridge) => _bridge = bridge;

	// IRawElementProviderSimple

	public int get_ProviderOptions(int* options)
	{
		*options = UiaConst.ServerSideProvider | UiaConst.UseComThreading;
		return UiaError.Ok;
	}

	public int GetPatternProvider(int patternId, nint* provider)
	{
		*provider = 0;
		return UiaError.Ok;
	}

	public int GetPropertyValue(int propertyId, ComVariant* value)
	{
		*value = default;
		if (propertyId == UiaProperty.FrameworkId)
			*value = ComVariant.Create(UiaMapping.FrameworkId);
		return UiaError.Ok;
	}

	public int get_HostRawElementProvider(nint* provider)
	{
		*provider = 0;
		return _bridge.IsDisposed ? UiaError.Ok : UiaNative.UiaHostProviderFromHwnd(_bridge.Hwnd, provider);
	}

	// IRawElementProviderFragment

	public int Navigate(int direction, nint* element)
	{
		var p = (nint)element;
		return WindowsAccessibility.Call(() =>
		{
			var target = (UiaNavigate)direction switch
			{
				UiaNavigate.FirstChild => _bridge.ChildrenOf(null).FirstOrDefault(),
				UiaNavigate.LastChild => _bridge.ChildrenOf(null).LastOrDefault(),
				_ => null,
			};
			return UiaCom.Out((nint*)p, _bridge.Element(target), UiaCom.Fragment);
		});
	}

	/// <summary>Null: a fragment root hosted in a window takes the window's runtime id.</summary>
	public int GetRuntimeId(nint* runtimeId)
	{
		*runtimeId = 0;
		return UiaError.Ok;
	}

	/// <summary>Empty: the host provider gives the window's bounds.</summary>
	public int get_BoundingRectangle(UiaRect* rect)
	{
		*rect = default;
		return UiaError.Ok;
	}

	public int GetEmbeddedFragmentRoots(nint* roots)
	{
		*roots = 0;
		return UiaError.Ok;
	}

	public int SetFocus() => UiaError.Ok;

	public int get_FragmentRoot(nint* root) => UiaCom.Out(root, this, UiaCom.FragmentRoot);

	// IRawElementProviderFragmentRoot

	public int ElementProviderFromPoint(double x, double y, nint* element)
	{
		var p = (nint)element;
		return WindowsAccessibility.Call(() =>
		{
			var hit = _bridge.HitTest(_bridge.FromScreen(x, y));
			return UiaCom.Out((nint*)p, (object?)_bridge.Element(hit) ?? this, UiaCom.Fragment);
		});
	}

	public int GetFocus(nint* element)
	{
		var p = (nint)element;
		return WindowsAccessibility.Call(() => UiaCom.Out((nint*)p, _bridge.Element(_bridge.Focused), UiaCom.Fragment));
	}
}

/// <summary>
/// One item of the scene as a UI Automation fragment, kept by node id while the item is in the tree. It reads the item
/// as it is now on every call (the monitor's latest snapshot) and answers ElementNotAvailable once it is gone. It is
/// also each control pattern the item supports (<see cref="UiaMapping.Patterns"/>).
/// </summary>
[GeneratedComClass]
sealed unsafe partial class UiaElement : IRawElementProviderSimple, IRawElementProviderFragment,
	IInvokeProvider, IToggleProvider, IValueProvider, IRangeValueProvider, ISelectionProvider, ISelectionItemProvider,
	IExpandCollapseProvider, IScrollProvider, IScrollItemProvider, ITextProvider
{
	readonly WindowsAccessibility _bridge;

	public UiaElement(WindowsAccessibility bridge, ImpellerSemanticNode node)
	{
		_bridge = bridge;
		Id = node.Id;
		Last = node;
	}

	public string Id { get; }

	/// <summary>The node as the last change event saw it (old values for property-changed events).</summary>
	public ImpellerSemanticNode Last { get; set; }

	public bool IsGone { get; set; }

	internal WindowsAccessibility Bridge => _bridge;

	/// <summary>The item now, or null when it is gone.</summary>
	ImpellerSemanticNode? Current => IsGone ? null : _bridge.Node(Id);

	/// <summary>Runs <paramref name="body"/> on the UI thread with the item as it is now; ElementNotAvailable when it's gone.</summary>
	int With(Func<ImpellerSemanticNode, int> body)
		=> WindowsAccessibility.Call(() => Current is { } node ? body(node) : UiaError.ElementNotAvailable);

	/// <summary>Runs an action on the item when <paramref name="pattern"/> applies to it.</summary>
	int Act(UiaPatterns pattern, Func<ImpellerSemanticNode, bool> action) => With(node =>
	{
		if (!UiaMapping.Patterns(node).HasFlag(pattern))
			return UiaError.InvalidOperation;
		if (!node.Enabled)
			return UiaError.ElementNotEnabled;
		return _bridge.Act(_ => action(node)) ? UiaError.Ok : UiaError.InvalidOperation;
	});

	bool Perform(ImpellerSemanticAction action) => _bridge.Act(root => ImpellerAccessibility.Perform(root, Id, action));

	/// <summary>A property as this provider reports it, the pattern properties (for change events) included.</summary>
	internal static object? PropertyOf(ImpellerSemanticNode node, int propertyId) => propertyId switch
	{
		UiaProperty.ValueValue => UiaMapping.Value(node),
		UiaProperty.ValueIsReadOnly => UiaMapping.ValueIsReadOnly(node),
		UiaProperty.RangeValueValue => node.Range?.Current,
		UiaProperty.ToggleState => UiaMapping.ToggleState(node),
		UiaProperty.SelectionItemIsSelected => UiaMapping.IsSelected(node),
		UiaProperty.ExpandCollapseState => UiaMapping.ExpandCollapseState(node),
		_ => UiaMapping.Property(node, propertyId),
	};

	internal static ComVariant Variant(object? value) => value switch
	{
		string s => ComVariant.Create(s),
		bool b => ComVariant.Create(b),
		int i => ComVariant.Create(i),
		double d => ComVariant.Create(d),
		_ => default,
	};

	static int Bool(int* destination, bool value)
	{
		*destination = value ? 1 : 0;
		return UiaError.Ok;
	}

	// ── IRawElementProviderSimple ───────────────────────────────────────────

	public int get_ProviderOptions(int* options)
	{
		*options = UiaConst.ServerSideProvider | UiaConst.UseComThreading;
		return UiaError.Ok;
	}

	public int GetPatternProvider(int patternId, nint* provider)
	{
		var p = (nint)provider;
		*provider = 0;
		return With(node =>
		{
			var wanted = patternId switch
			{
				UiaPattern.Invoke => UiaPatterns.Invoke,
				UiaPattern.Toggle => UiaPatterns.Toggle,
				UiaPattern.Value => UiaPatterns.Value,
				UiaPattern.RangeValue => UiaPatterns.RangeValue,
				UiaPattern.Selection => UiaPatterns.Selection,
				UiaPattern.SelectionItem => UiaPatterns.SelectionItem,
				UiaPattern.ExpandCollapse => UiaPatterns.ExpandCollapse,
				UiaPattern.Scroll => UiaPatterns.Scroll,
				UiaPattern.ScrollItem => UiaPatterns.ScrollItem,
				UiaPattern.Text => UiaPatterns.Text,
				_ => UiaPatterns.None,
			};
			var supported = wanted != UiaPatterns.None && UiaMapping.Patterns(node).HasFlag(wanted);
			// The Text pattern needs the field's text services.
			if (supported && wanted == UiaPatterns.Text && ImpellerAccessibility.Text(_bridge.Root, Id) is null)
				supported = false;
			return UiaCom.Out((nint*)p, supported ? this : null, UiaCom.IUnknown);
		});
	}

	public int GetPropertyValue(int propertyId, ComVariant* value)
	{
		var p = (nint)value;
		*value = default;
		return With(node =>
		{
			var destination = (ComVariant*)p;
			if (propertyId == UiaProperty.LabeledBy)
			{
				var label = node.LabeledById is { } labelId ? _bridge.Element(_bridge.Node(labelId)) : null;
				var pointer = UiaCom.Pointer(label, UiaCom.Simple);
				if (pointer != 0)
					*destination = ComVariant.CreateRaw(VarEnum.VT_UNKNOWN, pointer);
				return UiaError.Ok;
			}
			*destination = Variant(PropertyOf(node, propertyId));
			return UiaError.Ok;
		});
	}

	/// <summary>Null: only the fragment root has a host window.</summary>
	public int get_HostRawElementProvider(nint* provider)
	{
		*provider = 0;
		return UiaError.Ok;
	}

	// ── IRawElementProviderFragment ─────────────────────────────────────────

	public int Navigate(int direction, nint* element)
	{
		var p = (nint)element;
		*element = 0;
		return With(node =>
		{
			var target = UiaMapping.Navigate(node, (UiaNavigate)direction, _bridge.ChildrenOf, _bridge.Node, out var toRoot);
			object? provider = toRoot ? _bridge.RootProvider : _bridge.Element(target);
			return UiaCom.Out((nint*)p, provider, UiaCom.Fragment);
		});
	}

	public int GetRuntimeId(nint* runtimeId)
	{
		*runtimeId = 0;
		if (UiaMapping.RuntimeId(Id) is not { } ids)
			return UiaError.ElementNotAvailable;
		*runtimeId = OleAut.IntArray(ids);
		return UiaError.Ok;
	}

	public int get_BoundingRectangle(UiaRect* rect)
	{
		var p = (nint)rect;
		*rect = default;
		return With(node =>
		{
			*(UiaRect*)p = _bridge.ToScreen(node.Bounds);
			return UiaError.Ok;
		});
	}

	public int GetEmbeddedFragmentRoots(nint* roots)
	{
		*roots = 0;
		return UiaError.Ok;
	}

	public int SetFocus() => With(node =>
	{
		if (!node.IsFocusable)
			return UiaError.InvalidOperation;
		Perform(ImpellerSemanticAction.Focus);
		return UiaError.Ok;
	});

	public int get_FragmentRoot(nint* root) => UiaCom.Out(root, _bridge.RootProvider, UiaCom.FragmentRoot);

	// ── Invoke ──────────────────────────────────────────────────────────────

	public int Invoke() => Act(UiaPatterns.Invoke, _ => Perform(ImpellerSemanticAction.Activate));

	// ── Toggle ──────────────────────────────────────────────────────────────

	public int Toggle() => Act(UiaPatterns.Toggle, _ => Perform(ImpellerSemanticAction.Activate));

	public int get_ToggleState(int* state)
	{
		var p = (nint)state;
		return With(node =>
		{
			*(int*)p = UiaMapping.ToggleState(node);
			return UiaError.Ok;
		});
	}

	// ── Value ───────────────────────────────────────────────────────────────

	int IValueProvider.SetValue(char* value)
	{
		var text = value is null ? "" : new string(value);
		return With(node =>
		{
			if (UiaMapping.ValueIsReadOnly(node))
				return node.Enabled ? UiaError.InvalidOperation : UiaError.ElementNotEnabled;
			return _bridge.Act(root => ImpellerAccessibility.SetText(root, Id, text)) ? UiaError.Ok : UiaError.InvalidOperation;
		});
	}

	int IValueProvider.get_Value(nint* bstr)
	{
		var p = (nint)bstr;
		*bstr = 0;
		return With(node =>
		{
			*(nint*)p = OleAut.SysAllocString(UiaMapping.Value(node));
			return UiaError.Ok;
		});
	}

	int IValueProvider.get_IsReadOnly(int* readOnly)
	{
		var p = (nint)readOnly;
		return With(node => Bool((int*)p, UiaMapping.ValueIsReadOnly(node)));
	}

	// ── RangeValue ──────────────────────────────────────────────────────────

	int IRangeValueProvider.SetValue(double value) => With(node =>
	{
		if (node.Range is not { } range)
			return UiaError.InvalidOperation;
		if (UiaMapping.RangeIsReadOnly(node))
			return node.Enabled ? UiaError.InvalidOperation : UiaError.ElementNotEnabled;
		if (value < Math.Min(range.Minimum, range.Maximum) || value > Math.Max(range.Minimum, range.Maximum))
			return UiaError.InvalidArg;
		return _bridge.Act(_ => ImpellerSemanticActions.SetValue(node, value)) ? UiaError.Ok : UiaError.InvalidOperation;
	});

	int Range(double* destination, Func<ImpellerSemanticRange, double> read)
	{
		var p = (nint)destination;
		return With(node =>
		{
			if (node.Range is not { } range)
				return UiaError.InvalidOperation;
			*(double*)p = read(range);
			return UiaError.Ok;
		});
	}

	int IRangeValueProvider.get_Value(double* value) => Range(value, r => r.Current);

	int IRangeValueProvider.get_IsReadOnly(int* readOnly)
	{
		var p = (nint)readOnly;
		return With(node => Bool((int*)p, UiaMapping.RangeIsReadOnly(node)));
	}

	public int get_Maximum(double* value) => Range(value, r => r.Maximum);

	public int get_Minimum(double* value) => Range(value, r => r.Minimum);

	public int get_LargeChange(double* value) => Range(value, UiaMapping.LargeChange);

	public int get_SmallChange(double* value) => Range(value, UiaMapping.SmallChange);

	// ── Selection (a list, a tab bar, a radio group) ────────────────────────

	int ISelectionProvider.GetSelection(nint* selection)
	{
		var p = (nint)selection;
		*selection = 0;
		return With(node =>
		{
			var selected = Descendants(node.Id)
				.Where(n => UiaMapping.Patterns(n).HasFlag(UiaPatterns.SelectionItem) && UiaMapping.IsSelected(n))
				.Select(n => UiaCom.Pointer(_bridge.Element(n), UiaCom.Simple))
				.Where(pointer => pointer != 0)
				.ToList();
			*(nint*)p = OleAut.UnknownArray(selected);
			return UiaError.Ok;
		});
	}

	/// <summary>The items under a container (items sit in groups and scroll panes inside a list).</summary>
	IEnumerable<ImpellerSemanticNode> Descendants(string id)
	{
		foreach (var child in _bridge.ChildrenOf(id))
		{
			yield return child;
			foreach (var below in Descendants(child.Id))
				yield return below;
		}
	}

	public int get_CanSelectMultiple(int* value)
	{
		var p = (nint)value;
		return With(node => Bool((int*)p, UiaMapping.CanSelectMultiple(node)));
	}

	public int get_IsSelectionRequired(int* value)
	{
		var p = (nint)value;
		return With(node => Bool((int*)p, UiaMapping.IsSelectionRequired(node)));
	}

	// ── SelectionItem (a list item, a tab, a radio button) ──────────────────

	/// <summary>Choosing an item is tapping it, as a click would; an item already chosen is left alone.</summary>
	public int Select() => Act(UiaPatterns.SelectionItem, node => UiaMapping.IsSelected(node) || Perform(ImpellerSemanticAction.Activate));

	public int AddToSelection() => With(node =>
	{
		if (UiaMapping.IsSelected(node))
			return UiaError.Ok;
		var container = UiaMapping.SelectionContainer(node, _bridge.Node);
		var single = container is null || !UiaMapping.CanSelectMultiple(container);
		var someSelected = container is not null && Descendants(container.Id).Any(UiaMapping.IsSelected);
		if (single && someSelected)
			return UiaError.InvalidOperation;
		return Perform(ImpellerSemanticAction.Activate) ? UiaError.Ok : UiaError.InvalidOperation;
	});

	public int RemoveFromSelection() => With(node =>
	{
		if (!UiaMapping.IsSelected(node))
			return UiaError.Ok;
		var container = UiaMapping.SelectionContainer(node, _bridge.Node);
		if (container is null || !UiaMapping.CanSelectMultiple(container))
			return UiaError.InvalidOperation;
		return Perform(ImpellerSemanticAction.Activate) ? UiaError.Ok : UiaError.InvalidOperation;
	});

	public int get_IsSelected(int* value)
	{
		var p = (nint)value;
		return With(node => Bool((int*)p, UiaMapping.IsSelected(node)));
	}

	public int get_SelectionContainer(nint* container)
	{
		var p = (nint)container;
		*container = 0;
		return With(node => UiaCom.Out((nint*)p, _bridge.Element(UiaMapping.SelectionContainer(node, _bridge.Node)), UiaCom.Simple));
	}

	// ── ExpandCollapse ──────────────────────────────────────────────────────

	public int Expand() => Act(UiaPatterns.ExpandCollapse, node => node.Expanded == true || Perform(ImpellerSemanticAction.Expand));

	public int Collapse() => Act(UiaPatterns.ExpandCollapse, node => node.Expanded != true || Perform(ImpellerSemanticAction.Collapse));

	public int get_ExpandCollapseState(int* state)
	{
		var p = (nint)state;
		return With(node =>
		{
			*(int*)p = UiaMapping.ExpandCollapseState(node);
			return UiaError.Ok;
		});
	}

	// ── Scroll (a scroll pane) ──────────────────────────────────────────────

	public int Scroll(int horizontalAmount, int verticalAmount) => With(node =>
	{
		if (!UiaMapping.Patterns(node).HasFlag(UiaPatterns.Scroll))
			return UiaError.InvalidOperation;
		var horizontal = UiaMapping.ScrollAction((UiaScrollAmount)horizontalAmount, horizontal: true);
		var vertical = UiaMapping.ScrollAction((UiaScrollAmount)verticalAmount, horizontal: false);
		if ((horizontal is not null && !UiaMapping.Scrollable(node.Scroll, horizontal: true))
			|| (vertical is not null && !UiaMapping.Scrollable(node.Scroll, horizontal: false)))
			return UiaError.InvalidOperation;
		var done = true;
		if (horizontal is { } h)
			done &= Perform(h);
		if (vertical is { } v)
			done &= Perform(v);
		return done ? UiaError.Ok : UiaError.InvalidOperation;
	});

	/// <summary>The scene scrolls by pages, not to a percentage.</summary>
	public int SetScrollPercent(double horizontalPercent, double verticalPercent) => UiaError.InvalidOperation;

	int ScrollPercent(double* destination, bool horizontal)
	{
		var p = (nint)destination;
		return With(node =>
		{
			*(double*)p = UiaMapping.ScrollPercent(node.Scroll, horizontal, ImpellerAccessibility.ScrollPosition(_bridge.Root, Id));
			return UiaError.Ok;
		});
	}

	public int get_HorizontalScrollPercent(double* value) => ScrollPercent(value, horizontal: true);

	public int get_VerticalScrollPercent(double* value) => ScrollPercent(value, horizontal: false);

	int ViewSize(double* destination, bool horizontal)
	{
		var p = (nint)destination;
		return With(node =>
		{
			var pages = ImpellerAccessibility.ScrollPosition(_bridge.Root, Id)?.Pages ?? 1;
			*(double*)p = UiaMapping.Scrollable(node.Scroll, horizontal) ? 100.0 / Math.Max(1, pages) : 100;
			return UiaError.Ok;
		});
	}

	public int get_HorizontalViewSize(double* value) => ViewSize(value, horizontal: true);

	public int get_VerticalViewSize(double* value) => ViewSize(value, horizontal: false);

	public int get_HorizontallyScrollable(int* value)
	{
		var p = (nint)value;
		return With(node => Bool((int*)p, UiaMapping.Scrollable(node.Scroll, horizontal: true)));
	}

	public int get_VerticallyScrollable(int* value)
	{
		var p = (nint)value;
		return With(node => Bool((int*)p, UiaMapping.Scrollable(node.Scroll, horizontal: false)));
	}

	// ── ScrollItem ──────────────────────────────────────────────────────────

	public int ScrollIntoView() => With(_ =>
	{
		Perform(ImpellerSemanticAction.ShowOnScreen);
		return UiaError.Ok;
	});

	// ── Text (a field) ──────────────────────────────────────────────────────

	internal IImpellerSemanticText? TextServices => IsGone ? null : ImpellerAccessibility.Text(_bridge.Root, Id);

	int Ranges(nint* destination, Func<ImpellerSemanticNode, IImpellerSemanticText, IEnumerable<(int Start, int End)>> ranges)
	{
		var p = (nint)destination;
		*destination = 0;
		return With(node =>
		{
			if (TextServices is not { } text)
				return UiaError.InvalidOperation;
			var pointers = ranges(node, text)
				.Select(r => UiaCom.Pointer(new UiaTextRange(this, r.Start, r.End), UiaCom.TextRange))
				.Where(pointer => pointer != 0)
				.ToList();
			*(nint*)p = OleAut.UnknownArray(pointers);
			return UiaError.Ok;
		});
	}

	int ITextProvider.GetSelection(nint* ranges) => Ranges(ranges, (node, _) =>
	{
		var s = node.TextSelection ?? new ImpellerTextSelection(0, 0);
		return [(s.Start, s.Start + s.Length)];
	});

	public int GetVisibleRanges(nint* ranges) => Ranges(ranges, (_, text) =>
	{
		var (start, length) = text.VisibleRange;
		return [(start, start + length)];
	});

	/// <summary>A field has no child elements: any child asks for the whole text.</summary>
	public int RangeFromChild(nint child, nint* range) => get_DocumentRange(range);

	public int RangeFromPoint(UiaPoint point, nint* range)
	{
		var p = (nint)range;
		*range = 0;
		return With(_ =>
		{
			if (TextServices is not { } text)
				return UiaError.InvalidOperation;
			var offset = Math.Clamp(text.GetOffsetAtPoint(_bridge.FromScreen(point.X, point.Y)), 0, text.SemanticTextValue.Length);
			return UiaCom.Out((nint*)p, new UiaTextRange(this, offset, offset), UiaCom.TextRange);
		});
	}

	public int get_DocumentRange(nint* range)
	{
		var p = (nint)range;
		*range = 0;
		return With(_ => TextServices is { } text
			? UiaCom.Out((nint*)p, new UiaTextRange(this, 0, text.SemanticTextValue.Length), UiaCom.TextRange)
			: UiaError.InvalidOperation);
	}

	public int get_SupportedTextSelection(int* value)
	{
		*value = UiaConst.SupportedTextSelectionSingle;
		return UiaError.Ok;
	}
}

/// <summary>
/// A range of a field's text, [Start, End) in UTF-16 units, clamped to the text as it is when used. Movement is
/// <see cref="UiaTextNavigation"/>'s; bounds, selection and scrolling go to the field.
/// </summary>
[GeneratedComClass]
sealed unsafe partial class UiaTextRange : ITextRangeProvider
{
	readonly UiaElement _owner;
	int _start;
	int _end;

	public UiaTextRange(UiaElement owner, int start, int end)
	{
		_owner = owner;
		_start = Math.Min(start, end);
		_end = Math.Max(start, end);
	}

	/// <summary>Runs <paramref name="body"/> with the field's text, the range clamped to it.</summary>
	int With(Func<IImpellerSemanticText, IUiaText, int> body) => WindowsAccessibility.Call(() =>
	{
		if (_owner.TextServices is not { } services)
			return UiaError.ElementNotAvailable;
		var text = new SemanticTextSource(services);
		_start = Math.Clamp(_start, 0, text.Text.Length);
		_end = Math.Clamp(_end, _start, text.Text.Length);
		return body(services, text);
	});

	static int Endpoint(UiaTextRange range, int endpoint) => endpoint == 0 ? range._start : range._end;

	public int Clone(nint* range) => UiaCom.Out(range, new UiaTextRange(_owner, _start, _end), UiaCom.TextRange);

	public int Compare(ITextRangeProvider? range, int* same)
	{
		*same = range is UiaTextRange other && other._owner == _owner && other._start == _start && other._end == _end ? 1 : 0;
		return UiaError.Ok;
	}

	public int CompareEndpoints(int endpoint, ITextRangeProvider? target, int targetEndpoint, int* result)
	{
		if (target is not UiaTextRange other || other._owner != _owner)
			return UiaError.InvalidArg;
		*result = Endpoint(this, endpoint).CompareTo(Endpoint(other, targetEndpoint));
		return UiaError.Ok;
	}

	public int ExpandToEnclosingUnit(int unit) => With((_, text) =>
	{
		(_start, _end) = UiaTextNavigation.ExpandToEnclosingUnit(text, _start, _end, (UiaTextUnit)unit);
		return UiaError.Ok;
	});

	/// <summary>The text has one format, so no attribute value is ever found in part of it.</summary>
	public int FindAttribute(int attributeId, UiaVariant value, int backward, nint* range)
	{
		*range = 0;
		return UiaError.Ok;
	}

	public int FindText(nint bstrText, int backward, int ignoreCase, nint* range)
	{
		var p = (nint)range;
		*range = 0;
		var wanted = OleAut.ReadBstr(bstrText) ?? "";
		return With((_, text) =>
		{
			if (wanted.Length == 0)
				return UiaError.InvalidArg;
			var within = text.Text[_start.._end];
			var comparison = ignoreCase != 0 ? StringComparison.CurrentCultureIgnoreCase : StringComparison.CurrentCulture;
			var at = backward != 0 ? within.LastIndexOf(wanted, comparison) : within.IndexOf(wanted, comparison);
			if (at < 0)
				return UiaError.Ok;
			return UiaCom.Out((nint*)p, new UiaTextRange(_owner, _start + at, _start + at + wanted.Length), UiaCom.TextRange);
		});
	}

	public int GetAttributeValue(int attributeId, ComVariant* value)
	{
		var p = (nint)value;
		*value = default;
		return WindowsAccessibility.Call(() =>
		{
			var destination = (ComVariant*)p;
			if (attributeId == UiaConst.TextAttributeIsReadOnly && _owner.Bridge.Node(_owner.Id) is { } node)
			{
				*destination = ComVariant.Create(UiaMapping.ValueIsReadOnly(node));
				return UiaError.Ok;
			}
			// Anything else: UIA's "not supported" sentinel, so clients don't mistake it for a value.
			nint notSupported = 0;
			if (UiaNative.UiaGetReservedNotSupportedValue(&notSupported) >= 0 && notSupported != 0)
				*destination = ComVariant.CreateRaw(VarEnum.VT_UNKNOWN, notSupported);
			return UiaError.Ok;
		});
	}

	public int GetBoundingRectangles(nint* rectangles)
	{
		var p = (nint)rectangles;
		*rectangles = 0;
		return With((services, _) =>
		{
			var rects = services.GetRangeRects(_start, _end - _start);
			var values = new double[rects.Length * 4];
			for (var i = 0; i < rects.Length; i++)
			{
				var r = _owner.Bridge.ToScreen(rects[i]);
				values[i * 4] = r.Left;
				values[i * 4 + 1] = r.Top;
				values[i * 4 + 2] = r.Width;
				values[i * 4 + 3] = r.Height;
			}
			*(nint*)p = OleAut.DoubleArray(values);
			return UiaError.Ok;
		});
	}

	public int GetEnclosingElement(nint* element) => UiaCom.Out(element, _owner, UiaCom.Simple);

	public int GetText(int maxLength, nint* bstr)
	{
		var p = (nint)bstr;
		*bstr = 0;
		return With((_, text) =>
		{
			var length = _end - _start;
			if (maxLength >= 0)
				length = Math.Min(length, maxLength);
			*(nint*)p = OleAut.SysAllocString(text.Text.Substring(_start, length));
			return UiaError.Ok;
		});
	}

	public int Move(int unit, int count, int* moved)
	{
		var p = (nint)moved;
		return With((_, text) =>
		{
			*(int*)p = UiaTextNavigation.Move(text, ref _start, ref _end, (UiaTextUnit)unit, count);
			return UiaError.Ok;
		});
	}

	public int MoveEndpointByUnit(int endpoint, int unit, int count, int* moved)
	{
		var p = (nint)moved;
		return With((_, text) =>
		{
			*(int*)p = UiaTextNavigation.MoveEndpointByUnit(text, ref _start, ref _end, endpoint == 0, (UiaTextUnit)unit, count);
			return UiaError.Ok;
		});
	}

	public int MoveEndpointByRange(int endpoint, ITextRangeProvider? target, int targetEndpoint)
	{
		if (target is not UiaTextRange other || other._owner != _owner)
			return UiaError.InvalidArg;
		var position = Endpoint(other, targetEndpoint);
		if (endpoint == 0)
		{
			_start = position;
			_end = Math.Max(_end, _start);
		}
		else
		{
			_end = position;
			_start = Math.Min(_start, _end);
		}
		return UiaError.Ok;
	}

	public int Select() => With((_, _) =>
	{
		var id = _owner.Id;
		var (start, length) = (_start, _end - _start);
		return _owner.Bridge.Act(root => ImpellerAccessibility.SetSelection(root, id, start, length)) ? UiaError.Ok : UiaError.InvalidOperation;
	});

	/// <summary>A field has one selection.</summary>
	public int AddToSelection() => UiaError.InvalidOperation;

	public int RemoveFromSelection() => UiaError.InvalidOperation;

	public int ScrollIntoView(int alignToTop) => With((_, _) =>
	{
		var id = _owner.Id;
		_owner.Bridge.Act(root => ImpellerAccessibility.Perform(root, id, ImpellerSemanticAction.ShowOnScreen));
		return UiaError.Ok;
	});

	public int GetChildren(nint* children)
	{
		*children = OleAut.UnknownArray([]);
		return UiaError.Ok;
	}
}
