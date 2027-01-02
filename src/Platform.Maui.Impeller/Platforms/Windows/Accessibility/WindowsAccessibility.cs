using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Windows.Interop;

namespace Microsoft.Maui.Platform.Impeller.Windows.Accessibility;

/// <summary>
/// Narrator, NVDA, JAWS, Inspect and UI tests on Windows: the window's drawn scene as a UI Automation fragment tree.
/// The window answers WM_GETOBJECT with a fragment root (<see cref="UiaRoot"/>); each item of the semantics tree
/// (<see cref="ImpellerSemanticsMonitor"/>, scroll containers and offscreen items included) is a fragment
/// (<see cref="UiaElement"/>) kept by node id, nested as the tree is, with its properties and control patterns from
/// <see cref="UiaMapping"/>. The monitor's changes become UIA events: focus, property changes, structure, text, live
/// regions, dialogs opening; the app's announcements become notification events.
/// </summary>
sealed unsafe class WindowsAccessibility : IDisposable
{
	static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

	readonly nint _hwnd;
	readonly ImpellerSemanticsMonitor _monitor;
	readonly Func<double> _scale;
	readonly Dictionary<string, UiaElement> _elements = new();
	readonly UiaRoot _root;
	bool _disposed;
	bool _notificationsUnavailable;

	WindowsAccessibility(nint hwnd, ImpellerRoot root, Func<double> scale)
	{
		_hwnd = hwnd;
		_scale = scale;
		_monitor = new ImpellerSemanticsMonitor(root, new ImpellerSemanticsOptions(IncludeScrollContainers: true, IncludeOffscreen: true, Delay: TimeSpan.FromMilliseconds(100)));
		_monitor.Changed += OnChanged;
		_monitor.Requested += OnRequested;
		_root = new UiaRoot(this);
	}

	/// <summary>The bridge for one window, or null when it is turned off (MAUI_SKIA_A11Y=0).</summary>
	public static WindowsAccessibility? TryCreate(nint hwnd, ImpellerRoot root, Func<double> scale)
	{
		if (Environment.GetEnvironmentVariable("MAUI_SKIA_A11Y") is "0" or "false" or "off")
			return null;
		return new WindowsAccessibility(hwnd, root, scale);
	}

	internal nint Hwnd => _hwnd;

	internal ImpellerRoot Root => _monitor.Root;

	internal UiaRoot RootProvider => _root;

	internal bool IsDisposed => _disposed;

	// ── WM_GETOBJECT ────────────────────────────────────────────────────────

	/// <summary>Answers WM_GETOBJECT for UI Automation's root object; false for any other object id (DefWindowProc's).</summary>
	public bool TryGetObject(nint wParam, nint lParam, out nint result)
	{
		result = 0;
		if (_disposed || (int)(long)lParam != UiaConst.RootObjectId)
			return false;
		// A client asked: from now on the tree is diffed and changes become events.
		_monitor.IsActive = true;
		var provider = UiaCom.Pointer(_root, UiaCom.Simple);
		result = UiaNative.UiaReturnRawElementProvider(_hwnd, wParam, lParam, provider);
		if (provider != 0)
			Marshal.Release(provider);
		return true;
	}

	// ── The tree, for the providers ─────────────────────────────────────────

	internal ImpellerSemanticNode? Node(string id) => _disposed ? null : _monitor[id];

	internal IReadOnlyList<ImpellerSemanticNode> ChildrenOf(string? parentId) => _disposed ? [] : _monitor.ChildrenOf(parentId);

	internal ImpellerSemanticNode? Focused => _disposed ? null : _monitor.Focused;

	internal ImpellerSemanticNode? HitTest(Point window) => _disposed ? null : _monitor.HitTest(window);

	/// <summary>The provider of a node, made on first use and kept for the node's lifetime.</summary>
	internal UiaElement? Element(ImpellerSemanticNode? node)
	{
		if (node is null || _disposed)
			return null;
		if (!_elements.TryGetValue(node.Id, out var element))
		{
			element = new UiaElement(this, node);
			_elements[node.Id] = element;
		}
		return element;
	}

	/// <summary>Runs an action on the scene, then reads the tree again the next time it's asked for.</summary>
	internal bool Act(Func<ImpellerRoot, bool> action)
	{
		if (_disposed)
			return false;
		var done = action(_monitor.Root);
		_monitor.Invalidate();
		return done;
	}

	// ── Coordinates: scene units in the window <-> screen pixels ────────────

	internal UiaRect ToScreen(Rect window)
	{
		var scale = _scale();
		POINT origin = default;
		User32.ClientToScreen(_hwnd, &origin);
		return new UiaRect
		{
			Left = origin.X + window.X * scale,
			Top = origin.Y + window.Y * scale,
			Width = window.Width * scale,
			Height = window.Height * scale,
		};
	}

	internal Point FromScreen(double x, double y)
	{
		var scale = _scale();
		POINT origin = default;
		User32.ClientToScreen(_hwnd, &origin);
		return new Point((x - origin.X) / scale, (y - origin.Y) / scale);
	}

	// ── Calls from UI Automation ────────────────────────────────────────────

	/// <summary>
	/// Runs a provider call on the UI thread. With UseComThreading and the STA UI thread, UIA already calls there; a call
	/// that arrives on another thread is posted and waited for. If the UI thread doesn't get to it in time the call fails
	/// and the posted work is abandoned before it can start (it never writes to the caller's out parameters late).
	/// </summary>
	internal static int Call(Func<int> body)
	{
		if (WindowsPlatform.IsUiThread)
			return Guard(body);
		var state = 0; // 0 waiting, 1 running, 2 abandoned
		var result = UiaError.ElementNotAvailable;
		using var done = new ManualResetEventSlim();
		WindowsPlatform.Post(() =>
		{
			if (Interlocked.CompareExchange(ref state, 1, 0) != 0)
				return;
			result = Guard(body);
			done.Set();
		});
		if (done.Wait(CallTimeout))
			return result;
		if (Interlocked.CompareExchange(ref state, 2, 0) == 0)
			return UiaError.ElementNotAvailable;
		// It started just as the wait ran out: it is writing the result now.
		done.Wait();
		return result;
	}

	static int Guard(Func<int> body)
	{
		try
		{
			return body();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("UI Automation call", ex);
			return UiaError.ElementNotAvailable;
		}
	}

	// ── Changes -> UIA events ───────────────────────────────────────────────

	static bool ClientsListening => UiaNative.UiaClientsAreListening() != 0;

	void OnChanged(object? sender, ImpellerSemanticChanges changes)
	{
		if (_disposed)
			return;
		var listening = ClientsListening;
		foreach (var id in changes.Removed)
			Forget(id, listening);
		if (!listening)
		{
			foreach (var change in changes.Nodes.Where(c => _elements.ContainsKey(c.Node.Id)))
				_elements[change.Node.Id].Last = change.Node;
			return;
		}

		foreach (var parentId in changes.ChildrenChanged)
			RaiseStructureChanged(parentId);

		foreach (var change in changes.Nodes.Where(c => _elements.ContainsKey(c.Node.Id)))
		{
			var element = _elements[change.Node.Id];
			var before = element.Last;
			element.Last = change.Node;
			RaiseChanges(element, before, change);
		}

		if (changes.Screen is { Opened: true, RootId: { } dialogId } && Node(dialogId) is { Role: ImpellerSemanticRole.Dialog or ImpellerSemanticRole.Alert } dialog)
			Raise(Element(dialog), UiaEvent.WindowOpened);

		if (changes.FocusMoved && changes.FocusMovedTo is { } focused)
			Raise(Element(focused), UiaEvent.AutomationFocusChanged);
	}

	void Forget(string id, bool listening)
	{
		if (!_elements.Remove(id, out var element))
			return;
		element.IsGone = true;
		if (!listening)
			return;
		// UIA drops its references to the element, so clients holding it get ElementNotAvailable at once.
		var pointer = UiaCom.Pointer(element, UiaCom.Simple);
		if (pointer == 0)
			return;
		UiaNative.UiaDisconnectProvider(pointer);
		Marshal.Release(pointer);
	}

	void RaiseStructureChanged(string? parentId)
	{
		object? provider = parentId is null ? _root : Node(parentId) is { } parent ? Element(parent) : null;
		if (provider is null)
			return;
		var pointer = UiaCom.Pointer(provider, UiaCom.Simple);
		if (pointer == 0)
			return;
		var runtimeId = parentId is null ? null : UiaMapping.RuntimeId(parentId);
		if (runtimeId is null)
		{
			UiaNative.UiaRaiseStructureChangedEvent(pointer, UiaConst.ChildrenInvalidated, null, 0);
		}
		else
		{
			fixed (int* ids = runtimeId)
				UiaNative.UiaRaiseStructureChangedEvent(pointer, UiaConst.ChildrenInvalidated, ids, runtimeId.Length);
		}
		Marshal.Release(pointer);
	}

	void RaiseChanges(UiaElement element, ImpellerSemanticNode? before, ImpellerSemanticNodeChange change)
	{
		var node = change.Node;
		var kind = change.Kind;
		if (kind.HasFlag(ImpellerSemanticChangeKind.Name))
			RaiseProperty(element, UiaProperty.Name, before, node);
		if (kind.HasFlag(ImpellerSemanticChangeKind.Value))
		{
			if (UiaMapping.Patterns(node).HasFlag(UiaPatterns.Value))
				RaiseProperty(element, UiaProperty.ValueValue, before, node);
			if (node.IsEditable)
				Raise(element, UiaEvent.TextChanged);
		}
		if (kind.HasFlag(ImpellerSemanticChangeKind.State))
		{
			var patterns = UiaMapping.Patterns(node);
			if (before?.Enabled != node.Enabled)
				RaiseProperty(element, UiaProperty.IsEnabled, before, node);
			if (patterns.HasFlag(UiaPatterns.Toggle) && before?.Checked != node.Checked)
				RaiseProperty(element, UiaProperty.ToggleState, before, node);
			if (patterns.HasFlag(UiaPatterns.SelectionItem) && (before is null || UiaMapping.IsSelected(before) != UiaMapping.IsSelected(node)))
				RaiseProperty(element, UiaProperty.SelectionItemIsSelected, before, node);
			if (patterns.HasFlag(UiaPatterns.ExpandCollapse) && before?.Expanded != node.Expanded)
				RaiseProperty(element, UiaProperty.ExpandCollapseState, before, node);
			if (before?.ErrorText != node.ErrorText)
				RaiseProperty(element, UiaProperty.FullDescription, before, node);
		}
		if (kind.HasFlag(ImpellerSemanticChangeKind.Range) && node.Range is not null)
			RaiseProperty(element, UiaProperty.RangeValueValue, before, node);
		if (kind.HasFlag(ImpellerSemanticChangeKind.Offscreen))
			RaiseProperty(element, UiaProperty.IsOffscreen, before, node);
		if (kind.HasFlag(ImpellerSemanticChangeKind.Collection))
		{
			RaiseProperty(element, UiaProperty.PositionInSet, before, node);
			RaiseProperty(element, UiaProperty.SizeOfSet, before, node);
		}
		if (kind.HasFlag(ImpellerSemanticChangeKind.TextSelection) && node.IsEditable)
			Raise(element, UiaEvent.TextSelectionChanged);
		if (kind.HasFlag(ImpellerSemanticChangeKind.LiveRegion))
			Raise(element, UiaEvent.LiveRegionChanged);
	}

	void RaiseProperty(UiaElement element, int propertyId, ImpellerSemanticNode? before, ImpellerSemanticNode after)
	{
		// The by-value VARIANT must have ComVariant's layout (it always has on Windows' x86, x64 and ARM64).
		if (sizeof(UiaVariant) != sizeof(ComVariant))
			return;
		var pointer = UiaCom.Pointer(element, UiaCom.Simple);
		if (pointer == 0)
			return;
		var oldValue = before is null ? default : UiaElement.Variant(UiaElement.PropertyOf(before, propertyId));
		var newValue = UiaElement.Variant(UiaElement.PropertyOf(after, propertyId));
		UiaNative.UiaRaiseAutomationPropertyChangedEvent(pointer, propertyId, UiaVariant.From(oldValue), UiaVariant.From(newValue));
		oldValue.Dispose();
		newValue.Dispose();
		Marshal.Release(pointer);
	}

	static void Raise(object? provider, int eventId)
	{
		var pointer = UiaCom.Pointer(provider, UiaCom.Simple);
		if (pointer == 0)
			return;
		UiaNative.UiaRaiseAutomationEvent(pointer, eventId);
		Marshal.Release(pointer);
	}

	// ── Requests from the app ───────────────────────────────────────────────

	void OnRequested(object? sender, ImpellerSemanticRequest request)
	{
		if (_disposed || !ClientsListening)
			return;
		switch (request.Kind)
		{
			case ImpellerSemanticRequestKind.Announce when request.Text is { Length: > 0 } text:
				request.Handled = Notify(text, request.Politeness == ImpellerLiveSetting.Assertive);
				break;
			case ImpellerSemanticRequestKind.MoveAccessibilityFocus when request.Node is { } node:
				// Narrator and NVDA follow UIA focus events; the scene's keyboard focus is left where it is.
				Raise(Element(node), UiaEvent.AutomationFocusChanged);
				request.Handled = true;
				break;
		}
	}

	/// <summary>SemanticScreenReader.Announce as a UIA notification (Windows 10 1709 and later).</summary>
	bool Notify(string text, bool assertive)
	{
		if (_notificationsUnavailable)
			return false;
		var pointer = UiaCom.Pointer(_root, UiaCom.Simple);
		if (pointer == 0)
			return false;
		var display = OleAut.SysAllocString(text);
		var activity = OleAut.SysAllocString("MauiImpeller.Announce");
		try
		{
			var processing = assertive ? UiaConst.NotificationProcessingImportantAll : UiaConst.NotificationProcessingAll;
			return UiaNative.UiaRaiseNotificationEvent(pointer, UiaConst.NotificationKindOther, processing, display, activity) >= 0;
		}
		catch (EntryPointNotFoundException)
		{
			_notificationsUnavailable = true;
			return false;
		}
		finally
		{
			OleAut.SysFreeString(display);
			OleAut.SysFreeString(activity);
			Marshal.Release(pointer);
		}
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_monitor.Changed -= OnChanged;
		_monitor.Requested -= OnRequested;
		_monitor.Dispose();
		foreach (var element in _elements.Values)
			element.IsGone = true;
		// Windows asks for this on WM_DESTROY: UIA releases the root it was handed.
		UiaNative.UiaReturnRawElementProvider(_hwnd, 0, 0, 0);
		var pointer = UiaCom.Pointer(_root, UiaCom.Simple);
		if (pointer != 0)
		{
			UiaNative.UiaDisconnectProvider(pointer);
			Marshal.Release(pointer);
		}
		_elements.Clear();
	}
}
