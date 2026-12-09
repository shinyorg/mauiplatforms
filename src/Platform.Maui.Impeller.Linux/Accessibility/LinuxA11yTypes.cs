using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Microsoft.Maui.Platform.Impeller.Linux.Accessibility.LinuxA11yNative;

namespace Microsoft.Maui.Platform.Impeller.Linux.Accessibility;

/// <summary>
/// The three GTypes the bridge's proxies are instances of, registered once:
/// <list type="bullet">
/// <item><c>MauiImpellerA11yNode</c> (a <c>GtkFixed</c> subclass): every item. It re-implements <c>GtkAccessible</c> for its
/// platform state (focusable / focused follow the scene, not GTK focus, which stays on the GL area) and its bounds (the
/// item's rectangle relative to its accessible parent), and installs widget actions (click, increment, ...) that GTK's
/// AT-SPI backend exports as the Action interface.</item>
/// <item><c>MauiImpellerA11yRange</c>: adds <c>GtkAccessibleRange</c> (AT-SPI Value is settable) for sliders and steppers.</item>
/// <item><c>MauiImpellerA11yText</c>: adds <c>GtkAccessibleText</c> (4.14: contents, caret, selection) and <c>GtkEditable</c>
/// (AT-SPI EditableText: set / insert / delete text) for text fields.</item>
/// </list>
/// Why widgets and not plain GObjects implementing GtkAccessible: GTK 4.14's AT-SPI backend only emits focus and
/// platform-state events for widgets (<c>gtk_at_spi_context_platform_change</c> returns early otherwise) and only
/// offers an Action interface for widgets; see docs/skia/accessibility-linux.md.
/// </summary>
static unsafe class LinuxA11yTypes
{
	// GtkAccessibleInterface (4.10+): GTypeInterface (16 bytes), then the vfuncs.
	const int AccGetPlatformState = 24;
	const int AccGetBounds = 56;
	// GtkAccessibleRangeInterface
	const int RangeSetCurrentValue = 16;
	// GtkAccessibleTextInterface (4.14 has the first six)
	const int TextGetContents = 16;
	const int TextGetContentsAt = 24;
	const int TextGetCaretPosition = 32;
	const int TextGetSelection = 40;
	const int TextGetAttributes = 48;
	const int TextGetDefaultAttributes = 56;
	// 4.16
	const int TextGetExtents = 64;
	const int TextGetOffset = 72;
	// 4.22
	const int TextSetCaretPosition = 80;
	const int TextSetSelection = 88;
	const int AccGetAccessibleId = 64;
	// GtkEditableInterface
	const int EditGetText = 40;
	const int EditDoInsertText = 48;
	const int EditDoDeleteText = 56;
	const int EditGetSelectionBounds = 64;
	const int EditSetSelectionBounds = 72;
	const int EditGetDelegate = 80;
	// GObjectClass
	const int ObjectSetProperty = 24;
	const int ObjectGetProperty = 32;
	const uint EditableFirstProp = 1;

	/// <summary>The widget actions every item has (disabled where the item can't do them), in the order AT-SPI should list them.</summary>
	public static readonly string[] Actions = ["click", "increment", "decrement", "showmenu", "focus", "scroll-into-view"];

	/// <summary>The order the actions are installed in (see <see cref="InstallOrder"/>).</summary>
	static string[] _installOrder = Actions;

	static bool _registered;
	static nint _parentGetPlatformState;
	static nint _parentGetBounds;

	public static nuint NodeType { get; private set; }
	public static nuint RangeType { get; private set; }
	public static nuint TextType { get; private set; }

	/// <summary>Answers the vfuncs for one proxy instance (set by the bridge).</summary>
	public static Func<nint, LinuxAccessibleNode?>? Lookup { get; set; }

	public static void EnsureRegistered()
	{
		if (_registered)
			return;
		_registered = true;
		var parent = FixedGetType();
		TypeQuery(parent, out var query);
		_installOrder = InstallOrder();

		fixed (byte* name = "MauiImpellerA11yNode\0"u8)
			NodeType = TypeRegisterStaticSimple(parent, name, query.ClassSize, (nint)(delegate* unmanaged<nint, nint, void>)&NodeClassInit, query.InstanceSize, 0, 0);
		AddInterface(NodeType, AccessibleGetType(), &AccessibleInit);

		fixed (byte* name = "MauiImpellerA11yRange\0"u8)
			RangeType = TypeRegisterStaticSimple(NodeType, name, query.ClassSize, 0, query.InstanceSize, 0, 0);
		AddInterface(RangeType, AccessibleRangeGetType(), &RangeInit);

		fixed (byte* name = "MauiImpellerA11yText\0"u8)
			TextType = TypeRegisterStaticSimple(NodeType, name, query.ClassSize, (nint)(delegate* unmanaged<nint, nint, void>)&TextClassInit, query.InstanceSize, 0, 0);
		AddInterface(TextType, AccessibleTextGetType(), &TextInit);
		AddInterface(TextType, EditableGetType(), &EditableInit);
	}

	static void AddInterface(nuint type, nuint iface, delegate* unmanaged<nint, nint, void> init)
	{
		var info = new GInterfaceInfo { InterfaceInit = (nint)init };
		TypeAddInterfaceStatic(type, iface, &info);
	}

	/// <summary>A new proxy of <paramref name="type"/> with an accessible role (construct-only in GTK), owned by the caller.</summary>
	public static nint Create(nuint type, Gtk.AccessibleRole role)
	{
		GValue value = default;
		ValueInit(&value, AccessibleRoleGetType());
		ValueSetEnum(&value, (int)role);
		nint widget;
		fixed (byte* name = "accessible-role\0"u8)
		{
			var names = stackalloc byte*[1];
			names[0] = name;
			widget = ObjectNewWithProperties(type, 1, names, &value);
		}
		ValueUnset(&value);
		ObjectRefSink(widget);
		// Pointer input stays with the GL area the scene is drawn into. Proxies take GTK focus only when the bridge gives
		// it (the scene's focused item; see LinuxAccessibility.SyncFocus).
		WidgetSetCanTarget(widget, 0);
		WidgetSetFocusable(widget, 0);
		return widget;
	}

	// ── Class and interface init ────────────────────────────────────────────

	[UnmanagedCallersOnly]
	static void NodeClassInit(nint klass, nint data)
	{
		foreach (var action in _installOrder)
		{
			var name = Utf8Dup(action);
			WidgetClassInstallAction(klass, name, null, (nint)(delegate* unmanaged<nint, byte*, nint, void>)&OnAction);
			Free(name);
		}
	}

	/// <summary>
	/// GTK 4.14 lists a widget's actions to AT-SPI as the keys of a GHashTable (gtk_action_muxer_list_actions) filled
	/// from the class's action list, which holds them newest first. So the order AT-SPI clients see (and what
	/// doAction(0) runs) is GLib's hash order, not ours. To put "click" first (and the rest in <see cref="Actions"/>
	/// order) the install order is chosen here by running the same GLib hash table over every permutation: GLib's own
	/// code decides, so this follows whatever GLib version is loaded.
	/// </summary>
	static string[] InstallOrder()
	{
		var hash = GLibExport("g_str_hash");
		var equal = GLibExport("g_str_equal");
		var names = Actions.Select(a => (Name: a, Utf8: (nint)Utf8Dup(a))).ToArray();
		try
		{
			var best = Actions;
			var bestScore = -1;
			foreach (var order in Permutations(Enumerable.Range(0, names.Length).ToArray()))
			{
				var score = Score(ListedOrder(hash, equal, names, order));
				if (score > bestScore)
				{
					bestScore = score;
					best = order.Select(i => names[i].Name).ToArray();
				}
				if (score == Actions.Length)
					return best;
			}
			return best;
		}
		finally
		{
			foreach (var name in names)
				Free((void*)name.Utf8);
		}
	}

	/// <summary>How many actions, from the first, come out where <see cref="Actions"/> wants them.</summary>
	static int Score(string[] listed) => listed.Zip(Actions).TakeWhile(p => p.First == p.Second).Count();

	static string[] ListedOrder(nint hash, nint equal, (string Name, nint Utf8)[] names, int[] installOrder)
	{
		var table = HashTableNewFull(hash, equal, 0, 0);
		foreach (var index in installOrder.Reverse())
			HashTableAdd(table, (void*)names[index].Utf8);
		var keys = HashTableGetKeysAsArray(table, out var length);
		var listed = Enumerable.Range(0, (int)length).Select(i => names.First(n => n.Utf8 == (nint)keys[i]).Name).ToArray();
		Free(keys);
		HashTableUnref(table);
		return listed;
	}

	static IEnumerable<int[]> Permutations(int[] items)
	{
		if (items.Length <= 1)
		{
			yield return items;
			yield break;
		}
		for (var i = 0; i < items.Length; i++)
		{
			var rest = items.Where((_, j) => j != i).ToArray();
			foreach (var tail in Permutations(rest))
				yield return [items[i], .. tail];
		}
	}

	[UnmanagedCallersOnly]
	static void TextClassInit(nint klass, nint data)
	{
		SetSlot(klass, ObjectSetProperty, (delegate* unmanaged<nint, uint, GValue*, nint, void>)&SetProperty);
		SetSlot(klass, ObjectGetProperty, (delegate* unmanaged<nint, uint, GValue*, nint, void>)&GetProperty);
		EditableInstallProperties(klass, EditableFirstProp);
	}

	[UnmanagedCallersOnly]
	static void AccessibleInit(nint iface, nint data)
	{
		// The vtable starts as a copy of GtkWidget's; keep its answers for anything that isn't a proxy (the layer).
		_parentGetPlatformState = Slot<nint>(iface, AccGetPlatformState);
		_parentGetBounds = Slot<nint>(iface, AccGetBounds);
		SetSlot(iface, AccGetPlatformState, (delegate* unmanaged<nint, int, int>)&GetPlatformState);
		SetSlot(iface, AccGetBounds, (delegate* unmanaged<nint, int*, int*, int*, int*, int>)&GetBounds);
		// The interface struct is as large as the running GTK's: later slots only exist on later versions.
		if (GetMinorVersion() >= 22)
			SetSlot(iface, AccGetAccessibleId, (delegate* unmanaged<nint, byte*>)&GetAccessibleId);
	}

	[UnmanagedCallersOnly]
	static void RangeInit(nint iface, nint data)
		=> SetSlot(iface, RangeSetCurrentValue, (delegate* unmanaged<nint, double, int>)&SetCurrentValue);

	[UnmanagedCallersOnly]
	static void TextInit(nint iface, nint data)
	{
		SetSlot(iface, TextGetContents, (delegate* unmanaged<nint, uint, uint, nint>)&GetContents);
		SetSlot(iface, TextGetContentsAt, (delegate* unmanaged<nint, uint, int, uint*, uint*, nint>)&GetContentsAt);
		SetSlot(iface, TextGetCaretPosition, (delegate* unmanaged<nint, uint>)&GetCaretPosition);
		SetSlot(iface, TextGetSelection, (delegate* unmanaged<nint, nuint*, TextRange**, int>)&GetSelection);
		SetSlot(iface, TextGetAttributes, (delegate* unmanaged<nint, uint, nuint*, TextRange**, byte***, byte***, int>)&GetAttributes);
		SetSlot(iface, TextGetDefaultAttributes, (delegate* unmanaged<nint, byte***, byte***, void>)&GetDefaultAttributes);
		var minor = GetMinorVersion();
		if (minor >= 16)
		{
			SetSlot(iface, TextGetExtents, (delegate* unmanaged<nint, uint, uint, float*, int>)&GetExtents);
			SetSlot(iface, TextGetOffset, (delegate* unmanaged<nint, float*, uint*, int>)&GetOffset);
		}
		if (minor >= 22)
		{
			SetSlot(iface, TextSetCaretPosition, (delegate* unmanaged<nint, uint, int>)&SetCaretPosition);
			SetSlot(iface, TextSetSelection, (delegate* unmanaged<nint, nuint, TextRange*, int>)&SetTextSelection);
		}
	}

	[UnmanagedCallersOnly]
	static void EditableInit(nint iface, nint data)
	{
		SetSlot(iface, EditGetText, (delegate* unmanaged<nint, byte*>)&EditableGetText);
		SetSlot(iface, EditDoInsertText, (delegate* unmanaged<nint, byte*, int, int*, void>)&EditableInsertText);
		SetSlot(iface, EditDoDeleteText, (delegate* unmanaged<nint, int, int, void>)&EditableDeleteText);
		SetSlot(iface, EditGetSelectionBounds, (delegate* unmanaged<nint, int*, int*, int>)&EditableGetSelectionBounds);
		SetSlot(iface, EditSetSelectionBounds, (delegate* unmanaged<nint, int, int, void>)&EditableSetSelectionBounds);
		SetSlot(iface, EditGetDelegate, (delegate* unmanaged<nint, nint>)&EditableGetDelegate);
	}

	// ── GtkAccessible ───────────────────────────────────────────────────────

	static LinuxAccessibleNode? Find(nint self)
	{
		try
		{
			return Lookup?.Invoke(self);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("accessibility", ex);
			return null;
		}
	}

	[UnmanagedCallersOnly]
	static int GetPlatformState(nint self, int state)
	{
		var node = Find(self);
		if (node is null)
			return _parentGetPlatformState == 0 ? 0 : ((delegate* unmanaged<nint, int, int>)_parentGetPlatformState)(self, state);
		return node.PlatformState((Gtk.AccessiblePlatformState)state) ? 1 : 0;
	}

	[UnmanagedCallersOnly]
	static int GetBounds(nint self, int* x, int* y, int* width, int* height)
	{
		var node = Find(self);
		if (node is null)
			return _parentGetBounds == 0 ? 0 : ((delegate* unmanaged<nint, int*, int*, int*, int*, int>)_parentGetBounds)(self, x, y, width, height);
		var r = node.RelativeBounds;
		*x = (int)Math.Round(r.X);
		*y = (int)Math.Round(r.Y);
		*width = Math.Max(0, (int)Math.Round(r.Width));
		*height = Math.Max(0, (int)Math.Round(r.Height));
		return 1;
	}

	/// <summary>GTK 4.22+: the AT-SPI AccessibleId (UI tests find items by it): the view's AutomationId.</summary>
	[UnmanagedCallersOnly]
	static byte* GetAccessibleId(nint self) => Find(self)?.Node.AutomationId is { Length: > 0 } id ? Utf8Dup(id) : null;

	[UnmanagedCallersOnly]
	static void OnAction(nint widget, byte* actionName, nint parameter)
	{
		var node = Find(widget);
		var name = FromUtf8(actionName);
		if (node is null || name is null)
			return;
		Guard(() => node.DoAction(name));
	}

	static void Guard(Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("accessibility action", ex);
		}
	}

	// ── GtkAccessibleRange ──────────────────────────────────────────────────

	[UnmanagedCallersOnly]
	static int SetCurrentValue(nint self, double value)
	{
		var node = Find(self);
		var done = false;
		if (node is not null)
			Guard(() => done = node.SetValue(value));
		return done ? 1 : 0;
	}

	// ── GtkAccessibleText ───────────────────────────────────────────────────

	/// <summary>GTK reads the contents as a NUL-terminated string: the bytes include the terminator.</summary>
	static nint Bytes(string text)
	{
		var count = System.Text.Encoding.UTF8.GetByteCount(text);
		return BytesNewTake(Utf8Dup(text), (nuint)count + 1);
	}

	[UnmanagedCallersOnly]
	static nint GetContents(nint self, uint start, uint end)
	{
		var text = Find(self)?.Text ?? "";
		return Bytes(LinuxA11yText.Slice(text, start, end));
	}

	[UnmanagedCallersOnly]
	static nint GetContentsAt(nint self, uint offset, int granularity, uint* start, uint* end)
	{
		var node = Find(self);
		var text = node?.Text ?? "";
		var (s, e) = LinuxA11yText.Boundary(node, text, offset, (Gtk.AccessibleTextGranularity)granularity);
		if (start is not null)
			*start = s;
		if (end is not null)
			*end = e;
		return Bytes(LinuxA11yText.Slice(text, s, e));
	}

	[UnmanagedCallersOnly]
	static uint GetCaretPosition(nint self) => Find(self)?.CaretCharacters ?? 0;

	[UnmanagedCallersOnly]
	static int GetSelection(nint self, nuint* count, TextRange** ranges)
	{
		if (count is null || ranges is null)
			return 0;
		*count = 0;
		*ranges = null;
		var selection = Find(self)?.SelectionCharacters;
		if (selection is not { } s || s.Length == 0)
			return 0;
		var range = (TextRange*)Malloc0((nuint)sizeof(TextRange));
		range->Start = s.Start;
		range->Length = s.Length;
		*count = 1;
		*ranges = range;
		return 1;
	}

	[UnmanagedCallersOnly]
	static int GetAttributes(nint self, uint offset, nuint* count, TextRange** ranges, byte*** names, byte*** values)
	{
		// No text attributes (font runs) yet. Every out parameter is optional (may be NULL).
		if (count is not null)
			*count = 0;
		if (ranges is not null)
			*ranges = null;
		if (names is not null)
			*names = null;
		if (values is not null)
			*values = null;
		return 0;
	}

	/// <summary>No default attributes: empty NULL-terminated arrays (GTK frees them with g_strfreev).</summary>
	[UnmanagedCallersOnly]
	static void GetDefaultAttributes(nint self, byte*** names, byte*** values)
	{
		if (names is not null)
			*names = (byte**)Malloc0((nuint)sizeof(nint));
		if (values is not null)
			*values = (byte**)Malloc0((nuint)sizeof(nint));
	}

	/// <summary>GTK 4.16+: a range's box (graphene_rect_t: x, y, width, height floats) relative to the item.</summary>
	[UnmanagedCallersOnly]
	static int GetExtents(nint self, uint start, uint end, float* extents)
	{
		var node = Find(self);
		if (node?.RangeBounds(start, end) is not { } r)
			return 0;
		extents[0] = (float)r.X;
		extents[1] = (float)r.Y;
		extents[2] = (float)r.Width;
		extents[3] = (float)r.Height;
		return 1;
	}

	/// <summary>The offset under a point: the scene has no text hit test for bridges yet.</summary>
	[UnmanagedCallersOnly]
	static int GetOffset(nint self, float* point, uint* offset)
	{
		*offset = 0;
		return 0;
	}

	[UnmanagedCallersOnly]
	static int SetCaretPosition(nint self, uint offset)
	{
		var node = Find(self);
		if (node is null)
			return 0;
		Guard(() => node.SetSelection((int)offset, (int)offset));
		return 1;
	}

	[UnmanagedCallersOnly]
	static int SetTextSelection(nint self, nuint index, TextRange* range)
	{
		var node = Find(self);
		if (node is null || index != 0 || range is null)
			return 0;
		var start = (int)range->Start;
		var end = (int)(range->Start + range->Length);
		Guard(() => node.SetSelection(start, end));
		return 1;
	}

	// ── GtkEditable (AT-SPI EditableText) ───────────────────────────────────

	[UnmanagedCallersOnly]
	static byte* EditableGetText(nint self) => Find(self) is { } node ? node.TextUtf8 : null;

	[UnmanagedCallersOnly]
	static void EditableInsertText(nint self, byte* text, int length, int* position)
	{
		var node = Find(self);
		if (node is null || text is null)
			return;
		var inserted = length < 0 ? FromUtf8(text) ?? "" : System.Text.Encoding.UTF8.GetString(text, length);
		var at = *position;
		Guard(() => *position = node.InsertText(inserted, at));
	}

	[UnmanagedCallersOnly]
	static void EditableDeleteText(nint self, int start, int end)
	{
		var node = Find(self);
		if (node is not null)
			Guard(() => node.DeleteText(start, end));
	}

	[UnmanagedCallersOnly]
	static int EditableGetSelectionBounds(nint self, int* start, int* end)
	{
		var node = Find(self);
		var caret = (int)(node?.CaretCharacters ?? 0);
		var selection = node?.SelectionCharacters;
		*start = selection is { } s ? (int)s.Start : caret;
		*end = selection is { } e ? (int)(e.Start + e.Length) : caret;
		return *start != *end ? 1 : 0;
	}

	[UnmanagedCallersOnly]
	static void EditableSetSelectionBounds(nint self, int start, int end)
	{
		var node = Find(self);
		if (node is not null)
			Guard(() => node.SetSelection(start, end));
	}

	[UnmanagedCallersOnly]
	static nint EditableGetDelegate(nint self) => 0;

	// GtkEditable's properties (gtk_editable_install_properties order).
	const uint PropText = EditableFirstProp;
	const uint PropCursorPosition = EditableFirstProp + 1;
	const uint PropSelectionBound = EditableFirstProp + 2;
	const uint PropEditable = EditableFirstProp + 3;
	const uint PropWidthChars = EditableFirstProp + 4;
	const uint PropMaxWidthChars = EditableFirstProp + 5;
	const uint PropXAlign = EditableFirstProp + 6;
	const uint PropEnableUndo = EditableFirstProp + 7;

	[UnmanagedCallersOnly]
	static void GetProperty(nint obj, uint id, GValue* value, nint pspec)
	{
		var node = Find(obj);
		switch (id)
		{
			case PropText:
				ValueSetString(value, node is null ? null : node.TextUtf8);
				break;
			case PropCursorPosition:
				ValueSetInt(value, (int)(node?.CaretCharacters ?? 0));
				break;
			case PropSelectionBound:
				ValueSetInt(value, node?.SelectionCharacters is { } s ? (int)s.Start : (int)(node?.CaretCharacters ?? 0));
				break;
			case PropEditable:
				ValueSetBoolean(value, node is { IsWritable: true } ? 1 : 0);
				break;
			case PropWidthChars:
			case PropMaxWidthChars:
				ValueSetInt(value, -1);
				break;
			case PropXAlign:
				ValueSetFloat(value, 0);
				break;
			case PropEnableUndo:
				ValueSetBoolean(value, 1);
				break;
		}
	}

	[UnmanagedCallersOnly]
	static void SetProperty(nint obj, uint id, GValue* value, nint pspec)
	{
		var node = Find(obj);
		if (node is null)
			return;
		if (id == PropText)
		{
			var text = FromUtf8(ValueGetString(value)) ?? "";
			Guard(() => node.ReplaceText(text));
		}
		else if (id == PropCursorPosition)
		{
			var position = ValueGetInt(value);
			Guard(() => node.SetSelection(position, position));
		}
	}
}
