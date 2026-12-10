using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Text and links through Windows' share sheet, for the app's window (IDataTransferManagerInterop, the Win32 route to
/// Windows.ApplicationModel.DataTransfer.DataTransferManager, called through the Windows Runtime ABI). The sheet asks
/// for the content through a DataRequested handler: a small COM object made here (a vtable of unmanaged function
/// pointers, no COM interop). Sharing files would need Windows Runtime StorageFile collections, which this host can't
/// build, so file requests throw <see cref="FeatureNotSupportedException"/>.
/// </summary>
sealed unsafe class ShareImplementation : IShare
{
	static readonly Guid IID_IDataTransferManagerInterop = new("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8");
	static readonly Guid IID_IDataTransferManager = new("A5CAEE9B-8708-49D1-8D36-67D25A8DA00C");

	public Task RequestAsync(ShareTextRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		var text = string.Join(Environment.NewLine, new[] { request.Text, request.Uri }.Where(t => !string.IsNullOrEmpty(t)));
		if (text.Length == 0)
			throw new ArgumentException("There is nothing to share: the request has neither text nor a URI.", nameof(request));
		var title = string.IsNullOrEmpty(request.Title) ? (request.Subject ?? string.Empty) : request.Title;
		return AppWindows.PostAsync(() => Show(title, text));
	}

	public Task RequestAsync(ShareFileRequest request) => FilesNotSupported();

	public Task RequestAsync(ShareMultipleFilesRequest request) => FilesNotSupported();

	static Task FilesNotSupported()
		=> Task.FromException(new FeatureNotSupportedException("Sharing files isn't available on this Windows host; share text or a link instead."));

	static bool Show(string title, string text)
	{
		var window = AppWindows.OwnerHandle;
		if (window == 0)
			throw new InvalidOperationException("The app has no window to share from yet.");
		var interop = WinRT.GetActivationFactory("Windows.ApplicationModel.DataTransfer.DataTransferManager", IID_IDataTransferManagerInterop);
		if (interop == 0)
			throw new FeatureNotSupportedException("Windows' share sheet isn't available.");
		nint manager = 0;
		try
		{
			// IDataTransferManagerInterop: GetForWindow (3), ShowShareUIForWindow (4); IUnknown-based.
			var iid = IID_IDataTransferManager;
			var hr = ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)WinRT.Slot(interop, 3))(interop, window, &iid, &manager);
			if (hr != WinRT.S_OK || manager == 0)
				throw new InvalidOperationException($"Windows' share sheet isn't available for this window (0x{hr:X8}).");

			DataRequestedHandler.Replace(manager, title, text);
			hr = ((delegate* unmanaged[Stdcall]<nint, nint, int>)WinRT.Slot(interop, 4))(interop, window);
			if (hr != WinRT.S_OK)
				throw new InvalidOperationException($"Windows' share sheet couldn't open (0x{hr:X8}).");
			return true;
		}
		finally
		{
			WinRT.Release(manager);
			WinRT.Release(interop);
		}
	}
}

/// <summary>
/// The TypedEventHandler&lt;DataTransferManager, DataRequestedEventArgs&gt; the share sheet calls for its content:
/// fills the request's DataPackage with a title and text. One per window's DataTransferManager, replaced by the next
/// share (the manager keeps the handler registered between shares).
/// </summary>
static unsafe class DataRequestedHandler
{
	// The parameterized interface's IID, from the Windows Runtime's pinterface signature (SHA-1, UUID version 5).
	static readonly Guid IID_Handler = new("EC6F9CC8-46D0-5E0E-B4D2-7D7773AE37A0");
	static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
	static readonly Guid IID_IAgileObject = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");

	struct Instance
	{
		public void** Vtable;
		public int References;
		public nint Content; // GCHandle to (title, text)
	}

	sealed record Content(string Title, string Text);

	static readonly void** s_vtable = CreateVtable();
	static readonly Dictionary<nint, (long Token, nint Handler)> s_registered = new();

	static void** CreateVtable()
	{
		var vtable = (void**)NativeMemory.Alloc((nuint)(4 * sizeof(void*)));
		vtable[0] = (delegate* unmanaged[Stdcall]<Instance*, Guid*, void**, int>)&QueryInterface;
		vtable[1] = (delegate* unmanaged[Stdcall]<Instance*, uint>)&AddRef;
		vtable[2] = (delegate* unmanaged[Stdcall]<Instance*, uint>)&Release;
		vtable[3] = (delegate* unmanaged[Stdcall]<Instance*, nint, nint, int>)&Invoke;
		return vtable;
	}

	/// <summary>Registers a handler sharing <paramref name="text"/> on <paramref name="manager"/>, removing the previous one.</summary>
	public static void Replace(nint manager, string title, string text)
	{
		var key = Identity(manager);
		if (s_registered.Remove(key, out var previous))
		{
			// IDataTransferManager.remove_DataRequested (7).
			((delegate* unmanaged[Stdcall]<nint, long, int>)WinRT.Slot(manager, 7))(manager, previous.Token);
			((delegate* unmanaged[Stdcall]<Instance*, uint>)&Release)((Instance*)previous.Handler);
		}

		var handler = (Instance*)NativeMemory.Alloc((nuint)sizeof(Instance));
		handler->Vtable = s_vtable;
		handler->References = 1;
		handler->Content = GCHandle.ToIntPtr(GCHandle.Alloc(new Content(title, text)));
		long token = 0;
		// IDataTransferManager.add_DataRequested (6).
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint, long*, int>)WinRT.Slot(manager, 6))(manager, (nint)handler, &token);
		if (hr != WinRT.S_OK)
		{
			((delegate* unmanaged[Stdcall]<Instance*, uint>)&Release)(handler);
			throw new InvalidOperationException($"Windows' share sheet didn't take the content (0x{hr:X8}).");
		}
		// The manager holds its own reference now; this one is kept until the handler is replaced.
		s_registered[key] = (token, (nint)handler);
	}

	// The same window's manager can come back as a different pointer; its IUnknown identity doesn't change.
	static nint Identity(nint instance)
	{
		WinRT.QueryInterface(instance, IID_IUnknown, out var unknown);
		WinRT.Release(unknown);
		return unknown;
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	static int QueryInterface(Instance* self, Guid* iid, void** result)
	{
		if (*iid == IID_Handler || *iid == IID_IUnknown || *iid == IID_IAgileObject)
		{
			Interlocked.Increment(ref self->References);
			*result = self;
			return WinRT.S_OK;
		}
		*result = null;
		return WinRT.E_NOINTERFACE;
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	static uint AddRef(Instance* self) => (uint)Interlocked.Increment(ref self->References);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	static uint Release(Instance* self)
	{
		var references = Interlocked.Decrement(ref self->References);
		if (references == 0)
		{
			GCHandle.FromIntPtr(self->Content).Free();
			NativeMemory.Free(self);
		}
		return (uint)references;
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	static int Invoke(Instance* self, nint sender, nint args)
	{
		try
		{
			if (GCHandle.FromIntPtr(self->Content).Target is not Content content)
				return WinRT.S_OK;
			// DataRequestedEventArgs.Request → DataRequest.Data → DataPackage.
			var request = WinRT.GetObject(args, 6);
			var package = request == 0 ? 0 : WinRT.GetObject(request, 6);
			var properties = package == 0 ? 0 : WinRT.GetObject(package, 7);
			if (properties != 0)
			{
				// DataPackagePropertySet.Title (required: the sheet shows an error without one).
				WinRT.SetString(properties, 7, string.IsNullOrEmpty(content.Title) ? "Shared from the app" : content.Title);
			}
			if (package != 0)
			{
				// DataPackage.SetText.
				WinRT.SetString(package, 16, content.Text);
			}
			WinRT.Release(properties);
			WinRT.Release(package);
			WinRT.Release(request);
			return WinRT.S_OK;
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"[essentials] Share failed: {ex.Message}");
			return WinRT.S_OK;
		}
	}
}
