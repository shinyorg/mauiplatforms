using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Impeller.Windows.Interop;

/// <summary>
/// COM calls as raw vtable calls through unmanaged function pointers (no COM interop wrappers, no reflection). Slots are
/// counted from the Windows SDK headers: 0-2 are IUnknown's QueryInterface, AddRef and Release, and each interface's
/// methods follow its base's in declaration order.
/// </summary>
static unsafe partial class Com
{
	/// <summary>The function in slot <paramref name="slot"/> of <paramref name="instance"/>'s vtable.</summary>
	public static void* Slot(nint instance, int slot) => (*(void***)instance)[slot];

	public static void Release(nint instance)
	{
		if (instance != 0)
			((delegate* unmanaged[Stdcall]<nint, uint>)Slot(instance, 2))(instance);
	}

	public static int QueryInterface(nint instance, Guid iid, out nint result)
	{
		nint value = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(instance, 0))(instance, &iid, &value);
		result = value;
		return hr;
	}

	/// <summary>COM on the calling thread, whatever it is: an STA UI thread keeps its apartment (RPC_E_CHANGED_MODE).</summary>
	public static void EnsureInitialized()
	{
		if (t_initialized)
			return;
		t_initialized = true;
		CoInitializeEx(0, COINIT_MULTITHREADED);
	}

	[ThreadStatic]
	static bool t_initialized;

	const uint COINIT_MULTITHREADED = 0;
	public const uint CLSCTX_INPROC_SERVER = 1;

	[LibraryImport("ole32.dll")]
	private static partial int CoInitializeEx(nint reserved, uint coInit);

	[LibraryImport("ole32.dll")]
	public static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);

	[LibraryImport("ole32.dll")]
	public static partial int CreateStreamOnHGlobal(nint global, int deleteOnRelease, nint* stream);

	[LibraryImport("ole32.dll")]
	public static partial int PropVariantClear(void* value);
}
