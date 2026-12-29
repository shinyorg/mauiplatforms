// Compiled into each drawn backend's Windows host as an internal type.
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using static Microsoft.Maui.Platform.Win32.MediaFoundationAbi;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>Media Foundation's and Direct3D 11's entry points, and attribute helpers over raw vtable slots.</summary>
static unsafe partial class MediaFoundation
{
	static int s_started;

	/// <summary>Starts Media Foundation once per process (MFStartup is reference counted; it's never shut down).</summary>
	public static bool Startup()
	{
		if (Volatile.Read(ref s_started) == 1)
			return true;
		var hr = MFStartup(MediaFoundationAbi.Version, 0);
		if (hr < 0)
		{
			Log($"MFStartup failed (0x{hr:X8}): no media playback or cameras.");
			return false;
		}
		Interlocked.Exchange(ref s_started, 1);
		return true;
	}

	internal static void Log(string message) => Console.Error.WriteLine("[maui-media] " + message);

	public static nint CreateAttributes(uint size)
	{
		nint attributes = 0;
		return MFCreateAttributes(&attributes, size) < 0 ? 0 : attributes;
	}

	public static int SetUInt32(nint attributes, in Guid key, uint value)
	{
		fixed (Guid* k = &key)
			return ((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Win32Com.Slot(attributes, Attributes.SetUINT32))(attributes, k, value);
	}

	public static int SetUInt64(nint attributes, in Guid key, ulong value)
	{
		fixed (Guid* k = &key)
			return ((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)Win32Com.Slot(attributes, Attributes.SetUINT64))(attributes, k, value);
	}

	public static int SetGuid(nint attributes, in Guid key, in Guid value)
	{
		fixed (Guid* k = &key)
		fixed (Guid* v = &value)
			return ((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Win32Com.Slot(attributes, Attributes.SetGUID))(attributes, k, v);
	}

	public static int SetUnknown(nint attributes, in Guid key, nint value)
	{
		fixed (Guid* k = &key)
			return ((delegate* unmanaged[Stdcall]<nint, Guid*, nint, int>)Win32Com.Slot(attributes, Attributes.SetUnknown))(attributes, k, value);
	}

	public static uint? GetUInt32(nint attributes, in Guid key)
	{
		uint value = 0;
		int hr;
		fixed (Guid* k = &key)
			hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)Win32Com.Slot(attributes, Attributes.GetUINT32))(attributes, k, &value);
		return hr < 0 ? null : value;
	}

	public static ulong? GetUInt64(nint attributes, in Guid key)
	{
		ulong value = 0;
		int hr;
		fixed (Guid* k = &key)
			hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, ulong*, int>)Win32Com.Slot(attributes, Attributes.GetUINT64))(attributes, k, &value);
		return hr < 0 ? null : value;
	}

	/// <summary>A string attribute (GetAllocatedString, freed here), or null.</summary>
	public static string? GetString(nint attributes, in Guid key)
	{
		char* value = null;
		uint length = 0;
		int hr;
		fixed (Guid* k = &key)
			hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, char**, uint*, int>)Win32Com.Slot(attributes, Attributes.GetAllocatedString))(attributes, k, &value, &length);
		if (hr < 0 || value == null)
			return null;
		var text = new string(value, 0, (int)length);
		Marshal.FreeCoTaskMem((nint)value);
		return text;
	}

	/// <summary>A media type with the given major type and subtype.</summary>
	public static nint CreateMediaType(in Guid subtype)
	{
		nint type = 0;
		if (MFCreateMediaType(&type) < 0)
			return 0;
		SetGuid(type, MF_MT_MAJOR_TYPE, MFMediaType_Video);
		SetGuid(type, MF_MT_SUBTYPE, subtype);
		return type;
	}

	[LibraryImport("mfplat.dll")]
	private static partial int MFStartup(uint version, uint flags);

	[LibraryImport("mfplat.dll")]
	private static partial int MFCreateAttributes(nint* attributes, uint initialSize);

	[LibraryImport("mfplat.dll")]
	public static partial int MFCreateDXGIDeviceManager(uint* resetToken, nint* manager);

	[LibraryImport("mfplat.dll")]
	private static partial int MFCreateMediaType(nint* type);

	[LibraryImport("mfplat.dll")]
	public static partial int MFCreateSample(nint* sample);

	[LibraryImport("mfplat.dll")]
	public static partial int MFCreateMemoryBuffer(uint maxLength, nint* buffer);

	[LibraryImport("mf.dll")]
	public static partial int MFEnumDeviceSources(nint attributes, nint** activates, uint* count);

	[LibraryImport("mfreadwrite.dll")]
	public static partial int MFCreateSourceReaderFromMediaSource(nint source, nint attributes, nint* reader);

	[LibraryImport("mfreadwrite.dll", StringMarshalling = StringMarshalling.Utf16)]
	public static partial int MFCreateSinkWriterFromURL(string url, nint byteStream, nint attributes, nint* writer);

	[LibraryImport("d3d11.dll")]
	public static partial int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, int* featureLevels, uint featureLevelCount, uint sdkVersion, nint* device, int* featureLevel, nint* context);
}

[StructLayout(LayoutKind.Sequential)]
struct D3D11Texture2DDesc
{
	public uint Width;
	public uint Height;
	public uint MipLevels;
	public uint ArraySize;
	public uint Format;
	public uint SampleCount;
	public uint SampleQuality;
	public uint Usage;
	public uint BindFlags;
	public uint CpuAccessFlags;
	public uint MiscFlags;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct D3D11MappedSubresource
{
	public void* Data;
	public uint RowPitch;
	public uint DepthPitch;
}

/// <summary>
/// A Direct3D 11 device for the media engine's hardware decoding (shared with it through a DXGI device manager), and
/// the readback of decoded frames: TransferVideoFrame into a BGRA render target, then a staging copy mapped for the
/// CPU. The drawn backends upload those pixels to their own renderers (Direct3D 12, OpenGL, ANGLE or the CPU).
/// </summary>
sealed unsafe class D3D11FrameReader : IDisposable
{
	const int DriverTypeHardware = 1;
	const int DriverTypeWarp = 5;
	const uint CreateBgraSupport = 0x20;
	const uint CreateVideoSupport = 0x800;
	const uint SdkVersion = 7;
	const uint BindRenderTarget = 0x20;
	const uint UsageStaging = 3;
	const uint CpuAccessRead = 0x20000;
	const int MapRead = 1;

	nint _target;
	nint _staging;
	uint _width;
	uint _height;

	D3D11FrameReader(nint device, nint context, nint manager)
	{
		Device = device;
		Context = context;
		Manager = manager;
	}

	public nint Device { get; }
	public nint Context { get; }
	/// <summary>The IMFDXGIDeviceManager the media engine decodes with.</summary>
	public nint Manager { get; }

	public static D3D11FrameReader? Create()
	{
		nint device = 0;
		nint context = 0;
		int level = 0;
		var hr = MediaFoundation.D3D11CreateDevice(0, DriverTypeHardware, 0, CreateBgraSupport | CreateVideoSupport, null, 0, SdkVersion, &device, &level, &context);
		if (hr < 0)
			hr = MediaFoundation.D3D11CreateDevice(0, DriverTypeWarp, 0, CreateBgraSupport | CreateVideoSupport, null, 0, SdkVersion, &device, &level, &context);
		if (hr < 0)
		{
			MediaFoundation.Log($"D3D11CreateDevice failed (0x{hr:X8}).");
			return null;
		}
		// The media engine uses the device from its own threads.
		if (Win32Com.QueryInterface(device, MediaFoundationAbi.IID_ID3D10Multithread, out var multithread) >= 0)
		{
			Win32Com.Call(multithread, MediaFoundationAbi.Multithread.SetMultithreadProtected, 1);
			Win32Com.Release(multithread);
		}
		uint token = 0;
		nint manager = 0;
		if (MediaFoundation.MFCreateDXGIDeviceManager(&token, &manager) < 0)
		{
			Win32Com.Release(context);
			Win32Com.Release(device);
			return null;
		}
		((delegate* unmanaged[Stdcall]<nint, nint, uint, int>)Win32Com.Slot(manager, MediaFoundationAbi.DxgiDeviceManager.ResetDevice))(manager, device, token);
		return new D3D11FrameReader(device, context, manager);
	}

	/// <summary>The render target the engine transfers a <paramref name="width"/> × <paramref name="height"/> frame into (made or resized here).</summary>
	public nint Target(uint width, uint height)
	{
		if (_target != 0 && _width == width && _height == height)
			return _target;
		Win32Com.Release(_target);
		Win32Com.Release(_staging);
		_target = Texture(width, height, 0, BindRenderTarget, 0);
		_staging = Texture(width, height, UsageStaging, 0, CpuAccessRead);
		_width = width;
		_height = height;
		return _target;
	}

	nint Texture(uint width, uint height, uint usage, uint bind, uint cpuAccess)
	{
		var desc = new D3D11Texture2DDesc
		{
			Width = width,
			Height = height,
			MipLevels = 1,
			ArraySize = 1,
			Format = MediaFoundationAbi.DXGI_FORMAT_B8G8R8A8_UNORM,
			SampleCount = 1,
			Usage = usage,
			BindFlags = bind,
			CpuAccessFlags = cpuAccess,
		};
		nint texture = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, D3D11Texture2DDesc*, void*, nint*, int>)Win32Com.Slot(Device, MediaFoundationAbi.D3D11Device.CreateTexture2D))(Device, &desc, null, &texture);
		return hr < 0 ? 0 : texture;
	}

	/// <summary>Copies the render target's pixels (BGRA, opaque) into <paramref name="destination"/>, rows packed.</summary>
	public bool Read(Span<byte> destination)
	{
		if (_target == 0 || _staging == 0)
			return false;
		((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Win32Com.Slot(Context, MediaFoundationAbi.D3D11Context.CopyResource))(Context, _staging, _target);
		D3D11MappedSubresource mapped;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint, uint, int, uint, D3D11MappedSubresource*, int>)Win32Com.Slot(Context, MediaFoundationAbi.D3D11Context.Map))(Context, _staging, 0, MapRead, 0, &mapped);
		if (hr < 0)
			return false;
		try
		{
			var pitch = (int)mapped.RowPitch;
			var source = new ReadOnlySpan<byte>(mapped.Data, pitch * (int)_height);
			WindowsVideoPixels.CopyOpaque(source, 0, pitch, destination, (int)_width, (int)_height);
			return true;
		}
		finally
		{
			((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Win32Com.Slot(Context, MediaFoundationAbi.D3D11Context.Unmap))(Context, _staging, 0);
		}
	}

	public void Dispose()
	{
		Win32Com.Release(_target);
		Win32Com.Release(_staging);
		_target = _staging = 0;
		Win32Com.Release(Manager);
		Win32Com.Release(Context);
		Win32Com.Release(Device);
	}
}

/// <summary>IMFMediaEngineNotify: the engine's events, on Media Foundation's threads.</summary>
[GeneratedComInterface, Guid(MediaFoundationAbi.IID_IMFMediaEngineNotify)]
partial interface IMediaEngineNotify
{
	[PreserveSig]
	int EventNotify(uint mediaEvent, nuint param1, uint param2);
}

[GeneratedComClass]
sealed partial class MediaEngineNotify(Action<uint, nuint, uint> callback) : IMediaEngineNotify
{
	public int EventNotify(uint mediaEvent, nuint param1, uint param2)
	{
		callback(mediaEvent, param1, param2);
		return 0;
	}
}
