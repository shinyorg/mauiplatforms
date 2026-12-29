using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.LinuxHost;

// Compiled into both drawn backends' Linux hosts (Platform.Maui.Skia.Linux, Platform.Maui.Impeller.Linux), each with its
// own internal copy. The GObject / GTK / WebKitGTK / GStreamer calls their web views, players and cameras make directly:
// every one is a LibraryImport (no reflection, no runtime marshalling stubs), and WebKitGTK and GStreamer are loaded only
// when an app first shows a web view or plays media, so an app that uses neither runs without them installed.

/// <summary>GObject and GLib.</summary>
static unsafe partial class GObjectNative
{
	internal const string GObjectLib = "libgobject-2.0.so.0";
	internal const string GLibLib = "libglib-2.0.so.0";

	[StructLayout(LayoutKind.Sequential)]
	internal struct GTypeQuery
	{
		public nuint Type;
		public nint TypeName;
		public uint ClassSize;
		public uint InstanceSize;
	}

	/// <summary>A GValue: its type and two 8-byte data words (GLib's 64-bit layout).</summary>
	[StructLayout(LayoutKind.Sequential)]
	internal struct GValue
	{
		public nuint GType;
		public ulong Data0;
		public ulong Data1;
	}

	/// <summary>A GError: domain, code and message.</summary>
	[StructLayout(LayoutKind.Sequential)]
	internal struct GError
	{
		public uint Domain;
		public int Code;
		public byte* Message;
	}

	/// <summary>A GList node.</summary>
	[StructLayout(LayoutKind.Sequential)]
	internal struct GList
	{
		public nint Data;
		public GList* Next;
		public GList* Prev;
	}

	internal const nuint GTypeBoolean = 5 << 2;
	internal const nuint GTypeInt = 6 << 2;
	internal const nuint GTypeUInt = 7 << 2;
	internal const nuint GTypeDouble = 15 << 2;
	internal const nuint GTypeString = 16 << 2;

	[LibraryImport(GObjectLib, EntryPoint = "g_type_query")]
	internal static partial void TypeQuery(nuint type, out GTypeQuery query);

	[LibraryImport(GObjectLib, EntryPoint = "g_type_register_static_simple")]
	internal static partial nuint TypeRegisterStaticSimple(nuint parent, byte* name, uint classSize, nint classInit, uint instanceSize, nint instanceInit, int flags);

	[LibraryImport(GObjectLib, EntryPoint = "g_type_from_name")]
	internal static partial nuint TypeFromName(byte* name);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_new_with_properties")]
	internal static partial nint ObjectNewWithProperties(nuint type, uint count, byte** names, GValue* values);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_ref_sink")]
	internal static partial nint ObjectRefSink(nint obj);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_ref")]
	internal static partial nint ObjectRef(nint obj);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_unref")]
	internal static partial void ObjectUnref(nint obj);

	[LibraryImport(GObjectLib, EntryPoint = "g_object_set_property", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void ObjectSetProperty(nint obj, string name, GValue* value);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_init")]
	internal static partial GValue* ValueInit(GValue* value, nuint type);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_unset")]
	internal static partial void ValueUnset(GValue* value);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_boolean")]
	internal static partial void ValueSetBoolean(GValue* value, int v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_int")]
	internal static partial void ValueSetInt(GValue* value, int v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_uint")]
	internal static partial void ValueSetUInt(GValue* value, uint v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_double")]
	internal static partial void ValueSetDouble(GValue* value, double v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_string", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void ValueSetString(GValue* value, string? v);

	[LibraryImport(GObjectLib, EntryPoint = "g_value_set_object")]
	internal static partial void ValueSetObject(GValue* value, nint v);

	[LibraryImport(GObjectLib, EntryPoint = "g_signal_connect_data", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nuint SignalConnectData(nint instance, string detailedSignal, nint handler, nint data, nint destroyData, int flags);

	[LibraryImport(GObjectLib, EntryPoint = "g_signal_handler_disconnect")]
	internal static partial void SignalHandlerDisconnect(nint instance, nuint handlerId);

	[LibraryImport(GLibLib, EntryPoint = "g_free")]
	internal static partial void Free(void* mem);

	[LibraryImport(GLibLib, EntryPoint = "g_error_free")]
	internal static partial void ErrorFree(GError* error);

	[LibraryImport(GLibLib, EntryPoint = "g_list_free")]
	internal static partial void ListFree(GList* list);

	[LibraryImport(GLibLib, EntryPoint = "g_bytes_get_data")]
	internal static partial byte* BytesGetData(nint bytes, out nuint size);

	[LibraryImport(GLibLib, EntryPoint = "g_bytes_unref")]
	internal static partial void BytesUnref(nint bytes);

	/// <summary>A UTF-8 string GLib owns (not freed).</summary>
	internal static string? Utf8(byte* text) => text is null ? null : Marshal.PtrToStringUTF8((nint)text);

	/// <summary>A UTF-8 string the caller owns: read, then freed with g_free.</summary>
	internal static string? TakeUtf8(byte* text)
	{
		if (text is null)
			return null;
		var value = Marshal.PtrToStringUTF8((nint)text);
		Free(text);
		return value;
	}

	/// <summary>A GError's message, freeing the error; null when there is none.</summary>
	internal static string? TakeError(GError* error)
	{
		if (error is null)
			return null;
		var message = Utf8(error->Message);
		ErrorFree(error);
		return message;
	}

	internal static void SetBool(nint obj, string name, bool value)
	{
		GValue v = default;
		ValueInit(&v, GTypeBoolean);
		ValueSetBoolean(&v, value ? 1 : 0);
		ObjectSetProperty(obj, name, &v);
		ValueUnset(&v);
	}

	internal static void SetDouble(nint obj, string name, double value)
	{
		GValue v = default;
		ValueInit(&v, GTypeDouble);
		ValueSetDouble(&v, value);
		ObjectSetProperty(obj, name, &v);
		ValueUnset(&v);
	}

	internal static void SetString(nint obj, string name, string? value)
	{
		GValue v = default;
		ValueInit(&v, GTypeString);
		ValueSetString(&v, value);
		ObjectSetProperty(obj, name, &v);
		ValueUnset(&v);
	}

	/// <summary>Sets an object-valued property; <paramref name="type"/> is the property's own GType (a GValue of a base type won't do).</summary>
	internal static void SetObject(nint obj, string name, nuint type, nint value)
	{
		GValue v = default;
		ValueInit(&v, type);
		ValueSetObject(&v, value);
		ObjectSetProperty(obj, name, &v);
		ValueUnset(&v);
	}

	/// <summary>Whether a shared library can be loaded (WebKitGTK, GStreamer are optional at run time).</summary>
	internal static bool CanLoad(string library)
	{
		if (!NativeLibrary.TryLoad(library, out var handle))
			return false;
		NativeLibrary.Free(handle);
		return true;
	}
}

/// <summary>GTK 4 and GDK.</summary>
static unsafe partial class GtkNative
{
	internal const string GtkLib = "libgtk-4.so.1";

	[StructLayout(LayoutKind.Sequential)]
	internal struct GtkAllocation
	{
		public int X;
		public int Y;
		public int Width;
		public int Height;
	}

	internal const int OrientationHorizontal = 0;
	internal const int OverflowHidden = 1;

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_type")]
	internal static partial nuint WidgetGetType();

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_parent")]
	internal static partial void WidgetSetParent(nint widget, nint parent);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_unparent")]
	internal static partial void WidgetUnparent(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_parent")]
	internal static partial nint WidgetGetParent(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_visible")]
	internal static partial void WidgetSetVisible(nint widget, int visible);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_visible")]
	internal static partial int WidgetGetVisible(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_overflow")]
	internal static partial void WidgetSetOverflow(nint widget, int overflow);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_hexpand")]
	internal static partial void WidgetSetHexpand(nint widget, int expand);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_set_vexpand")]
	internal static partial void WidgetSetVexpand(nint widget, int expand);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_queue_allocate")]
	internal static partial void WidgetQueueAllocate(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_measure")]
	internal static partial void WidgetMeasure(nint widget, int orientation, int forSize, int* minimum, int* natural, int* minimumBaseline, int* naturalBaseline);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_size_allocate")]
	internal static partial void WidgetSizeAllocate(nint widget, GtkAllocation* allocation, int baseline);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_width")]
	internal static partial int WidgetGetWidth(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_get_height")]
	internal static partial int WidgetGetHeight(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_is_ancestor")]
	internal static partial int WidgetIsAncestor(nint widget, nint ancestor);

	[LibraryImport(GtkLib, EntryPoint = "gtk_widget_grab_focus")]
	internal static partial int WidgetGrabFocus(nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_root_get_focus")]
	internal static partial nint RootGetFocus(nint root);

	[LibraryImport(GtkLib, EntryPoint = "gtk_overlay_add_overlay")]
	internal static partial void OverlayAddOverlay(nint overlay, nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gtk_overlay_remove_overlay")]
	internal static partial void OverlayRemoveOverlay(nint overlay, nint widget);

	[LibraryImport(GtkLib, EntryPoint = "gdk_texture_save_to_png_bytes")]
	internal static partial nint TextureSaveToPngBytes(nint texture);

	[LibraryImport(GtkLib, EntryPoint = "gdk_touchpad_event_get_gesture_phase")]
	internal static partial int TouchpadGesturePhase(nint touchpadEvent);

	[LibraryImport(GtkLib, EntryPoint = "gdk_touchpad_event_get_pinch_scale")]
	internal static partial double TouchpadPinchScale(nint touchpadEvent);
}

/// <summary>WebKitGTK 6 (the GTK 4 WebKit) and JavaScriptCore.</summary>
static unsafe partial class WebKitNative
{
	internal const string WebKitLib = "libwebkitgtk-6.0.so.4";
	internal const string JscLib = "libjavascriptcoregtk-6.0.so.1";

	internal const int LoadFinished = 3;
	internal const int InjectTopFrame = 1;
	internal const int InjectAtDocumentStart = 0;

	static bool? _available;

	/// <summary>Whether WebKitGTK 6 is installed (libwebkitgtk-6.0-4 on Debian/Ubuntu, webkitgtk6.0 on Fedora).</summary>
	internal static bool IsAvailable => _available ??= GObjectNative.CanLoad(WebKitLib) && GObjectNative.CanLoad(JscLib);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_get_type")]
	internal static partial nuint WebViewGetType();

	[LibraryImport(WebKitLib, EntryPoint = "webkit_user_content_manager_get_type")]
	internal static partial nuint UserContentManagerGetType();

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_new")]
	internal static partial nint WebViewNew();

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_load_uri", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void WebViewLoadUri(nint webView, string uri);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_load_html", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void WebViewLoadHtml(nint webView, string content, string? baseUri);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_go_back")]
	internal static partial void WebViewGoBack(nint webView);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_go_forward")]
	internal static partial void WebViewGoForward(nint webView);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_reload")]
	internal static partial void WebViewReload(nint webView);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_stop_loading")]
	internal static partial void WebViewStopLoading(nint webView);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_get_uri")]
	internal static partial byte* WebViewGetUri(nint webView);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_get_settings")]
	internal static partial nint WebViewGetSettings(nint webView);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_settings_set_allow_file_access_from_file_urls")]
	internal static partial void SettingsSetAllowFileAccessFromFileUrls(nint settings, int allowed);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_settings_set_enable_developer_extras")]
	internal static partial void SettingsSetEnableDeveloperExtras(nint settings, int enabled);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_evaluate_javascript", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void WebViewEvaluateJavascript(nint webView, string script, nint length, string? worldName, string? sourceUri, nint cancellable, nint callback, nint userData);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_evaluate_javascript_finish")]
	internal static partial nint WebViewEvaluateJavascriptFinish(nint webView, nint result, GObjectNative.GError** error);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_call_async_javascript_function", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void WebViewCallAsyncJavascriptFunction(nint webView, string body, nint length, nint arguments, string? worldName, string? sourceUri, nint cancellable, nint callback, nint userData);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_call_async_javascript_function_finish")]
	internal static partial nint WebViewCallAsyncJavascriptFunctionFinish(nint webView, nint result, GObjectNative.GError** error);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_get_snapshot")]
	internal static partial void WebViewGetSnapshot(nint webView, int region, int options, nint cancellable, nint callback, nint userData);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_web_view_get_snapshot_finish")]
	internal static partial nint WebViewGetSnapshotFinish(nint webView, nint result, GObjectNative.GError** error);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_user_content_manager_new")]
	internal static partial nint UserContentManagerNew();

	[LibraryImport(WebKitLib, EntryPoint = "webkit_user_content_manager_register_script_message_handler", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial int UserContentManagerRegisterScriptMessageHandler(nint manager, string name, string? worldName);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_user_content_manager_unregister_script_message_handler", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void UserContentManagerUnregisterScriptMessageHandler(nint manager, string name, string? worldName);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_user_content_manager_add_script")]
	internal static partial void UserContentManagerAddScript(nint manager, nint script);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_user_script_new", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint UserScriptNew(string source, int injectedFrames, int injectionTime, nint allowList, nint blockList);

	[LibraryImport(WebKitLib, EntryPoint = "webkit_user_script_unref")]
	internal static partial void UserScriptUnref(nint script);

	[LibraryImport(JscLib, EntryPoint = "jsc_value_to_string")]
	internal static partial byte* JscValueToString(nint value);

	[LibraryImport(JscLib, EntryPoint = "jsc_value_is_null")]
	internal static partial int JscValueIsNull(nint value);

	[LibraryImport(JscLib, EntryPoint = "jsc_value_is_undefined")]
	internal static partial int JscValueIsUndefined(nint value);

	[LibraryImport(JscLib, EntryPoint = "jsc_value_is_object")]
	internal static partial int JscValueIsObject(nint value);

	[LibraryImport(JscLib, EntryPoint = "jsc_value_object_get_property", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint JscValueObjectGetProperty(nint value, string name);

	/// <summary>A JSCValue as text (strings as they are), or null for null and undefined.</summary>
	internal static string? ValueText(nint value)
	{
		if (value == 0 || JscValueIsNull(value) != 0 || JscValueIsUndefined(value) != 0)
			return null;
		return GObjectNative.TakeUtf8(JscValueToString(value));
	}

	/// <summary>A string property of a JS object (a script message's body), or null.</summary>
	internal static string? PropertyText(nint value, string name)
	{
		if (value == 0 || JscValueIsObject(value) == 0)
			return null;
		var property = JscValueObjectGetProperty(value, name);
		if (property == 0)
			return null;
		try
		{
			return ValueText(property);
		}
		finally
		{
			GObjectNative.ObjectUnref(property);
		}
	}
}

/// <summary>GStreamer 1.x and its app library (appsink).</summary>
static unsafe partial class GstNative
{
	internal const string GstLib = "libgstreamer-1.0.so.0";
	internal const string GstAppLib = "libgstapp-1.0.so.0";

	internal const int StateNull = 1;
	internal const int StatePaused = 3;
	internal const int StatePlaying = 4;
	internal const int StateChangeFailure = 0;
	internal const int FormatTime = 3;
	internal const int SeekFlagFlush = 1;
	internal const int SeekFlagAccurate = 2;
	internal const int SeekFlagKeyUnit = 4;
	internal const int SeekTypeNone = 0;
	internal const int SeekTypeSet = 1;
	internal const int MapRead = 1;

	internal const uint MessageEos = 1 << 0;
	internal const uint MessageError = 1 << 1;
	internal const uint MessageBuffering = 1 << 5;
	internal const uint MessageStateChanged = 1 << 6;
	internal const uint MessageDurationChanged = 1 << 18;
	internal const uint MessageAsyncDone = 1 << 21;

	/// <summary>
	/// GstMessage's public fields after its GstMiniObject (64 bytes on 64-bit Linux): the message type and its source.
	/// GStreamer 1.x keeps this layout stable (GST_MESSAGE_TYPE and GST_MESSAGE_SRC are macros over it).
	/// </summary>
	const int MessageTypeOffset = 64;
	const int MessageSourceOffset = 80;

	/// <summary>GstMapInfo (104 bytes): the mapped data and its size are what's read.</summary>
	[StructLayout(LayoutKind.Sequential)]
	internal struct GstMapInfo
	{
		public nint Memory;
		public int Flags;
		public byte* Data;
		public nuint Size;
		public nuint MaxSize;
		public fixed long UserData[4];
		public fixed long Reserved[4];
	}

	static bool? _available;
	static bool _initialized;

	/// <summary>Whether GStreamer (with its app library) is installed and starts.</summary>
	internal static bool EnsureInitialized()
	{
		_available ??= GObjectNative.CanLoad(GstLib) && GObjectNative.CanLoad(GstAppLib);
		if (_available != true)
			return false;
		if (_initialized)
			return true;
		GObjectNative.GError* error = null;
		if (InitCheck(null, null, &error) == 0)
		{
			Console.Error.WriteLine($"[maui-linux] GStreamer didn't start: {GObjectNative.TakeError(error)}");
			_available = false;
			return false;
		}
		_initialized = true;
		return true;
	}

	internal static uint MessageType(nint message) => *(uint*)(message + MessageTypeOffset);

	internal static nint MessageSource(nint message) => *(nint*)(message + MessageSourceOffset);

	[LibraryImport(GstLib, EntryPoint = "gst_init_check")]
	internal static partial int InitCheck(int* argc, byte*** argv, GObjectNative.GError** error);

	[LibraryImport(GstLib, EntryPoint = "gst_element_factory_make", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint ElementFactoryMake(string factory, string? name);

	[LibraryImport(GstLib, EntryPoint = "gst_element_factory_find", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint ElementFactoryFind(string name);

	[LibraryImport(GstLib, EntryPoint = "gst_parse_launch", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint ParseLaunch(string description, GObjectNative.GError** error);

	[LibraryImport(GstLib, EntryPoint = "gst_parse_bin_from_description", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint ParseBinFromDescription(string description, int ghostUnlinkedPads, GObjectNative.GError** error);

	[LibraryImport(GstLib, EntryPoint = "gst_pipeline_new", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint PipelineNew(string? name);

	[LibraryImport(GstLib, EntryPoint = "gst_bin_add")]
	internal static partial int BinAdd(nint bin, nint element);

	[LibraryImport(GstLib, EntryPoint = "gst_bin_get_by_name", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint BinGetByName(nint bin, string name);

	[LibraryImport(GstLib, EntryPoint = "gst_element_link")]
	internal static partial int ElementLink(nint source, nint destination);

	[LibraryImport(GstLib, EntryPoint = "gst_element_get_type")]
	internal static partial nuint ElementGetType();

	[LibraryImport(GstLib, EntryPoint = "gst_object_ref_sink")]
	internal static partial nint GstObjectRefSink(nint obj);

	[LibraryImport(GstLib, EntryPoint = "gst_object_unref")]
	internal static partial void GstObjectUnref(nint obj);

	[LibraryImport(GstLib, EntryPoint = "gst_element_set_state")]
	internal static partial int ElementSetState(nint element, int state);

	[LibraryImport(GstLib, EntryPoint = "gst_element_query_position")]
	internal static partial int ElementQueryPosition(nint element, int format, long* position);

	[LibraryImport(GstLib, EntryPoint = "gst_element_query_duration")]
	internal static partial int ElementQueryDuration(nint element, int format, long* duration);

	[LibraryImport(GstLib, EntryPoint = "gst_element_seek")]
	internal static partial int ElementSeek(nint element, double rate, int format, int flags, int startType, long start, int stopType, long stop);

	[LibraryImport(GstLib, EntryPoint = "gst_element_send_event")]
	internal static partial int ElementSendEvent(nint element, nint gstEvent);

	[LibraryImport(GstLib, EntryPoint = "gst_event_new_eos")]
	internal static partial nint EventNewEos();

	[LibraryImport(GstLib, EntryPoint = "gst_element_get_bus")]
	internal static partial nint ElementGetBus(nint element);

	[LibraryImport(GstLib, EntryPoint = "gst_bus_pop")]
	internal static partial nint BusPop(nint bus);

	[LibraryImport(GstLib, EntryPoint = "gst_mini_object_unref")]
	internal static partial void MiniObjectUnref(nint obj);

	[LibraryImport(GstLib, EntryPoint = "gst_message_parse_error")]
	internal static partial void MessageParseError(nint message, GObjectNative.GError** error, byte** debug);

	[LibraryImport(GstLib, EntryPoint = "gst_message_parse_state_changed")]
	internal static partial void MessageParseStateChanged(nint message, int* oldState, int* newState, int* pending);

	[LibraryImport(GstLib, EntryPoint = "gst_message_parse_buffering")]
	internal static partial void MessageParseBuffering(nint message, int* percent);

	[LibraryImport(GstLib, EntryPoint = "gst_sample_get_buffer")]
	internal static partial nint SampleGetBuffer(nint sample);

	[LibraryImport(GstLib, EntryPoint = "gst_sample_get_caps")]
	internal static partial nint SampleGetCaps(nint sample);

	[LibraryImport(GstLib, EntryPoint = "gst_caps_get_structure")]
	internal static partial nint CapsGetStructure(nint caps, uint index);

	[LibraryImport(GstLib, EntryPoint = "gst_structure_get_int", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial int StructureGetInt(nint structure, string field, int* value);

	[LibraryImport(GstLib, EntryPoint = "gst_structure_get_string", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial byte* StructureGetString(nint structure, string field);

	[LibraryImport(GstLib, EntryPoint = "gst_structure_free")]
	internal static partial void StructureFree(nint structure);

	[LibraryImport(GstLib, EntryPoint = "gst_buffer_map")]
	internal static partial int BufferMap(nint buffer, GstMapInfo* info, int flags);

	[LibraryImport(GstLib, EntryPoint = "gst_buffer_unmap")]
	internal static partial void BufferUnmap(nint buffer, GstMapInfo* info);

	[LibraryImport(GstLib, EntryPoint = "gst_device_monitor_new")]
	internal static partial nint DeviceMonitorNew();

	[LibraryImport(GstLib, EntryPoint = "gst_device_monitor_add_filter", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial uint DeviceMonitorAddFilter(nint monitor, string? classes, nint caps);

	[LibraryImport(GstLib, EntryPoint = "gst_device_monitor_start")]
	internal static partial int DeviceMonitorStart(nint monitor);

	[LibraryImport(GstLib, EntryPoint = "gst_device_monitor_stop")]
	internal static partial void DeviceMonitorStop(nint monitor);

	[LibraryImport(GstLib, EntryPoint = "gst_device_monitor_get_devices")]
	internal static partial GObjectNative.GList* DeviceMonitorGetDevices(nint monitor);

	[LibraryImport(GstLib, EntryPoint = "gst_device_get_display_name")]
	internal static partial byte* DeviceGetDisplayName(nint device);

	[LibraryImport(GstLib, EntryPoint = "gst_device_get_properties")]
	internal static partial nint DeviceGetProperties(nint device);

	[LibraryImport(GstLib, EntryPoint = "gst_device_create_element", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint DeviceCreateElement(nint device, string? name);

	[LibraryImport(GstAppLib, EntryPoint = "gst_app_sink_set_max_buffers")]
	internal static partial void AppSinkSetMaxBuffers(nint sink, uint max);

	[LibraryImport(GstAppLib, EntryPoint = "gst_app_sink_set_drop")]
	internal static partial void AppSinkSetDrop(nint sink, int drop);

	[LibraryImport(GstAppLib, EntryPoint = "gst_app_sink_try_pull_sample")]
	internal static partial nint AppSinkTryPullSample(nint sink, ulong timeout);

	[LibraryImport(GstAppLib, EntryPoint = "gst_app_sink_try_pull_preroll")]
	internal static partial nint AppSinkTryPullPreroll(nint sink, ulong timeout);

	/// <summary>Whether an element factory is installed (an encoder, a muxer).</summary>
	internal static bool HasFactory(string name)
	{
		var factory = ElementFactoryFind(name);
		if (factory == 0)
			return false;
		GstObjectUnref(factory);
		return true;
	}
}

/// <summary>Points between a toplevel's surface and its widgets (touch events arrive in surface coordinates).</summary>
static unsafe partial class GtkCoordinates
{
	[StructLayout(LayoutKind.Sequential)]
	struct GraphenePoint
	{
		public float X;
		public float Y;
	}

	[LibraryImport(GtkNative.GtkLib, EntryPoint = "gtk_native_get_surface_transform")]
	private static partial void NativeGetSurfaceTransform(nint native, double* x, double* y);

	[LibraryImport(GtkNative.GtkLib, EntryPoint = "gtk_widget_compute_point")]
	private static partial int WidgetComputePoint(nint widget, nint target, GraphenePoint* point, GraphenePoint* result);

	/// <summary>A point in <paramref name="window"/>'s GdkSurface as <paramref name="widget"/>'s coordinates.</summary>
	internal static bool SurfaceToWidget(nint window, nint widget, double x, double y, out double widgetX, out double widgetY)
	{
		double sx = 0, sy = 0;
		NativeGetSurfaceTransform(window, &sx, &sy);
		var point = new GraphenePoint { X = (float)(x - sx), Y = (float)(y - sy) };
		GraphenePoint result;
		var ok = WidgetComputePoint(window, widget, &point, &result) != 0;
		widgetX = ok ? result.X : point.X;
		widgetY = ok ? result.Y : point.Y;
		return ok;
	}
}
