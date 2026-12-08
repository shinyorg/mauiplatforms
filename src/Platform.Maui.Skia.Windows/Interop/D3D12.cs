using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Skia.Windows.Interop;

/// <summary>
/// The few DXGI and Direct3D 12 COM methods the D3D12 renderer calls, as raw vtable calls through unmanaged function
/// pointers: no COM interop marshalling, no runtime-generated wrappers (trim and AOT safe, zero reflection). Each
/// method's slot is its position in the interface's vtable, base interfaces first, as in the Windows SDK headers
/// (dxgi1_4.h, d3d12.h); the comments name the interface chain the index counts through.
/// </summary>
static unsafe partial class D3D12
{
	[LibraryImport("dxgi.dll")]
	public static partial int CreateDXGIFactory2(uint flags, Guid* riid, nint* factory);

	[LibraryImport("d3d12.dll")]
	public static partial int D3D12CreateDevice(nint adapter, int minimumFeatureLevel, Guid* riid, nint* device);

	[LibraryImport("d3d12.dll")]
	public static partial int D3D12GetDebugInterface(Guid* riid, nint* debug);

	public static readonly Guid IID_IDXGIFactory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
	public static readonly Guid IID_IDXGISwapChain3 = new("94d99bdb-f1f8-4ab0-b236-7da0170edab1");
	public static readonly Guid IID_ID3D12Device = new("189819f1-1db6-4b57-be54-1821339b85f7");
	public static readonly Guid IID_ID3D12CommandQueue = new("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");
	public static readonly Guid IID_ID3D12Resource = new("696442be-a72e-4059-bc79-5b5c98040fad");
	public static readonly Guid IID_ID3D12Fence = new("0a753dcf-c4d8-4b91-adf6-be5a60d95a76");
	public static readonly Guid IID_ID3D12CommandAllocator = new("6102dee4-af59-4b09-b999-b44d73f09b24");
	public static readonly Guid IID_ID3D12GraphicsCommandList = new("5b160d0f-ac1b-4185-8ba8-b3ae42a5a455");
	public static readonly Guid IID_ID3D12Debug = new("344488b7-6846-474b-b989-f027448245e0");

	public const int D3D_FEATURE_LEVEL_11_0 = 0xb000;
	public const int DXGI_FORMAT_R8G8B8A8_UNORM = 28;
	public const uint DXGI_USAGE_RENDER_TARGET_OUTPUT = 0x20;
	public const int DXGI_SWAP_EFFECT_FLIP_DISCARD = 4;
	public const int DXGI_SCALING_STRETCH = 0;
	public const uint DXGI_MWA_NO_ALT_ENTER = 2;
	public const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2;
	public const int D3D12_COMMAND_LIST_TYPE_DIRECT = 0;
	public const int D3D12_RESOURCE_BARRIER_TYPE_TRANSITION = 0;
	public const uint D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES = 0xffffffff;
	public const int D3D12_RESOURCE_STATE_PRESENT = 0;
	public const int D3D12_RESOURCE_STATE_RENDER_TARGET = 4;
	public const int DXGI_ERROR_DEVICE_REMOVED = unchecked((int)0x887A0005);
	public const int DXGI_ERROR_DEVICE_RESET = unchecked((int)0x887A0007);

	static void* Slot(nint obj, int index) => (*(void***)obj)[index];

	// ── IUnknown ─────────────────────────────────────────────────────────────

	public static int QueryInterface(nint obj, in Guid iid, out nint result)
	{
		nint value = 0;
		int hr;
		fixed (Guid* riid = &iid)
			hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(obj, 0))(obj, riid, &value);
		result = value;
		return hr;
	}

	public static uint AddRef(nint obj) => ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(obj, 1))(obj);

	public static void Release(ref nint obj)
	{
		if (obj == 0)
			return;
		((delegate* unmanaged[Stdcall]<nint, uint>)Slot(obj, 2))(obj);
		obj = 0;
	}

	// ── IDXGIFactory2: IUnknown(0-2), IDXGIObject(3-6), IDXGIFactory(7-11), IDXGIFactory1(12-13), IDXGIFactory2(14-) ──

	public static int MakeWindowAssociation(nint factory, nint hwnd, uint flags)
		=> ((delegate* unmanaged[Stdcall]<nint, nint, uint, int>)Slot(factory, 8))(factory, hwnd, flags);

	public static int EnumAdapters1(nint factory, uint index, out nint adapter)
	{
		nint value = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(factory, 12))(factory, index, &value);
		adapter = value;
		return hr;
	}

	public static int CreateSwapChainForHwnd(nint factory, nint device, nint hwnd, DXGI_SWAP_CHAIN_DESC1* desc, out nint swapChain)
	{
		nint value = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint, nint, DXGI_SWAP_CHAIN_DESC1*, void*, nint, nint*, int>)Slot(factory, 15))(factory, device, hwnd, desc, null, 0, &value);
		swapChain = value;
		return hr;
	}

	// ── IDXGIAdapter1: IUnknown(0-2), IDXGIObject(3-6), IDXGIAdapter(7-9), IDXGIAdapter1(10) ──

	public static int GetDesc1(nint adapter, DXGI_ADAPTER_DESC1* desc)
		=> ((delegate* unmanaged[Stdcall]<nint, DXGI_ADAPTER_DESC1*, int>)Slot(adapter, 10))(adapter, desc);

	// ── IDXGISwapChain3: IUnknown(0-2), IDXGIObject(3-6), IDXGIDeviceSubObject(7), IDXGISwapChain(8-17),
	//    IDXGISwapChain1(18-28), IDXGISwapChain2(29-35), IDXGISwapChain3(36-) ──

	public static int Present(nint swapChain, uint syncInterval, uint flags)
		=> ((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Slot(swapChain, 8))(swapChain, syncInterval, flags);

	public static int GetBuffer(nint swapChain, uint index, in Guid iid, out nint surface)
	{
		nint value = 0;
		int hr;
		fixed (Guid* riid = &iid)
			hr = ((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)Slot(swapChain, 9))(swapChain, index, riid, &value);
		surface = value;
		return hr;
	}

	public static int ResizeBuffers(nint swapChain, uint count, uint width, uint height, int format, uint flags)
		=> ((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, int, uint, int>)Slot(swapChain, 13))(swapChain, count, width, height, format, flags);

	public static uint GetCurrentBackBufferIndex(nint swapChain3)
		=> ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(swapChain3, 36))(swapChain3);

	// ── ID3D12Device: IUnknown(0-2), ID3D12Object(3-6), ID3D12Device(7-) ──

	public static int CreateCommandQueue(nint device, D3D12_COMMAND_QUEUE_DESC* desc, in Guid iid, out nint queue)
	{
		nint value = 0;
		int hr;
		fixed (Guid* riid = &iid)
			hr = ((delegate* unmanaged[Stdcall]<nint, D3D12_COMMAND_QUEUE_DESC*, Guid*, nint*, int>)Slot(device, 8))(device, desc, riid, &value);
		queue = value;
		return hr;
	}

	public static int CreateCommandAllocator(nint device, int type, in Guid iid, out nint allocator)
	{
		nint value = 0;
		int hr;
		fixed (Guid* riid = &iid)
			hr = ((delegate* unmanaged[Stdcall]<nint, int, Guid*, nint*, int>)Slot(device, 9))(device, type, riid, &value);
		allocator = value;
		return hr;
	}

	public static int CreateCommandList(nint device, uint nodeMask, int type, nint allocator, nint initialState, in Guid iid, out nint list)
	{
		nint value = 0;
		int hr;
		fixed (Guid* riid = &iid)
			hr = ((delegate* unmanaged[Stdcall]<nint, uint, int, nint, nint, Guid*, nint*, int>)Slot(device, 12))(device, nodeMask, type, allocator, initialState, riid, &value);
		list = value;
		return hr;
	}

	public static int CreateFence(nint device, ulong initialValue, int flags, in Guid iid, out nint fence)
	{
		nint value = 0;
		int hr;
		fixed (Guid* riid = &iid)
			hr = ((delegate* unmanaged[Stdcall]<nint, ulong, int, Guid*, nint*, int>)Slot(device, 36))(device, initialValue, flags, riid, &value);
		fence = value;
		return hr;
	}

	public static int GetDeviceRemovedReason(nint device)
		=> ((delegate* unmanaged[Stdcall]<nint, int>)Slot(device, 37))(device);

	// ── ID3D12CommandQueue: IUnknown(0-2), ID3D12Object(3-6), ID3D12DeviceChild(7), ID3D12Pageable, ID3D12CommandQueue(8-) ──

	public static void ExecuteCommandLists(nint queue, uint count, nint* lists)
		=> ((delegate* unmanaged[Stdcall]<nint, uint, nint*, void>)Slot(queue, 10))(queue, count, lists);

	public static int Signal(nint queue, nint fence, ulong value)
		=> ((delegate* unmanaged[Stdcall]<nint, nint, ulong, int>)Slot(queue, 14))(queue, fence, value);

	// ── ID3D12Fence: IUnknown(0-2), ID3D12Object(3-6), ID3D12DeviceChild(7), ID3D12Pageable, ID3D12Fence(8-) ──

	public static ulong GetCompletedValue(nint fence)
		=> ((delegate* unmanaged[Stdcall]<nint, ulong>)Slot(fence, 8))(fence);

	public static int SetEventOnCompletion(nint fence, ulong value, nint eventHandle)
		=> ((delegate* unmanaged[Stdcall]<nint, ulong, nint, int>)Slot(fence, 9))(fence, value, eventHandle);

	// ── ID3D12GraphicsCommandList: IUnknown(0-2), ID3D12Object(3-6), ID3D12DeviceChild(7), ID3D12CommandList(8),
	//    ID3D12GraphicsCommandList(9-) ──

	public static int Close(nint list) => ((delegate* unmanaged[Stdcall]<nint, int>)Slot(list, 9))(list);

	public static void ResourceBarrier(nint list, uint count, D3D12_RESOURCE_BARRIER* barriers)
		=> ((delegate* unmanaged[Stdcall]<nint, uint, D3D12_RESOURCE_BARRIER*, void>)Slot(list, 26))(list, count, barriers);

	// ── ID3D12Debug: IUnknown(0-2), ID3D12Debug(3) ──

	public static void EnableDebugLayer(nint debug) => ((delegate* unmanaged[Stdcall]<nint, void>)Slot(debug, 3))(debug);
}

[StructLayout(LayoutKind.Sequential)]
struct DXGI_SWAP_CHAIN_DESC1
{
	public uint Width;
	public uint Height;
	public int Format;
	public int Stereo;
	public uint SampleCount;
	public uint SampleQuality;
	public uint BufferUsage;
	public uint BufferCount;
	public int Scaling;
	public int SwapEffect;
	public int AlphaMode;
	public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct DXGI_ADAPTER_DESC1
{
	public fixed char Description[128];
	public uint VendorId;
	public uint DeviceId;
	public uint SubSysId;
	public uint Revision;
	public nuint DedicatedVideoMemory;
	public nuint DedicatedSystemMemory;
	public nuint SharedSystemMemory;
	public uint AdapterLuidLow;
	public int AdapterLuidHigh;
	public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
struct D3D12_COMMAND_QUEUE_DESC
{
	public int Type;
	public int Priority;
	public int Flags;
	public uint NodeMask;
}

/// <summary>A D3D12_RESOURCE_BARRIER holding its D3D12_RESOURCE_TRANSITION_BARRIER (the union's largest member is the
/// aliasing barrier's two pointers, which the transition barrier's pointer and three 32-bit fields cover).</summary>
[StructLayout(LayoutKind.Sequential)]
struct D3D12_RESOURCE_BARRIER
{
	public int Type;
	public int Flags;
	public nint Resource;
	public uint Subresource;
	public int StateBefore;
	public int StateAfter;
}
