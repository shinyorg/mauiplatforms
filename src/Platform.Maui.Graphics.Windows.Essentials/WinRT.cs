using System.Runtime.InteropServices;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Windows Runtime and COM calls as raw vtable calls through unmanaged function pointers: no WinRT projection (this
/// host targets plain net11.0-windows, without the Windows SDK projection or the Windows App SDK), no COM interop
/// wrappers, no reflection. Slots come from the Windows SDK metadata: 0-2 are IUnknown's, an IInspectable's own
/// methods start at 6, and a property getter comes before its setter.
/// </summary>
static unsafe partial class WinRT
{
	public const int S_OK = 0;
	public const int E_NOINTERFACE = unchecked((int)0x80004002);
	public const int E_ACCESSDENIED = unchecked((int)0x80070005);

	[LibraryImport("combase.dll")]
	private static partial int WindowsCreateString(char* source, uint length, nint* result);

	[LibraryImport("combase.dll")]
	private static partial int WindowsDeleteString(nint value);

	[LibraryImport("combase.dll")]
	private static partial int RoGetActivationFactory(nint activatableClassId, Guid* iid, nint* factory);

	[LibraryImport("combase.dll")]
	private static partial int RoActivateInstance(nint activatableClassId, nint* instance);

	[LibraryImport("ole32.dll")]
	private static partial int CoInitializeEx(nint reserved, uint coInit);

	[LibraryImport("ole32.dll")]
	public static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);

	public const uint CLSCTX_ALL = 0x17;

	[ThreadStatic]
	static bool t_initialized;

	/// <summary>
	/// Joins the calling thread to the multithreaded apartment unless it already has one (the UI thread is an STA and
	/// stays one). Thread-pool threads call this before their first Windows Runtime call.
	/// </summary>
	public static void EnsureApartment()
	{
		if (t_initialized)
			return;
		t_initialized = true;
		CoInitializeEx(0, 0 /* COINIT_MULTITHREADED */);
	}

	public static nint CreateString(string value)
	{
		nint result = 0;
		fixed (char* chars = value)
			WindowsCreateString(chars, (uint)value.Length, &result);
		return result;
	}

	public static void DeleteString(nint value)
	{
		if (value != 0)
			WindowsDeleteString(value);
	}

	/// <summary>A runtime class's activation factory (or statics) interface, or 0 when the class isn't there.</summary>
	public static nint GetActivationFactory(string className, Guid iid)
	{
		EnsureApartment();
		var name = CreateString(className);
		try
		{
			nint factory = 0;
			return RoGetActivationFactory(name, &iid, &factory) == S_OK ? factory : 0;
		}
		finally
		{
			DeleteString(name);
		}
	}

	/// <summary>A new instance of a runtime class with a default constructor, as <paramref name="iid"/>; 0 on failure.</summary>
	public static nint ActivateInstance(string className, Guid iid)
	{
		EnsureApartment();
		var name = CreateString(className);
		try
		{
			nint instance = 0;
			if (RoActivateInstance(name, &instance) != S_OK || instance == 0)
				return 0;
			var hr = QueryInterface(instance, iid, out var result);
			Release(instance);
			return hr == S_OK ? result : 0;
		}
		finally
		{
			DeleteString(name);
		}
	}

	public static void* Slot(nint instance, int slot) => (*(void***)instance)[slot];

	public static int QueryInterface(nint instance, Guid iid, out nint result)
	{
		nint value = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(instance, 0))(instance, &iid, &value);
		result = value;
		return hr;
	}

	public static void Release(nint instance)
	{
		if (instance != 0)
			((delegate* unmanaged[Stdcall]<nint, uint>)Slot(instance, 2))(instance);
	}

	/// <summary>Calls a method that returns an interface pointer (a getter, GetDefault, GetCurrentReading); 0 on failure or null.</summary>
	public static nint GetObject(nint instance, int slot)
	{
		nint value = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(instance, slot))(instance, &value);
		return hr == S_OK ? value : 0;
	}

	public static double GetDouble(nint instance, int slot)
	{
		double value = 0;
		((delegate* unmanaged[Stdcall]<nint, double*, int>)Slot(instance, slot))(instance, &value);
		return value;
	}

	public static float GetSingle(nint instance, int slot)
	{
		float value = 0;
		((delegate* unmanaged[Stdcall]<nint, float*, int>)Slot(instance, slot))(instance, &value);
		return value;
	}

	public static uint GetUInt32(nint instance, int slot)
	{
		uint value = 0;
		((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(instance, slot))(instance, &value);
		return value;
	}

	public static int GetInt32(nint instance, int slot)
	{
		int value = 0;
		((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(instance, slot))(instance, &value);
		return value;
	}

	/// <summary>A Windows.Foundation.DateTime or TimeSpan (one 64-bit value).</summary>
	public static long GetInt64(nint instance, int slot)
	{
		long value = 0;
		((delegate* unmanaged[Stdcall]<nint, long*, int>)Slot(instance, slot))(instance, &value);
		return value;
	}

	public static int SetUInt32(nint instance, int slot, uint value)
		=> ((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(instance, slot))(instance, value);

	public static int SetInt32(nint instance, int slot, int value)
		=> ((delegate* unmanaged[Stdcall]<nint, int, int>)Slot(instance, slot))(instance, value);

	public static int SetString(nint instance, int slot, string value)
	{
		var text = CreateString(value);
		try
		{
			return ((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(instance, slot))(instance, text);
		}
		finally
		{
			DeleteString(text);
		}
	}

	/// <summary>An IReference&lt;double&gt; getter's value (a nullable double), or null.</summary>
	public static double? GetNullableDouble(nint instance, int slot)
	{
		var reference = GetObject(instance, slot);
		if (reference == 0)
			return null;
		try
		{
			// IReference<T>.get_Value is its first method.
			return GetDouble(reference, 6);
		}
		finally
		{
			Release(reference);
		}
	}

	// IAsyncInfo.Cancel.
	static void CancelAsyncInfo(nint info) => ((delegate* unmanaged[Stdcall]<nint, int>)Slot(info, 9))(info);
}

/// <summary>Waiting for Windows Runtime async operations (kept out of the unsafe class: async methods can't be unsafe).</summary>
static partial class WinRT
{
	// IAsyncInfo (every IAsyncOperation also implements it).
	static readonly Guid IID_IAsyncInfo = new("00000036-0000-0000-C000-000000000046");
	const int AsyncStarted = 0;
	const int AsyncCompleted = 1;
	const int AsyncCanceled = 2;

	/// <summary>
	/// Waits for an IAsyncOperation by polling its status (no completion handler to implement), then returns the
	/// operation, ready for GetResults (slot 8). Throws when it failed or was cancelled; takes ownership of
	/// <paramref name="operation"/> only on failure.
	/// </summary>
	public static async Task<nint> WaitAsync(nint operation, CancellationToken cancellationToken)
	{
		if (operation == 0)
			throw new InvalidOperationException("The Windows Runtime operation didn't start.");
		if (QueryInterface(operation, IID_IAsyncInfo, out var info) != S_OK)
		{
			Release(operation);
			throw new InvalidOperationException("The Windows Runtime operation has no IAsyncInfo.");
		}
		try
		{
			var delay = 5;
			var status = GetInt32(info, 7);
			while (status == AsyncStarted)
			{
				if (cancellationToken.IsCancellationRequested)
					CancelAsyncInfo(info);
				await Task.Delay(delay).ConfigureAwait(false);
				delay = Math.Min(delay * 2, 50);
				EnsureApartment();
				status = GetInt32(info, 7);
			}
			if (status == AsyncCompleted)
				return operation;
			var error = GetInt32(info, 8);
			Release(operation);
			if (status == AsyncCanceled)
				throw new OperationCanceledException(cancellationToken);
			throw Marshal.GetExceptionForHR(error) ?? new InvalidOperationException($"The Windows Runtime operation failed (0x{error:X8}).");
		}
		finally
		{
			Release(info);
		}
	}
}
