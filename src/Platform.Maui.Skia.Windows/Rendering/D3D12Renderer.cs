using Microsoft.Maui.Platform.Skia.Windows.Interop;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Windows.Rendering;

/// <summary>
/// The Direct3D 12 device every window shares: a DXGI factory, the first hardware adapter that creates a feature
/// level 11 device, one direct command queue and one Skia (Ganesh) context over them. Skia contexts are single
/// threaded, and every window draws on the UI thread, so sharing one keeps one glyph cache and one set of pipelines.
/// MAUI_SKIA_D3D12_DEBUG=1 turns on the D3D12 debug layer (needs the Graphics Tools optional feature).
/// </summary>
sealed unsafe class D3D12Device
{
	static D3D12Device? s_shared;
	static bool s_failed;

	public nint Factory { get; }
	public nint Adapter { get; }
	public nint Device { get; }
	public nint Queue { get; }
	public GRContext Context { get; }

	D3D12Device(nint factory, nint adapter, nint device, nint queue, GRContext context)
	{
		Factory = factory;
		Adapter = adapter;
		Device = device;
		Queue = queue;
		Context = context;
	}

	/// <summary>The shared device, created on first use; null when this machine has no usable D3D12 adapter.</summary>
	public static D3D12Device? Shared
	{
		get
		{
			if (s_shared is null && !s_failed)
			{
				s_shared = Create();
				s_failed = s_shared is null;
			}
			return s_shared;
		}
	}

	/// <summary>The device was lost: windows created from now on use another renderer.</summary>
	public static void MarkLost() => s_failed = true;

	static D3D12Device? Create()
	{
		var debug = Environment.GetEnvironmentVariable("MAUI_SKIA_D3D12_DEBUG") == "1";
		if (debug)
			EnableDebugLayer();

		nint factory = 0;
		var factoryIid = D3D12.IID_IDXGIFactory2;
		// DXGI_CREATE_FACTORY_DEBUG = 1
		if (D3D12.CreateDXGIFactory2(debug ? 1u : 0u, &factoryIid, &factory) < 0)
			return Fail("CreateDXGIFactory2 failed", ref factory);

		nint adapter = 0;
		nint device = 0;
		var deviceIid = D3D12.IID_ID3D12Device;
		uint index = 0;
		// Adapters come in the system's preference order; the software (WARP) adapter is left to the raster renderer.
		while (device == 0 && D3D12.EnumAdapters1(factory, index++, out var candidate) >= 0)
		{
			DXGI_ADAPTER_DESC1 desc;
			var usable = D3D12.GetDesc1(candidate, &desc) >= 0
				&& (desc.Flags & D3D12.DXGI_ADAPTER_FLAG_SOFTWARE) == 0
				&& D3D12.D3D12CreateDevice(candidate, D3D12.D3D_FEATURE_LEVEL_11_0, &deviceIid, &device) >= 0;
			if (usable)
				adapter = candidate;
			else
				D3D12.Release(ref candidate);
		}
		if (device == 0)
			return Fail("no hardware adapter creates a Direct3D 12 device", ref factory);

		var queueDesc = new D3D12_COMMAND_QUEUE_DESC { Type = D3D12.D3D12_COMMAND_LIST_TYPE_DIRECT };
		if (D3D12.CreateCommandQueue(device, &queueDesc, D3D12.IID_ID3D12CommandQueue, out var queue) < 0)
		{
			D3D12.Release(ref device);
			D3D12.Release(ref adapter);
			return Fail("CreateCommandQueue failed", ref factory);
		}

		// Skia takes its own references (its gr_cp copies AddRef), so these stay ours for the process's lifetime.
		using var backend = new GRD3DBackendContext { Adapter = adapter, Device = device, Queue = queue };
		var context = GRContext.CreateDirect3D(backend);
		if (context is null)
		{
			D3D12.Release(ref queue);
			D3D12.Release(ref device);
			D3D12.Release(ref adapter);
			return Fail("Skia could not create a Direct3D 12 context", ref factory);
		}
		return new D3D12Device(factory, adapter, device, queue, context);
	}

	static void EnableDebugLayer()
	{
		nint debug = 0;
		var iid = D3D12.IID_ID3D12Debug;
		if (D3D12.D3D12GetDebugInterface(&iid, &debug) < 0)
			return;
		D3D12.EnableDebugLayer(debug);
		D3D12.Release(ref debug);
	}

	static D3D12Device? Fail(string reason, ref nint factory)
	{
		D3D12.Release(ref factory);
		WindowsRenderers.Log("Direct3D 12: " + reason + ".");
		return null;
	}
}

/// <summary>
/// One window drawn by Skia on Direct3D 12: a two-buffer flip-model swap chain on the shared queue. Each frame wraps
/// the current back buffer as a Skia render target (in the PRESENT state, which Skia moves to RENDER_TARGET itself),
/// draws, submits, then runs a pre-recorded command list that moves the buffer back to PRESENT before presenting.
/// SkiaSharp has no flush with "present" access (Skia's BackendSurfaceAccess::kPresent), so that last barrier is ours;
/// Skia's final operation on a render target it can't sample is a draw, which leaves it in RENDER_TARGET. A fence per
/// buffer keeps the CPU from reusing a buffer the GPU is still drawing.
/// </summary>
sealed unsafe class D3D12Renderer : IWindowsRenderer
{
	const int BufferCount = 2;

	readonly D3D12Device _device;
	nint _swapChain;
	nint _swapChain3;
	nint _fence;
	nint _fenceEvent;
	ulong _fenceValue;
	readonly ulong[] _bufferFence = new ulong[BufferCount];
	readonly nint[] _buffers = new nint[BufferCount];
	readonly nint[] _allocators = new nint[BufferCount];
	readonly nint[] _presentBarriers = new nint[BufferCount];
	int _width;
	int _height;
	bool _broken;
	readonly SkiaRetainedSurface _retained = new();

	D3D12Renderer(D3D12Device device) => _device = device;

	public WindowsRendererKind Kind => WindowsRendererKind.Direct3D12;

	public static D3D12Renderer? TryCreate(nint hwnd, int width, int height)
	{
		if (D3D12Device.Shared is not { } device)
			return null;
		var renderer = new D3D12Renderer(device);
		if (renderer.Initialize(hwnd, Math.Max(1, width), Math.Max(1, height)))
			return renderer;
		renderer.Dispose();
		return null;
	}

	bool Initialize(nint hwnd, int width, int height)
	{
		var desc = new DXGI_SWAP_CHAIN_DESC1
		{
			Width = (uint)width,
			Height = (uint)height,
			Format = D3D12.DXGI_FORMAT_R8G8B8A8_UNORM,
			SampleCount = 1,
			BufferUsage = D3D12.DXGI_USAGE_RENDER_TARGET_OUTPUT,
			BufferCount = BufferCount,
			Scaling = D3D12.DXGI_SCALING_STRETCH,
			SwapEffect = D3D12.DXGI_SWAP_EFFECT_FLIP_DISCARD,
		};
		// For Direct3D 12 the swap chain's "device" is the command queue that presents.
		if (D3D12.CreateSwapChainForHwnd(_device.Factory, _device.Queue, hwnd, &desc, out _swapChain) < 0)
			return Log("CreateSwapChainForHwnd failed");
		// Alt+Enter would switch to exclusive fullscreen, which the host doesn't manage.
		D3D12.MakeWindowAssociation(_device.Factory, hwnd, D3D12.DXGI_MWA_NO_ALT_ENTER);
		if (D3D12.QueryInterface(_swapChain, D3D12.IID_IDXGISwapChain3, out _swapChain3) < 0)
			return Log("the swap chain is not an IDXGISwapChain3");
		if (D3D12.CreateFence(_device.Device, 0, 0, D3D12.IID_ID3D12Fence, out _fence) < 0)
			return Log("CreateFence failed");
		_fenceEvent = Kernel32.CreateEventW(0, 0, 0, null);
		if (_fenceEvent == 0)
			return Log("CreateEvent failed");
		_width = width;
		_height = height;
		return AcquireBuffers();
	}

	/// <summary>Gets the swap chain's buffers and records, for each, the command list that returns it to PRESENT.</summary>
	bool AcquireBuffers()
	{
		for (var i = 0; i < BufferCount; i++)
		{
			if (D3D12.GetBuffer(_swapChain, (uint)i, D3D12.IID_ID3D12Resource, out _buffers[i]) < 0)
				return Log("GetBuffer failed");
			if (D3D12.CreateCommandAllocator(_device.Device, D3D12.D3D12_COMMAND_LIST_TYPE_DIRECT, D3D12.IID_ID3D12CommandAllocator, out _allocators[i]) < 0)
				return Log("CreateCommandAllocator failed");
			if (D3D12.CreateCommandList(_device.Device, 0, D3D12.D3D12_COMMAND_LIST_TYPE_DIRECT, _allocators[i], 0, D3D12.IID_ID3D12GraphicsCommandList, out _presentBarriers[i]) < 0)
				return Log("CreateCommandList failed");
			var barrier = new D3D12_RESOURCE_BARRIER
			{
				Type = D3D12.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION,
				Resource = _buffers[i],
				Subresource = D3D12.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES,
				StateBefore = D3D12.D3D12_RESOURCE_STATE_RENDER_TARGET,
				StateAfter = D3D12.D3D12_RESOURCE_STATE_PRESENT,
			};
			D3D12.ResourceBarrier(_presentBarriers[i], 1, &barrier);
			if (D3D12.Close(_presentBarriers[i]) < 0)
				return Log("closing the present barrier list failed");
		}
		return true;
	}

	void ReleaseBuffers()
	{
		for (var i = 0; i < BufferCount; i++)
		{
			D3D12.Release(ref _presentBarriers[i]);
			D3D12.Release(ref _allocators[i]);
			D3D12.Release(ref _buffers[i]);
			_bufferFence[i] = 0;
		}
	}

	/// <summary>Waits until the GPU has finished everything queued so far (Skia's work and ours).</summary>
	void WaitForGpu()
	{
		if (_fence == 0)
			return;
		_device.Context.Flush(submit: true, synchronous: true);
		var value = ++_fenceValue;
		if (D3D12.Signal(_device.Queue, _fence, value) >= 0)
			WaitForFence(value);
	}

	void WaitForFence(ulong value)
	{
		if (value == 0 || D3D12.GetCompletedValue(_fence) >= value)
			return;
		if (D3D12.SetEventOnCompletion(_fence, value, _fenceEvent) >= 0)
			Kernel32.WaitForSingleObject(_fenceEvent, WinApi.INFINITE);
	}

	public void Resize(int width, int height)
	{
		if (_broken || width <= 0 || height <= 0 || (width == _width && height == _height))
			return;
		// ResizeBuffers needs every reference to the old buffers gone, Skia's included: it drops them once the GPU is
		// done with the frames that used them.
		WaitForGpu();
		ReleaseBuffers();
		// 0 and DXGI_FORMAT_UNKNOWN keep the buffer count and format.
		var hr = D3D12.ResizeBuffers(_swapChain, 0, (uint)width, (uint)height, 0, 0);
		if (hr < 0)
		{
			_broken = true;
			WindowsRenderers.Log($"Direct3D 12: ResizeBuffers failed (0x{hr:X8}).");
			return;
		}
		_width = width;
		_height = height;
		_broken = !AcquireBuffers();
	}

	public bool Render(SkiaRoot root, nint hdc, int width, int height)
	{
		if (width <= 0 || height <= 0)
			return true;
		Resize(width, height);
		if (_broken)
			return false;

		// The scene repaints its damage into a texture that keeps the last frame (flip-discard back buffers start with
		// undefined contents), then the whole texture is drawn into the back buffer.
		var context = _device.Context;
		var offscreen = _retained.Acquire(_width, _height, info => SKSurface.Create(context, true, info, 0, GRSurfaceOrigin.TopLeft), out var preserved);
		if (offscreen is not null)
			WindowsRenderers.DrawRetained(root, _retained, offscreen, preserved);

		var index = (int)D3D12.GetCurrentBackBufferIndex(_swapChain3);
		WaitForFence(_bufferFence[index]);

		using (var info = new GRD3DTextureResourceInfo
		{
			Resource = _buffers[index],
			ResourceState = D3D12.D3D12_RESOURCE_STATE_PRESENT,
			Format = D3D12.DXGI_FORMAT_R8G8B8A8_UNORM,
			SampleCount = 1,
			LevelCount = 1,
		})
		using (var target = new GRBackendRenderTarget(_width, _height, info))
		using (var surface = SKSurface.Create(_device.Context, target, GRSurfaceOrigin.TopLeft, SKColorType.Rgba8888))
		{
			if (surface is null)
				return Log("Skia could not wrap the back buffer");
			if (offscreen is not null)
				_retained.Present(surface.Canvas);
			else
				root.RenderFrame(surface.Canvas);
			surface.Flush();
		}
		_device.Context.Flush(submit: true);

		var list = _presentBarriers[index];
		D3D12.ExecuteCommandLists(_device.Queue, 1, &list);
		var value = ++_fenceValue;
		D3D12.Signal(_device.Queue, _fence, value);
		_bufferFence[index] = value;

		var hr = D3D12.Present(_swapChain, 1, 0);
		if (hr is D3D12.DXGI_ERROR_DEVICE_REMOVED or D3D12.DXGI_ERROR_DEVICE_RESET)
		{
			D3D12Device.MarkLost();
			_broken = true;
			return Log($"the device was lost (0x{D3D12.GetDeviceRemovedReason(_device.Device):X8})");
		}
		return true;
	}

	static bool Log(string reason)
	{
		WindowsRenderers.Log("Direct3D 12: " + reason + ".");
		return false;
	}

	public void Dispose()
	{
		if (!_broken)
			WaitForGpu();
		_retained.Dispose();
		ReleaseBuffers();
		D3D12.Release(ref _fence);
		if (_fenceEvent != 0)
		{
			Kernel32.CloseHandle(_fenceEvent);
			_fenceEvent = 0;
		}
		D3D12.Release(ref _swapChain3);
		D3D12.Release(ref _swapChain);
	}
}
