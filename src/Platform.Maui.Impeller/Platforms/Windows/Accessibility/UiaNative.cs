using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Microsoft.Maui.Platform.Impeller.Windows.Accessibility;

/// <summary>uiautomationcore.dll: the provider side of UI Automation. Interface pointers are nint (COM pointers we own).</summary>
static unsafe partial class UiaNative
{
	const string Lib = "uiautomationcore.dll";

	[LibraryImport(Lib)]
	public static partial nint UiaReturnRawElementProvider(nint hwnd, nint wParam, nint lParam, nint provider);

	[LibraryImport(Lib)]
	public static partial int UiaHostProviderFromHwnd(nint hwnd, nint* provider);

	[LibraryImport(Lib)]
	public static partial int UiaRaiseAutomationEvent(nint provider, int eventId);

	[LibraryImport(Lib)]
	public static partial int UiaRaiseAutomationPropertyChangedEvent(nint provider, int propertyId, UiaVariant oldValue, UiaVariant newValue);

	[LibraryImport(Lib)]
	public static partial int UiaRaiseStructureChangedEvent(nint provider, int changeType, int* runtimeId, int runtimeIdLength);

	/// <summary>Windows 10 1709 and later; the import is resolved when first called (see <see cref="WindowsAccessibility"/>).</summary>
	[LibraryImport(Lib)]
	public static partial int UiaRaiseNotificationEvent(nint provider, int kind, int processing, nint displayString, nint activityId);

	[LibraryImport(Lib)]
	public static partial int UiaClientsAreListening();

	[LibraryImport(Lib)]
	public static partial int UiaDisconnectProvider(nint provider);

	[LibraryImport(Lib)]
	public static partial int UiaGetReservedNotSupportedValue(nint* value);
}

/// <summary>oleaut32.dll: SAFEARRAYs and BSTRs for the providers' results.</summary>
static unsafe partial class OleAut
{
	const string Lib = "oleaut32.dll";

	public const ushort VT_I4 = 3;
	public const ushort VT_R8 = 5;
	public const ushort VT_UNKNOWN = 13;

	[LibraryImport(Lib)]
	public static partial nint SafeArrayCreateVector(ushort type, int lowerBound, uint count);

	[LibraryImport(Lib)]
	public static partial int SafeArrayPutElement(nint array, int* index, void* value);

	[LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint SysAllocString(string? text);

	[LibraryImport(Lib)]
	public static partial void SysFreeString(nint bstr);

	[LibraryImport(Lib)]
	public static partial uint SysStringLen(nint bstr);

	public static nint IntArray(ReadOnlySpan<int> values)
	{
		var array = SafeArrayCreateVector(VT_I4, 0, (uint)values.Length);
		for (var i = 0; i < values.Length && array != 0; i++)
		{
			var value = values[i];
			SafeArrayPutElement(array, &i, &value);
		}
		return array;
	}

	public static nint DoubleArray(ReadOnlySpan<double> values)
	{
		var array = SafeArrayCreateVector(VT_R8, 0, (uint)values.Length);
		for (var i = 0; i < values.Length && array != 0; i++)
		{
			var value = values[i];
			SafeArrayPutElement(array, &i, &value);
		}
		return array;
	}

	/// <summary>A SAFEARRAY of IUnknown pointers. SafeArrayPutElement adds its own reference, so ours are released here.</summary>
	public static nint UnknownArray(IReadOnlyList<nint> pointers)
	{
		var array = SafeArrayCreateVector(VT_UNKNOWN, 0, (uint)pointers.Count);
		for (var i = 0; i < pointers.Count; i++)
		{
			var pointer = pointers[i];
			if (array != 0)
				SafeArrayPutElement(array, &i, (void*)pointer);
			if (pointer != 0)
				Marshal.Release(pointer);
		}
		return array;
	}

	public static string? ReadBstr(nint bstr)
		=> bstr == 0 ? null : new string((char*)bstr, 0, (int)SysStringLen(bstr));
}

/// <summary>COM pointers for our providers, made by one ComWrappers instance (the generated code unwraps them back to our objects).</summary>
static unsafe class UiaCom
{
	public static readonly Guid IUnknown = new("00000000-0000-0000-C000-000000000046");
	public static readonly Guid Simple = new("d6dd68d1-86fd-4332-8666-9abedea2d24c");
	public static readonly Guid Fragment = new("f7063da8-8359-439c-9297-bbc5299a7d87");
	public static readonly Guid FragmentRoot = new("620ce2a5-ab8f-40a9-86cb-de3c75599b58");
	public static readonly Guid TextRange = new("5347ad7b-c355-46f8-aff5-909033582f63");

	// One instance for every provider, so an element always has the same COM identity (UIA compares pointers).
	static readonly StrategyBasedComWrappers Wrappers = new();

	/// <summary>An owned (AddRef'd) pointer to <paramref name="instance"/>'s <paramref name="iid"/> interface; 0 for null.</summary>
	public static nint Pointer(object? instance, Guid iid)
	{
		if (instance is null)
			return 0;
		var unknown = Wrappers.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);
		if (iid == IUnknown)
			return unknown;
		var hr = Marshal.QueryInterface(unknown, in iid, out var result);
		Marshal.Release(unknown);
		return hr == 0 ? result : 0;
	}

	/// <summary>Writes an owned pointer to an out parameter; S_OK either way (a null result is a valid answer).</summary>
	public static int Out(nint* destination, object? instance, Guid iid)
	{
		if (destination is null)
			return UiaError.InvalidArg;
		*destination = Pointer(instance, iid);
		return UiaError.Ok;
	}

	/// <summary>Our managed object behind a pointer UI Automation hands back (a child element), or null for anything else.</summary>
	public static object? Unwrap(nint pointer)
	{
		if (pointer == 0)
			return null;
		try
		{
			return Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.Unwrap);
		}
		catch (ArgumentException)
		{
			return null;
		}
	}
}
