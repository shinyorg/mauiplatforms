// Compiled into each drawn backend's Windows host (Platform.Maui.Skia and Platform.Maui.Impeller, in their net11.0-windows builds) as an
// internal type.
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>
/// COM for the web views and media: calls into Windows' objects as raw vtable calls through unmanaged function pointers
/// (slots from <see cref="WebView2Abi"/> and <see cref="MediaFoundationAbi"/>), and the hosts' own callback objects as
/// source-generated COM classes. No COM interop wrappers, no reflection.
/// </summary>
static unsafe partial class Win32Com
{
	public static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");

	// One instance for every callback object, so each has one COM identity.
	static readonly StrategyBasedComWrappers Wrappers = new();

	/// <summary>The function in slot <paramref name="slot"/> of <paramref name="instance"/>'s vtable.</summary>
	public static void* Slot(nint instance, int slot) => (*(void***)instance)[slot];

	public static void Release(nint instance)
	{
		if (instance != 0)
			((delegate* unmanaged[Stdcall]<nint, uint>)Slot(instance, 2))(instance);
	}

	public static void AddRef(nint instance)
	{
		if (instance != 0)
			((delegate* unmanaged[Stdcall]<nint, uint>)Slot(instance, 1))(instance);
	}

	public static int QueryInterface(nint instance, in Guid iid, out nint result)
	{
		nint value = 0;
		int hr;
		fixed (Guid* id = &iid)
			hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(instance, 0))(instance, id, &value);
		result = value;
		return hr;
	}

	/// <summary>Calls a method taking no arguments.</summary>
	public static int Call(nint instance, int slot) => ((delegate* unmanaged[Stdcall]<nint, int>)Slot(instance, slot))(instance);

	public static int Call(nint instance, int slot, int value) => ((delegate* unmanaged[Stdcall]<nint, int, int>)Slot(instance, slot))(instance, value);

	public static int Call(nint instance, int slot, nint value) => ((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(instance, slot))(instance, value);

	public static int Call(nint instance, int slot, nint first, nint second) => ((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)Slot(instance, slot))(instance, first, second);

	public static int Call(nint instance, int slot, double value) => ((delegate* unmanaged[Stdcall]<nint, double, int>)Slot(instance, slot))(instance, value);

	/// <summary>A method taking a string (LPCWSTR, or a BSTR when <paramref name="bstr"/>).</summary>
	public static int Call(nint instance, int slot, string? value, bool bstr = false)
	{
		if (bstr)
		{
			var text = value is null ? 0 : SysAllocString(value);
			try
			{
				return ((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(instance, slot))(instance, text);
			}
			finally
			{
				if (text != 0)
					SysFreeString(text);
			}
		}
		fixed (char* text = value)
			return ((delegate* unmanaged[Stdcall]<nint, char*, int>)Slot(instance, slot))(instance, text);
	}

	/// <summary>A method taking a string and an interface pointer (a script and its completion handler).</summary>
	public static int Call(nint instance, int slot, string value, nint handler)
	{
		fixed (char* text = value)
			return ((delegate* unmanaged[Stdcall]<nint, char*, nint, int>)Slot(instance, slot))(instance, text, handler);
	}

	/// <summary>A getter returning an interface pointer (owned by the caller).</summary>
	public static nint GetPointer(nint instance, int slot)
	{
		nint value = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(instance, slot))(instance, &value);
		return hr < 0 ? 0 : value;
	}

	/// <summary>A getter returning a BOOL.</summary>
	public static bool GetBool(nint instance, int slot)
	{
		int value = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(instance, slot))(instance, &value);
		return hr >= 0 && value != 0;
	}

	/// <summary>A getter returning a CoTaskMem string (LPWSTR), freed here.</summary>
	public static string? GetString(nint instance, int slot)
	{
		char* value = null;
		var hr = ((delegate* unmanaged[Stdcall]<nint, char**, int>)Slot(instance, slot))(instance, &value);
		if (hr < 0 || value == null)
			return null;
		var text = new string(value);
		Marshal.FreeCoTaskMem((nint)value);
		return text;
	}

	/// <summary>add_X(handler, &amp;token): an event subscription's token.</summary>
	public static long AddHandler(nint instance, int slot, nint handler)
	{
		long token = 0;
		((delegate* unmanaged[Stdcall]<nint, nint, long*, int>)Slot(instance, slot))(instance, handler, &token);
		return token;
	}

	/// <summary>remove_X(token).</summary>
	public static void RemoveHandler(nint instance, int slot, long token)
		=> ((delegate* unmanaged[Stdcall]<nint, long, int>)Slot(instance, slot))(instance, token);

	/// <summary>An owned pointer to <paramref name="instance"/>'s <paramref name="iid"/> interface (a callback object of ours).</summary>
	public static nint Pointer(object instance, Guid iid)
	{
		var unknown = Wrappers.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);
		var hr = Marshal.QueryInterface(unknown, in iid, out var result);
		Marshal.Release(unknown);
		return hr == 0 ? result : 0;
	}

	/// <summary>COM on the calling thread (a UI thread keeps its STA: RPC_E_CHANGED_MODE is fine).</summary>
	public static void EnsureInitialized(bool multithreaded)
	{
		if (t_initialized)
			return;
		t_initialized = true;
		CoInitializeEx(0, multithreaded ? 0u : 2u);
	}

	[ThreadStatic]
	static bool t_initialized;

	[LibraryImport("ole32.dll")]
	private static partial int CoInitializeEx(nint reserved, uint coInit);

	[LibraryImport("ole32.dll")]
	public static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);

	[LibraryImport("ole32.dll")]
	public static partial int CreateStreamOnHGlobal(nint global, int deleteOnRelease, nint* stream);

	[LibraryImport("ole32.dll")]
	public static partial int GetHGlobalFromStream(nint stream, nint* global);

	[LibraryImport("kernel32.dll")]
	public static partial nint GlobalLock(nint memory);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GlobalUnlock(nint memory);

	[LibraryImport("kernel32.dll")]
	public static partial nuint GlobalSize(nint memory);

	[LibraryImport("oleaut32.dll", StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint SysAllocString(string value);

	[LibraryImport("oleaut32.dll")]
	public static partial void SysFreeString(nint value);

	[LibraryImport("ole32.dll")]
	public static partial int PropVariantClear(void* value);

	/// <summary>The bytes an HGLOBAL stream holds (a captured PNG).</summary>
	public static byte[]? ReadHGlobalStream(nint stream)
	{
		nint global = 0;
		if (GetHGlobalFromStream(stream, &global) < 0 || global == 0)
			return null;
		// The stream's length is where its writer left it (IStream::Seek by 0 from STREAM_SEEK_CUR); the HGLOBAL
		// itself may be rounded up.
		ulong position = 0;
		var size = ((delegate* unmanaged[Stdcall]<nint, long, int, ulong*, int>)Slot(stream, MediaFoundationAbi.Stream.Seek))(stream, 0, 1, &position) >= 0 && position > 0
			? (int)Math.Min(position, (ulong)GlobalSize(global))
			: (int)GlobalSize(global);
		var data = GlobalLock(global);
		if (data == 0)
			return null;
		try
		{
			var bytes = new byte[size];
			Marshal.Copy(data, bytes, 0, size);
			return bytes;
		}
		finally
		{
			GlobalUnlock(global);
		}
	}
}
