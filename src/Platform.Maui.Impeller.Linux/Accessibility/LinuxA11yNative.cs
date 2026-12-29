using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Impeller.Linux.Accessibility;

/// <summary>
/// The GObject / GTK calls the accessibility bridge makes directly. GirCore 0.8 binds GTK's API but can't implement a
/// C interface's vfuncs from C# (its [Subclass] generator registers a class only, and the interface structs it exposes
/// are marshalled copies), so the proxy types are registered here with <c>g_type_register_static_simple</c> +
/// <c>g_type_add_interface_static</c> and their vtables filled with <see cref="UnmanagedCallersOnlyAttribute"/>
/// function pointers. Everything is <see cref="LibraryImportAttribute"/>: no reflection, no runtime marshalling stubs.
/// </summary>
static unsafe partial class LinuxA11yNative
{
	const string GObjectLib = "libgobject-2.0.so.0";
	const string GLibLib = "libglib-2.0.so.0";
	const string GtkLib = "libgtk-4.so.1";

	// ── GType ───────────────────────────────────────────────────────────────

	[StructLayout(LayoutKind.Sequential)]
	public struct GTypeQuery
	{
		public nuint Type;
		public nint TypeName;
		public uint ClassSize;
		public uint InstanceSize;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct GInterfaceInfo
	{
		public nint InterfaceInit;
		public nint InterfaceFinalize;
		public nint InterfaceData;
	}

	/// <summary>A GValue: its type and two 8-byte data words (what GLib's 64-bit layout is).</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct GValue
	{
		public nuint GType;
		public ulong Data0;
		public ulong Data1;
	}

	/// <summary>GtkAccessibleTextRange (4.14): a start and a length, in characters.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct TextRange
	{
		public nuint Start;
		public nuint Length;
	}

	public const nuint GTypeBoolean = 5 << 2;
	public const nuint GTypeInt = 6 << 2;
	public const nuint GTypeFloat = 14 << 2;
	public const nuint GTypeDouble = 15 << 2;
	public const nuint GTypeString = 16 << 2;

	[LibraryImport(GObjectLib, EntryPoint = "g_type_query")]
	public static partial void TypeQuery(nuint type, out GTypeQuery query);

	[LibraryImport(GObjectLib, EntryPoint = "g_type_register_static_simple")]
	public static partial nuint TypeRegisterStaticSimple(nuint parent, byte* name, uint classSize, nint classInit, uint instanceSize, nint instanceInit, int flags);

	[LibraryImport(GObjectLib, EntryPoint = "g_type_add_interface_static")]
	public static partial void TypeAddInterfaceStatic(nuint instanceType, nuint interfaceType, GInterfaceInfo* info);

	[LibraryImport(GObjectLib, EntryPoint = "g_type_from_name")]
	public static partial nuint TypeFromName(byte* name);

	[LibraryImport(GObjectLib, EntryPoint = "g_type_interface_peek_parent")]
	public static partial nint TypeInterfacePeekParent(nint iface);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_new_with_properties")]
	public static partial nint ObjectNewWithProperties(nuint type, uint count, byte** names, GValue* values);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_ref_sink")]
	public static partial nint ObjectRefSink(nint obj);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_ref")]
	public static partial nint ObjectRef(nint obj);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_unref")]
	public static partial void ObjectUnref(nint obj);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_init")]
	public static partial GValue* ValueInit(GValue* value, nuint type);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_unset")]
	public static partial void ValueUnset(GValue* value);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_enum")]
	public static partial void ValueSetEnum(GValue* value, int v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_int")]
	public static partial void ValueSetInt(GValue* value, int v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_boolean")]
	public static partial void ValueSetBoolean(GValue* value, int v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_double")]
	public static partial void ValueSetDouble(GValue* value, double v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_float")]
	public static partial void ValueSetFloat(GValue* value, float v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_string")]
	public static partial void ValueSetString(GValue* value, byte* v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_get_string")]
	public static partial byte* ValueGetString(GValue* value);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_get_int")]
	public static partial int ValueGetInt(GValue* value);

	// ── GLib memory ─────────────────────────────────────────────────────────

	[LibraryImport(GLibLib, EntryPoint = "g_malloc0")]
	public static partial void* Malloc0(nuint size);

	[LibraryImport(GLibLib, EntryPoint = "g_free")]
	public static partial void Free(void* mem);

	[LibraryImport(GLibLib, EntryPoint = "g_hash_table_new_full")]
	public static partial nint HashTableNewFull(nint hash, nint equal, nint keyDestroy, nint valueDestroy);

	[LibraryImport(GLibLib, EntryPoint = "g_hash_table_add")]
	public static partial int HashTableAdd(nint table, void* key);

	[LibraryImport(GLibLib, EntryPoint = "g_hash_table_get_keys_as_array")]
	public static partial void** HashTableGetKeysAsArray(nint table, out uint length);

	[LibraryImport(GLibLib, EntryPoint = "g_hash_table_unref")]
	public static partial void HashTableUnref(nint table);

	/// <summary>An exported GLib function's address (g_str_hash and friends, passed to GLib as callbacks).</summary>
	public static nint GLibExport(string name) => NativeLibrary.GetExport(NativeLibrary.Load(GLibLib), name);

	[LibraryImport(GLibLib, EntryPoint = "g_bytes_new_take")]
	public static partial nint BytesNewTake(byte* data, nuint size);

	// ── GTK ─────────────────────────────────────────────────────────────────

	[LibraryImport(GtkLib, EntryPoint = "gtk_get_minor_version")]
	public static partial uint GetMinorVersion();

	[LibraryImport(GtkLib, EntryPoint = "gtk_fixed_get_type")]
	public static partial nuint FixedGetType();

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_get_type")]
	public static partial nuint AccessibleGetType();

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_range_get_type")]
	public static partial nuint AccessibleRangeGetType();

	[LibraryImport(GtkLib, EntryPoint = "gtk_editable_get_type")]
	public static partial nuint EditableGetType();

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_role_get_type")]
	public static partial nuint AccessibleRoleGetType();

	[LibraryImport(GtkLib, EntryPoint = "gtk_editable_install_properties")]
	public static partial uint EditableInstallProperties(nint objectClass, uint firstProp);

	[LibraryImport(GtkLib, EntryPoint = "gtk_fixed_put")]
	public static partial void FixedPut(nint fixedWidget, nint widget, double x, double y);

	[LibraryImport(GtkLib, EntryPoint = "gtk_fixed_remove")]
	public static partial void FixedRemove(nint fixedWidget, nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_insert_after")]
	public static partial void WidgetInsertAfter(nint widget, nint parent, nint previousSibling);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_parent")]
	public static partial nint WidgetGetParent(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_prev_sibling")]
	public static partial nint WidgetGetPrevSibling(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_can_target")]
	public static partial void WidgetSetCanTarget(nint widget, int canTarget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_focusable")]
	public static partial void WidgetSetFocusable(nint widget, int focusable);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_can_focus")]
	public static partial void WidgetSetCanFocus(nint widget, int canFocus);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_grab_focus")]
	public static partial int WidgetGrabFocus(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_has_focus")]
	public static partial int WidgetHasFocus(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_root")]
	public static partial nint WidgetGetRoot(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_window_get_focus")]
	public static partial nint WindowGetFocus(nint window);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_class_install_action")]
	public static partial void WidgetClassInstallAction(nint widgetClass, byte* actionName, byte* parameterType, nint activate);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_action_set_enabled")]
	public static partial void WidgetActionSetEnabled(nint widget, byte* actionName, int enabled);

	[LibraryImport(GtkLib, EntryPoint = "gtk_overlay_add_overlay")]
	public static partial void OverlayAddOverlay(nint overlay, nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_overlay_remove_overlay")]
	public static partial void OverlayRemoveOverlay(nint overlay, nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_update_property_value")]
	public static partial void AccessibleUpdatePropertyValue(nint accessible, int count, int* properties, GValue* values);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_update_state_value")]
	public static partial void AccessibleUpdateStateValue(nint accessible, int count, int* states, GValue* values);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_update_relation_value")]
	public static partial void AccessibleUpdateRelationValue(nint accessible, int count, int* relations, GValue* values);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_reset_property")]
	public static partial void AccessibleResetProperty(nint accessible, int property);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_reset_relation")]
	public static partial void AccessibleResetRelation(nint accessible, int relation);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_reset_state")]
	public static partial void AccessibleResetState(nint accessible, int state);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_announce")]
	public static partial void AccessibleAnnounce(nint accessible, byte* message, int priority);

	// GtkAccessibleText (4.14)
	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_text_get_type")]
	public static partial nuint AccessibleTextGetType();

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_text_update_caret_position")]
	public static partial void AccessibleTextUpdateCaretPosition(nint accessible);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_text_update_selection_bound")]
	public static partial void AccessibleTextUpdateSelectionBound(nint accessible);

	[LibraryImport(GtkLib, EntryPoint = "gtk_accessible_text_update_contents")]
	public static partial void AccessibleTextUpdateContents(nint accessible, int change, uint start, uint end);

	// ── Helpers ─────────────────────────────────────────────────────────────

	/// <summary>A NUL-terminated UTF-8 copy of <paramref name="text"/> on the GLib heap (free with <see cref="Free"/>).</summary>
	public static byte* Utf8Dup(string text)
	{
		var count = System.Text.Encoding.UTF8.GetByteCount(text);
		var buffer = (byte*)Malloc0((nuint)count + 1);
		System.Text.Encoding.UTF8.GetBytes(text, new Span<byte>(buffer, count));
		return buffer;
	}

	public static string? FromUtf8(byte* text) => text is null ? null : Marshal.PtrToStringUTF8((nint)text);

	/// <summary>Writes a function pointer into a vtable slot.</summary>
	public static void SetSlot(nint table, int offset, void* function) => *(void**)(table + offset) = function;

	public static T Slot<T>(nint table, int offset) where T : unmanaged => *(T*)(table + offset);
}
