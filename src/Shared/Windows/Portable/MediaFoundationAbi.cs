// Compiled into each drawn backend's Windows host as an internal type, and into the Skia Windows tests.
namespace Microsoft.Maui.Platform.Win32;

/// <summary>
/// The Media Foundation and Direct3D 11 COM ABI the hosts' players and cameras call through raw vtable slots,
/// counted from the Windows SDK headers (mfmediaengine.h, mfobjects.h, mfidl.h, mfreadwrite.h, d3d11.h): 0-2 are
/// IUnknown's, and each interface's methods follow its base's in declaration order (a [call_as] Remote* method
/// has no slot of its own). The Skia Windows tests count every value here again from the mingw-w64 IDL.
/// </summary>
static class MediaFoundationAbi
{
	/// <summary>MF_VERSION (MF_SDK_VERSION 2, MF_API_VERSION 0x70) for MFStartup.</summary>
	public const uint Version = 0x00020070;

	public static readonly Guid CLSID_MFMediaEngineClassFactory = new("b44392da-499b-446b-a4cb-005fead0e6d5");
	public static readonly Guid IID_IMFMediaEngineClassFactory = new("4d645ace-26aa-4688-9be1-df3516990b93");
	public static readonly Guid IID_IMFMediaEngine = new("98a1b0bb-03eb-4935-ae7c-93c1fa0e1c93");
	public const string IID_IMFMediaEngineNotify = "fee7c112-e776-42b5-9bbf-0048524e2bd5";
	public static readonly Guid IID_IMFMediaSource = new("279a808d-aec7-40c8-9c6b-a6b492c78a66");
	public static readonly Guid IID_IMF2DBuffer = new("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb");
	public static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
	public static readonly Guid IID_ID3D10Multithread = new("9b7e4e00-342c-4106-a19f-4f2704f689f0");

	// Media engine attributes.
	public static readonly Guid MF_MEDIA_ENGINE_CALLBACK = new("c60381b8-83a4-41f8-a3d0-de05076849a9");
	public static readonly Guid MF_MEDIA_ENGINE_DXGI_MANAGER = new("065702da-1094-486d-8617-ee7cc4ee4648");
	public static readonly Guid MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT = new("5066893c-8cf9-42bc-8b8a-472212e52726");

	// Capture devices.
	public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
	public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
	public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
	public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK = new("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f");
	public static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
	public static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new("a634a91c-822b-41b9-a494-4de4643612b0");

	// Media types.
	public static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
	public static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
	public static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
	public static readonly Guid MF_MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
	public static readonly Guid MF_MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
	public static readonly Guid MF_MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
	public static readonly Guid MF_MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
	public static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
	public static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00aa00389b71");
	/// <summary>MFVideoFormat_RGB32: D3DFMT_X8R8G8B8 (22), B, G, R, X bytes in memory.</summary>
	public static readonly Guid MFVideoFormat_RGB32 = new("00000016-0000-0010-8000-00aa00389b71");
	public static readonly Guid MFVideoFormat_H264 = new("34363248-0000-0010-8000-00aa00389b71");

	/// <summary>DXGI_FORMAT_B8G8R8A8_UNORM.</summary>
	public const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;
	/// <summary>MFVideoInterlace_Progressive.</summary>
	public const uint MFVideoInterlace_Progressive = 2;
	/// <summary>MF_SOURCE_READER_FIRST_VIDEO_STREAM.</summary>
	public const uint FirstVideoStream = 0xFFFFFFFC;
	/// <summary>MF_SOURCE_READERF_ENDOFSTREAM.</summary>
	public const uint ReaderEndOfStream = 0x2;

	/// <summary>IMFAttributes (also the first slots of IMFMediaType, IMFActivate and IMFSample).</summary>
	public static class Attributes
	{
		public const int GetUINT32 = 7;
		public const int GetUINT64 = 8;
		public const int GetGUID = 10;
		public const int GetAllocatedString = 13;
		public const int SetUINT32 = 21;
		public const int SetUINT64 = 22;
		public const int SetGUID = 24;
		public const int SetUnknown = 27;
		public const int Count = 33;
	}

	/// <summary>IMFActivate : IMFAttributes.</summary>
	public static class Activate
	{
		public const int ActivateObject = Attributes.Count + 0;
		public const int ShutdownObject = Attributes.Count + 1;
	}

	/// <summary>IMFSample : IMFAttributes.</summary>
	public static class Sample
	{
		public const int GetSampleTime = Attributes.Count + 2;
		public const int SetSampleTime = Attributes.Count + 3;
		public const int SetSampleDuration = Attributes.Count + 5;
		public const int ConvertToContiguousBuffer = Attributes.Count + 8;
		public const int AddBuffer = Attributes.Count + 9;
	}

	/// <summary>IMFMediaBuffer.</summary>
	public static class MediaBuffer
	{
		public const int Lock = 3;
		public const int Unlock = 4;
		public const int SetCurrentLength = 6;
	}

	/// <summary>IMF2DBuffer.</summary>
	public static class Buffer2D
	{
		public const int Lock2D = 3;
		public const int Unlock2D = 4;
	}

	/// <summary>IMFSourceReader.</summary>
	public static class SourceReader
	{
		public const int SetStreamSelection = 4;
		public const int GetCurrentMediaType = 6;
		public const int SetCurrentMediaType = 7;
		public const int ReadSample = 9;
	}

	/// <summary>IMFMediaSource : IMFMediaEventGenerator (4 methods), then 5 before Shutdown.</summary>
	public static class MediaSource
	{
		public const int Shutdown = 12;
	}

	/// <summary>IMFSinkWriter.</summary>
	public static class SinkWriter
	{
		public const int AddStream = 3;
		public const int SetInputMediaType = 4;
		public const int BeginWriting = 5;
		public const int WriteSample = 6;
		public const int Finalize = 11;
	}

	/// <summary>IMFMediaEngineClassFactory.</summary>
	public static class EngineFactory
	{
		public const int CreateInstance = 3;
	}

	/// <summary>IMFMediaEngine.</summary>
	public static class Engine
	{
		public const int GetError = 3;
		public const int SetSource = 6;
		public const int GetBuffered = 11;
		public const int Load = 12;
		public const int GetCurrentTime = 16;
		public const int SetCurrentTime = 17;
		public const int GetDuration = 19;
		public const int IsPaused = 20;
		public const int SetDefaultPlaybackRate = 22;
		public const int SetPlaybackRate = 24;
		public const int SetLoop = 31;
		public const int Play = 32;
		public const int Pause = 33;
		public const int SetMuted = 35;
		public const int SetVolume = 37;
		public const int HasVideo = 38;
		public const int GetNativeVideoSize = 40;
		public const int Shutdown = 42;
		public const int TransferVideoFrame = 43;
		public const int OnVideoStreamTick = 44;
	}

	/// <summary>IMFMediaError.</summary>
	public static class MediaError
	{
		public const int GetErrorCode = 3;
		public const int GetExtendedErrorCode = 4;
	}

	/// <summary>IMFMediaTimeRange.</summary>
	public static class TimeRange
	{
		public const int GetLength = 3;
		public const int GetStart = 4;
		public const int GetEnd = 5;
	}

	/// <summary>IMFDXGIDeviceManager.</summary>
	public static class DxgiDeviceManager
	{
		public const int ResetDevice = 7;
	}

	/// <summary>ID3D11Device.</summary>
	public static class D3D11Device
	{
		public const int CreateTexture2D = 5;
		public const int GetImmediateContext = 40;
	}

	/// <summary>ID3D11DeviceContext (after ID3D11DeviceChild's four methods).</summary>
	public static class D3D11Context
	{
		public const int Map = 14;
		public const int Unmap = 15;
		public const int CopyResource = 47;
	}

	/// <summary>ID3D10Multithread.</summary>
	public static class Multithread
	{
		public const int SetMultithreadProtected = 5;
	}

	/// <summary>IStream : ISequentialStream (Read, Write).</summary>
	public static class Stream
	{
		public const int Seek = 5;
	}

	/// <summary>The D3D11CreateDevice arguments and the frame textures' D3D11_TEXTURE2D_DESC and Map values.</summary>
	public static class D3D11
	{
		/// <summary>D3D_DRIVER_TYPE_HARDWARE.</summary>
		public const int DriverTypeHardware = 1;
		/// <summary>D3D_DRIVER_TYPE_WARP.</summary>
		public const int DriverTypeWarp = 5;
		/// <summary>D3D11_CREATE_DEVICE_BGRA_SUPPORT.</summary>
		public const uint CreateBgraSupport = 0x20;
		/// <summary>D3D11_CREATE_DEVICE_VIDEO_SUPPORT.</summary>
		public const uint CreateVideoSupport = 0x800;
		/// <summary>D3D11_SDK_VERSION.</summary>
		public const uint SdkVersion = 7;
		/// <summary>D3D11_BIND_RENDER_TARGET.</summary>
		public const uint BindRenderTarget = 0x20;
		/// <summary>D3D11_USAGE_STAGING.</summary>
		public const uint UsageStaging = 3;
		/// <summary>D3D11_CPU_ACCESS_READ.</summary>
		public const uint CpuAccessRead = 0x20000;
		/// <summary>D3D11_MAP_READ.</summary>
		public const int MapRead = 1;
	}
}

/// <summary>D3D11_TEXTURE2D_DESC (DXGI_SAMPLE_DESC's Count and Quality inline).</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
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

/// <summary>D3D11_MAPPED_SUBRESOURCE.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
struct D3D11MappedSubresource
{
	public nint Data;
	public uint RowPitch;
	public uint DepthPitch;
}

/// <summary>What a player reports, in the neutral terms both backends map onto their media events.</summary>
enum WindowsMediaEventKind
{
	None,
	Opened,
	Duration,
	Size,
	Playing,
	Paused,
	Buffering,
	Ended,
	Progress,
	Error,
	FirstFrame,
	Seeked,
}

/// <summary>Media Foundation's MF_MEDIA_ENGINE_EVENT codes and what the players make of them.</summary>
static class WindowsMediaEvents
{
	public const uint LoadStart = 1;
	public const uint Progress = 2;
	public const uint Error = 5;
	public const uint Stalled = 7;
	public const uint Play = 8;
	public const uint Pause = 9;
	public const uint LoadedMetadata = 10;
	public const uint Waiting = 12;
	public const uint Playing = 13;
	public const uint CanPlay = 14;
	public const uint Seeked = 17;
	public const uint Ended = 19;
	public const uint DurationChange = 21;
	public const uint FormatChange = 1000;
	public const uint BufferingStarted = 1005;
	public const uint BufferingEnded = 1006;
	public const uint FirstFrameReady = 1009;

	public static WindowsMediaEventKind Map(uint code) => code switch
	{
		LoadedMetadata => WindowsMediaEventKind.Opened,
		DurationChange => WindowsMediaEventKind.Duration,
		FormatChange => WindowsMediaEventKind.Size,
		Playing => WindowsMediaEventKind.Playing,
		Pause => WindowsMediaEventKind.Paused,
		Waiting or Stalled or BufferingStarted => WindowsMediaEventKind.Buffering,
		Ended => WindowsMediaEventKind.Ended,
		Progress or BufferingEnded => WindowsMediaEventKind.Progress,
		Error => WindowsMediaEventKind.Error,
		FirstFrameReady => WindowsMediaEventKind.FirstFrame,
		Seeked => WindowsMediaEventKind.Seeked,
		_ => WindowsMediaEventKind.None,
	};

	/// <summary>MF_MEDIA_ENGINE_ERR: what a media engine error code means.</summary>
	public static string ErrorText(int code, int extended) => code switch
	{
		1 => "Playback was aborted.",
		2 => $"A network error stopped the media (0x{extended:X8}).",
		3 => $"The media couldn't be decoded (0x{extended:X8}).",
		4 => $"The media format or source isn't supported (0x{extended:X8}).",
		5 => "The media is encrypted.",
		_ => $"Playback failed (0x{extended:X8}).",
	};

	/// <summary>Media Foundation's durations: NaN until known, +∞ for live streams; both as zero.</summary>
	public static TimeSpan Seconds(double seconds)
		=> double.IsFinite(seconds) && seconds > 0 ? TimeSpan.FromSeconds(seconds) : TimeSpan.Zero;
}

/// <summary>Pixel helpers for the players' and cameras' frames.</summary>
static class WindowsVideoPixels
{
	/// <summary>
	/// Copies rows of 32-bit pixels from <paramref name="source"/> (rows <paramref name="sourcePitch"/> apart; negative for
	/// bottom-up buffers, with <paramref name="source"/> at the top row) into packed rows, forcing alpha opaque.
	/// </summary>
	public static void CopyOpaque(ReadOnlySpan<byte> source, int sourceStart, int sourcePitch, Span<byte> destination, int width, int height)
	{
		var rowBytes = width * 4;
		for (var y = 0; y < height; y++)
		{
			var from = source.Slice(sourceStart + y * sourcePitch, rowBytes);
			var to = destination.Slice(y * rowBytes, rowBytes);
			from.CopyTo(to);
			for (var x = 3; x < rowBytes; x += 4)
				to[x] = 255;
		}
	}

	/// <summary>Swaps BGRA to RGBA (or back) in place.</summary>
	public static void SwapRedBlue(Span<byte> pixels)
	{
		for (var i = 0; i + 3 < pixels.Length; i += 4)
			(pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
	}

	/// <summary>The fraction of <paramref name="duration"/> buffered by the ranges (start, end pairs in seconds) up to the furthest end.</summary>
	public static double BufferedFraction(IReadOnlyList<(double Start, double End)> ranges, double duration)
	{
		if (!double.IsFinite(duration) || duration <= 0 || ranges.Count == 0)
			return 0;
		var end = ranges.Max(r => r.End);
		return Math.Clamp(end / duration, 0, 1);
	}

	/// <summary>A frame rate or size packed in a UINT64 media type attribute (high 32 bits, low 32 bits).</summary>
	public static (uint High, uint Low) Unpack(ulong value) => ((uint)(value >> 32), (uint)(value & 0xFFFFFFFF));

	public static ulong Pack(uint high, uint low) => ((ulong)high << 32) | low;
}
