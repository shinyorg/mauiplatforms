using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Maui.Platform.Win32;

namespace Platform.Maui.Skia.Windows.Tests;

/// <summary>
/// Every Media Foundation, Direct3D 11 and IStream vtable slot, interface id, GUID, constant and struct layout the
/// Windows hosts use, counted again from the mingw-w64 headers in WindowsSdk (see its README): a wrong slot calls the
/// wrong method, and a wrong GUID or constant fails, only on Windows.
/// </summary>
public partial class MediaFoundationAbiHeaderTests
{
	static readonly Lazy<WindowsHeaders> Sdk = new(WindowsHeaders.Load);

	public static TheoryData<string, string, int> SlotCases => new()
	{
		{ "IMFAttributes", "GetUINT32", MediaFoundationAbi.Attributes.GetUINT32 },
		{ "IMFAttributes", "GetUINT64", MediaFoundationAbi.Attributes.GetUINT64 },
		{ "IMFAttributes", "GetGUID", MediaFoundationAbi.Attributes.GetGUID },
		{ "IMFAttributes", "GetAllocatedString", MediaFoundationAbi.Attributes.GetAllocatedString },
		{ "IMFAttributes", "SetUINT32", MediaFoundationAbi.Attributes.SetUINT32 },
		{ "IMFAttributes", "SetUINT64", MediaFoundationAbi.Attributes.SetUINT64 },
		{ "IMFAttributes", "SetGUID", MediaFoundationAbi.Attributes.SetGUID },
		{ "IMFAttributes", "SetUnknown", MediaFoundationAbi.Attributes.SetUnknown },
		{ "IMFActivate", "ActivateObject", MediaFoundationAbi.Activate.ActivateObject },
		{ "IMFActivate", "ShutdownObject", MediaFoundationAbi.Activate.ShutdownObject },
		{ "IMFSample", "GetSampleTime", MediaFoundationAbi.Sample.GetSampleTime },
		{ "IMFSample", "SetSampleTime", MediaFoundationAbi.Sample.SetSampleTime },
		{ "IMFSample", "SetSampleDuration", MediaFoundationAbi.Sample.SetSampleDuration },
		{ "IMFSample", "ConvertToContiguousBuffer", MediaFoundationAbi.Sample.ConvertToContiguousBuffer },
		{ "IMFSample", "AddBuffer", MediaFoundationAbi.Sample.AddBuffer },
		{ "IMFMediaBuffer", "Lock", MediaFoundationAbi.MediaBuffer.Lock },
		{ "IMFMediaBuffer", "Unlock", MediaFoundationAbi.MediaBuffer.Unlock },
		{ "IMFMediaBuffer", "SetCurrentLength", MediaFoundationAbi.MediaBuffer.SetCurrentLength },
		{ "IMF2DBuffer", "Lock2D", MediaFoundationAbi.Buffer2D.Lock2D },
		{ "IMF2DBuffer", "Unlock2D", MediaFoundationAbi.Buffer2D.Unlock2D },
		{ "IMFSourceReader", "SetStreamSelection", MediaFoundationAbi.SourceReader.SetStreamSelection },
		{ "IMFSourceReader", "GetCurrentMediaType", MediaFoundationAbi.SourceReader.GetCurrentMediaType },
		{ "IMFSourceReader", "SetCurrentMediaType", MediaFoundationAbi.SourceReader.SetCurrentMediaType },
		{ "IMFSourceReader", "ReadSample", MediaFoundationAbi.SourceReader.ReadSample },
		{ "IMFMediaSource", "Shutdown", MediaFoundationAbi.MediaSource.Shutdown },
		{ "IMFSinkWriter", "AddStream", MediaFoundationAbi.SinkWriter.AddStream },
		{ "IMFSinkWriter", "SetInputMediaType", MediaFoundationAbi.SinkWriter.SetInputMediaType },
		{ "IMFSinkWriter", "BeginWriting", MediaFoundationAbi.SinkWriter.BeginWriting },
		{ "IMFSinkWriter", "WriteSample", MediaFoundationAbi.SinkWriter.WriteSample },
		{ "IMFSinkWriter", "Finalize", MediaFoundationAbi.SinkWriter.Finalize },
		{ "IMFMediaEngineClassFactory", "CreateInstance", MediaFoundationAbi.EngineFactory.CreateInstance },
		{ "IMFMediaEngine", "GetError", MediaFoundationAbi.Engine.GetError },
		{ "IMFMediaEngine", "SetSource", MediaFoundationAbi.Engine.SetSource },
		{ "IMFMediaEngine", "GetBuffered", MediaFoundationAbi.Engine.GetBuffered },
		{ "IMFMediaEngine", "Load", MediaFoundationAbi.Engine.Load },
		{ "IMFMediaEngine", "GetCurrentTime", MediaFoundationAbi.Engine.GetCurrentTime },
		{ "IMFMediaEngine", "SetCurrentTime", MediaFoundationAbi.Engine.SetCurrentTime },
		{ "IMFMediaEngine", "GetDuration", MediaFoundationAbi.Engine.GetDuration },
		{ "IMFMediaEngine", "IsPaused", MediaFoundationAbi.Engine.IsPaused },
		{ "IMFMediaEngine", "SetDefaultPlaybackRate", MediaFoundationAbi.Engine.SetDefaultPlaybackRate },
		{ "IMFMediaEngine", "SetPlaybackRate", MediaFoundationAbi.Engine.SetPlaybackRate },
		{ "IMFMediaEngine", "SetLoop", MediaFoundationAbi.Engine.SetLoop },
		{ "IMFMediaEngine", "Play", MediaFoundationAbi.Engine.Play },
		{ "IMFMediaEngine", "Pause", MediaFoundationAbi.Engine.Pause },
		{ "IMFMediaEngine", "SetMuted", MediaFoundationAbi.Engine.SetMuted },
		{ "IMFMediaEngine", "SetVolume", MediaFoundationAbi.Engine.SetVolume },
		{ "IMFMediaEngine", "HasVideo", MediaFoundationAbi.Engine.HasVideo },
		{ "IMFMediaEngine", "GetNativeVideoSize", MediaFoundationAbi.Engine.GetNativeVideoSize },
		{ "IMFMediaEngine", "Shutdown", MediaFoundationAbi.Engine.Shutdown },
		{ "IMFMediaEngine", "TransferVideoFrame", MediaFoundationAbi.Engine.TransferVideoFrame },
		{ "IMFMediaEngine", "OnVideoStreamTick", MediaFoundationAbi.Engine.OnVideoStreamTick },
		{ "IMFMediaError", "GetErrorCode", MediaFoundationAbi.MediaError.GetErrorCode },
		{ "IMFMediaError", "GetExtendedErrorCode", MediaFoundationAbi.MediaError.GetExtendedErrorCode },
		{ "IMFMediaTimeRange", "GetLength", MediaFoundationAbi.TimeRange.GetLength },
		{ "IMFMediaTimeRange", "GetStart", MediaFoundationAbi.TimeRange.GetStart },
		{ "IMFMediaTimeRange", "GetEnd", MediaFoundationAbi.TimeRange.GetEnd },
		{ "IMFDXGIDeviceManager", "ResetDevice", MediaFoundationAbi.DxgiDeviceManager.ResetDevice },
		{ "ID3D11Device", "CreateTexture2D", MediaFoundationAbi.D3D11Device.CreateTexture2D },
		{ "ID3D11Device", "GetImmediateContext", MediaFoundationAbi.D3D11Device.GetImmediateContext },
		{ "ID3D11DeviceContext", "Map", MediaFoundationAbi.D3D11Context.Map },
		{ "ID3D11DeviceContext", "Unmap", MediaFoundationAbi.D3D11Context.Unmap },
		{ "ID3D11DeviceContext", "CopyResource", MediaFoundationAbi.D3D11Context.CopyResource },
		{ "ID3D10Multithread", "SetMultithreadProtected", MediaFoundationAbi.Multithread.SetMultithreadProtected },
		{ "IStream", "Seek", MediaFoundationAbi.Stream.Seek },
	};

	[Theory]
	[MemberData(nameof(SlotCases))]
	public void SlotMatchesTheHeaders(string iface, string method, int slot) => Assert.Equal(method, Sdk.Value.Slots(iface)[slot]);

	[Theory]
	[InlineData("IMFActivate")]
	[InlineData("IMFSample")]
	[InlineData("IMFMediaType")]
	public void AttributeSlotsHoldOnDerivedInterfaces(string iface)
	{
		// The attribute helpers are called on media types, activates and samples through IMFAttributes' slots.
		var attributes = Sdk.Value.Slots("IMFAttributes");
		Assert.Equal(MediaFoundationAbi.Attributes.Count, attributes.Count);
		Assert.Equal(attributes, Sdk.Value.Slots(iface).Take(attributes.Count));
	}

	[Fact]
	public void RemoteOnlyMethodsHaveNoSlot()
	{
		// IMFMediaEventGenerator's [call_as] RemoteBeginGetEvent and RemoteEndGetEvent aren't in the vtable.
		Assert.Equal(["GetEvent", "BeginGetEvent", "EndGetEvent", "QueueEvent"], Sdk.Value.Slots("IMFMediaEventGenerator").Skip(3));
	}

	[Fact]
	public void MediaEngineNotifyHasOneMethod() =>
		// The hosts implement IMFMediaEngineNotify as a source-generated COM class with only EventNotify.
		Assert.Equal(["QueryInterface", "AddRef", "Release", "EventNotify"], Sdk.Value.Slots("IMFMediaEngineNotify"));

	public static TheoryData<string, string> InterfaceIdCases => new()
	{
		{ "IMFMediaEngineClassFactory", MediaFoundationAbi.IID_IMFMediaEngineClassFactory.ToString() },
		{ "IMFMediaEngine", MediaFoundationAbi.IID_IMFMediaEngine.ToString() },
		{ "IMFMediaEngineNotify", MediaFoundationAbi.IID_IMFMediaEngineNotify },
		{ "IMFMediaSource", MediaFoundationAbi.IID_IMFMediaSource.ToString() },
		{ "IMF2DBuffer", MediaFoundationAbi.IID_IMF2DBuffer.ToString() },
		{ "ID3D11Texture2D", MediaFoundationAbi.IID_ID3D11Texture2D.ToString() },
		{ "ID3D10Multithread", MediaFoundationAbi.IID_ID3D10Multithread.ToString() },
	};

	[Theory]
	[MemberData(nameof(InterfaceIdCases))]
	public void InterfaceIdMatchesTheHeaders(string iface, string id) => Assert.Equal(Sdk.Value.Interfaces[iface].Id, new Guid(id));

	public static TheoryData<string, string> GuidCases => new()
	{
		{ "CLSID_MFMediaEngineClassFactory", MediaFoundationAbi.CLSID_MFMediaEngineClassFactory.ToString() },
		{ "MF_MEDIA_ENGINE_CALLBACK", MediaFoundationAbi.MF_MEDIA_ENGINE_CALLBACK.ToString() },
		{ "MF_MEDIA_ENGINE_DXGI_MANAGER", MediaFoundationAbi.MF_MEDIA_ENGINE_DXGI_MANAGER.ToString() },
		{ "MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT", MediaFoundationAbi.MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT.ToString() },
		{ "MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE", MediaFoundationAbi.MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE.ToString() },
		{ "MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID", MediaFoundationAbi.MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID.ToString() },
		{ "MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME", MediaFoundationAbi.MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME.ToString() },
		{ "MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK", MediaFoundationAbi.MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK.ToString() },
		{ "MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING", MediaFoundationAbi.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING.ToString() },
		{ "MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS", MediaFoundationAbi.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS.ToString() },
		{ "MF_MT_MAJOR_TYPE", MediaFoundationAbi.MF_MT_MAJOR_TYPE.ToString() },
		{ "MF_MT_SUBTYPE", MediaFoundationAbi.MF_MT_SUBTYPE.ToString() },
		{ "MF_MT_FRAME_SIZE", MediaFoundationAbi.MF_MT_FRAME_SIZE.ToString() },
		{ "MF_MT_FRAME_RATE", MediaFoundationAbi.MF_MT_FRAME_RATE.ToString() },
		{ "MF_MT_DEFAULT_STRIDE", MediaFoundationAbi.MF_MT_DEFAULT_STRIDE.ToString() },
		{ "MF_MT_INTERLACE_MODE", MediaFoundationAbi.MF_MT_INTERLACE_MODE.ToString() },
		{ "MF_MT_AVG_BITRATE", MediaFoundationAbi.MF_MT_AVG_BITRATE.ToString() },
		{ "MF_MT_PIXEL_ASPECT_RATIO", MediaFoundationAbi.MF_MT_PIXEL_ASPECT_RATIO.ToString() },
		{ "MFMediaType_Video", MediaFoundationAbi.MFMediaType_Video.ToString() },
		{ "MFVideoFormat_RGB32", MediaFoundationAbi.MFVideoFormat_RGB32.ToString() },
		{ "MFVideoFormat_H264", MediaFoundationAbi.MFVideoFormat_H264.ToString() },
	};

	[Theory]
	[MemberData(nameof(GuidCases))]
	public void GuidMatchesTheHeaders(string name, string id) => Assert.Equal(Sdk.Value.Guids[name], new Guid(id));

	public static TheoryData<string, long> ConstantCases => new()
	{
		{ "DXGI_FORMAT_B8G8R8A8_UNORM", MediaFoundationAbi.DXGI_FORMAT_B8G8R8A8_UNORM },
		{ "MFVideoInterlace_Progressive", MediaFoundationAbi.MFVideoInterlace_Progressive },
		{ "MF_SOURCE_READER_FIRST_VIDEO_STREAM", MediaFoundationAbi.FirstVideoStream },
		{ "MF_SOURCE_READERF_ENDOFSTREAM", MediaFoundationAbi.ReaderEndOfStream },
		{ "D3D_DRIVER_TYPE_HARDWARE", MediaFoundationAbi.D3D11.DriverTypeHardware },
		{ "D3D_DRIVER_TYPE_WARP", MediaFoundationAbi.D3D11.DriverTypeWarp },
		{ "D3D11_CREATE_DEVICE_BGRA_SUPPORT", MediaFoundationAbi.D3D11.CreateBgraSupport },
		{ "D3D11_CREATE_DEVICE_VIDEO_SUPPORT", MediaFoundationAbi.D3D11.CreateVideoSupport },
		{ "D3D11_SDK_VERSION", MediaFoundationAbi.D3D11.SdkVersion },
		{ "D3D11_BIND_RENDER_TARGET", MediaFoundationAbi.D3D11.BindRenderTarget },
		{ "D3D11_USAGE_STAGING", MediaFoundationAbi.D3D11.UsageStaging },
		{ "D3D11_CPU_ACCESS_READ", MediaFoundationAbi.D3D11.CpuAccessRead },
		{ "D3D11_MAP_READ", MediaFoundationAbi.D3D11.MapRead },
		{ "MF_MEDIA_ENGINE_EVENT_LOADSTART", WindowsMediaEvents.LoadStart },
		{ "MF_MEDIA_ENGINE_EVENT_PROGRESS", WindowsMediaEvents.Progress },
		{ "MF_MEDIA_ENGINE_EVENT_ERROR", WindowsMediaEvents.Error },
		{ "MF_MEDIA_ENGINE_EVENT_STALLED", WindowsMediaEvents.Stalled },
		{ "MF_MEDIA_ENGINE_EVENT_PLAY", WindowsMediaEvents.Play },
		{ "MF_MEDIA_ENGINE_EVENT_PAUSE", WindowsMediaEvents.Pause },
		{ "MF_MEDIA_ENGINE_EVENT_LOADEDMETADATA", WindowsMediaEvents.LoadedMetadata },
		{ "MF_MEDIA_ENGINE_EVENT_WAITING", WindowsMediaEvents.Waiting },
		{ "MF_MEDIA_ENGINE_EVENT_PLAYING", WindowsMediaEvents.Playing },
		{ "MF_MEDIA_ENGINE_EVENT_CANPLAY", WindowsMediaEvents.CanPlay },
		{ "MF_MEDIA_ENGINE_EVENT_SEEKED", WindowsMediaEvents.Seeked },
		{ "MF_MEDIA_ENGINE_EVENT_ENDED", WindowsMediaEvents.Ended },
		{ "MF_MEDIA_ENGINE_EVENT_DURATIONCHANGE", WindowsMediaEvents.DurationChange },
		{ "MF_MEDIA_ENGINE_EVENT_FORMATCHANGE", WindowsMediaEvents.FormatChange },
		{ "MF_MEDIA_ENGINE_EVENT_BUFFERINGSTARTED", WindowsMediaEvents.BufferingStarted },
		{ "MF_MEDIA_ENGINE_EVENT_BUFFERINGENDED", WindowsMediaEvents.BufferingEnded },
		{ "MF_MEDIA_ENGINE_EVENT_FIRSTFRAMEREADY", WindowsMediaEvents.FirstFrameReady },
	};

	[Theory]
	[MemberData(nameof(ConstantCases))]
	public void ConstantMatchesTheHeaders(string name, long value) => Assert.Equal(Sdk.Value.Constants[name], value);

	[Fact]
	public void StartupVersionMatchesTheHeaders()
	{
		// mfapi.h's MF_VERSION: MF_SDK_VERSION (2 from Windows 7 on, the last definition) << 16 | MF_API_VERSION.
		var defines = Sdk.Value.Defines;
		Assert.Equal(MediaFoundationAbi.Version, defines["MF_SDK_VERSION"] << 16 | defines["MF_API_VERSION"]);
	}

	[Fact]
	public void TextureDescriptionMatchesTheHeaders()
	{
		// D3D11_TEXTURE2D_DESC, DXGI_SAMPLE_DESC inline: every field is a UINT or an enum (32 bits each).
		var fields = Sdk.Value.Fields("D3D11_TEXTURE2D_DESC");
		Assert.Equal(["Width", "Height", "MipLevels", "ArraySize", "Format", "SampleDesc.Count", "SampleDesc.Quality", "Usage", "BindFlags", "CPUAccessFlags", "MiscFlags"], fields.Select(f => f.Name));
		Assert.All(fields, f => Assert.True(f.Type == "UINT" || Sdk.Value.Enums.Contains(f.Type), $"{f.Name} is a {f.Type}"));

		var desc = new D3D11Texture2DDesc
		{
			Width = 1,
			Height = 2,
			MipLevels = 3,
			ArraySize = 4,
			Format = 5,
			SampleCount = 6,
			SampleQuality = 7,
			Usage = 8,
			BindFlags = 9,
			CpuAccessFlags = 10,
			MiscFlags = 11,
		};
		Assert.Equal(fields.Count * sizeof(uint), Unsafe.SizeOf<D3D11Texture2DDesc>());
		Assert.Equal([1u, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], MemoryMarshal.Cast<D3D11Texture2DDesc, uint>(new ReadOnlySpan<D3D11Texture2DDesc>(ref desc)).ToArray());
	}

	[Fact]
	public void MappedSubresourceMatchesTheHeaders()
	{
		var fields = Sdk.Value.Fields("D3D11_MAPPED_SUBRESOURCE");
		Assert.Equal([("pData", "void*"), ("RowPitch", "UINT"), ("DepthPitch", "UINT")], fields);

		var mapped = new D3D11MappedSubresource { Data = 0x1234, RowPitch = 7, DepthPitch = 9 };
		var bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<D3D11MappedSubresource>(ref mapped));
		Assert.Equal(nint.Size + 2 * sizeof(uint), bytes.Length);
		Assert.Equal(0x1234, MemoryMarshal.Read<nint>(bytes));
		Assert.Equal(7u, MemoryMarshal.Read<uint>(bytes[nint.Size..]));
		Assert.Equal(9u, MemoryMarshal.Read<uint>(bytes[(nint.Size + sizeof(uint))..]));
	}
}

/// <summary>Interfaces, GUIDs, enums, constants and structs read from the mingw-w64 IDL and mfapi.h in WindowsSdk.</summary>
sealed partial class WindowsHeaders
{
	static readonly string[] Files =
	[
		"mfobjects.idl", "mfidl.idl", "mfreadwrite.idl", "mfmediaengine.idl", "mfapi.h",
		"d3d11.idl", "d3d10.idl", "d3dcommon.idl", "dxgiformat.idl", "dxgicommon.idl", "objidlbase.idl", "objidl.idl", "oleidl.idl",
	];

	public Dictionary<string, (Guid Id, string Base, List<string> Methods)> Interfaces { get; } = [];
	public Dictionary<string, Guid> Guids { get; } = [];
	public Dictionary<string, long> Constants { get; } = [];
	public Dictionary<string, long> Defines { get; } = [];
	public HashSet<string> Enums { get; } = [];
	readonly Dictionary<string, List<(string Name, string Type)>> _structs = [];

	[GeneratedRegex(@"\bcpp_quote\s*\(\s*""(?:[^""\\\n]|\\.)*""\s*\)")]
	private static partial Regex CppQuotePattern();

	[GeneratedRegex(@"\b(?:EXTERN_GUID|DEFINE_GUID)\s*\(\s*(\w+)\s*,\s*0x([0-9a-fA-F]+)\s*,\s*0x([0-9a-fA-F]+)\s*,\s*0x([0-9a-fA-F]+)((?:\s*,\s*0x[0-9a-fA-F]+){8})\s*\)")]
	private static partial Regex GuidPattern();

	[GeneratedRegex(@"#define\s+DEFINE_MEDIATYPE_GUID\s*\(\s*name\s*,\s*format\s*\)\s*DEFINE_GUID\s*\(\s*name\s*,\s*format\s*,\s*0x([0-9a-fA-F]+)\s*,\s*0x([0-9a-fA-F]+)((?:\s*,\s*0x[0-9a-fA-F]+){8})\s*\)")]
	private static partial Regex MediaTypeBasePattern();

	[GeneratedRegex(@"^\s*DEFINE_MEDIATYPE_GUID\s*\(\s*(\w+)\s*,\s*(?:FCC\s*\(\s*'(\w{4})'\s*\)|(\w+))\s*\)", RegexOptions.Multiline)]
	private static partial Regex MediaTypePattern();

	[GeneratedRegex(@"^\s*#define\s+(\w+)\s+(0x[0-9a-fA-F]+|\d+)\s*$", RegexOptions.Multiline)]
	private static partial Regex DefinePattern();

	[GeneratedRegex(@"\[([^\[\]]*\buuid\s*\(\s*([0-9a-fA-F-]+)\s*\)[^\[\]]*)\]\s*interface\s+(\w+)\s*:\s*(\w+)\s*\{(.*?)\n\}", RegexOptions.Singleline)]
	private static partial Regex InterfacePattern();

	[GeneratedRegex(@"^(?<attrs>(?:\[[^\]]*\]\s*)*)(?:const\s+)?\w+(?:\s*\*+)?\s+\*?(?<name>\w+)\s*\(")]
	private static partial Regex MethodPattern();

	[GeneratedRegex(@"\benum\s+(\w*)\s*\{(.*?)\}\s*(\w*)", RegexOptions.Singleline)]
	private static partial Regex EnumPattern();

	[GeneratedRegex(@"^\s*(\w+)\s*(?:=\s*(.+?))?\s*$", RegexOptions.Singleline)]
	private static partial Regex EnumEntryPattern();

	[GeneratedRegex(@"\bconst\s+\w+\s+(\w+)\s*=\s*(0x[0-9a-fA-F]+|\d+)\s*;")]
	private static partial Regex ConstPattern();

	[GeneratedRegex(@"\btypedef\s+struct\s+(\w+)\s*\{([^{}]*)\}", RegexOptions.Singleline)]
	private static partial Regex StructPattern();

	[GeneratedRegex(@"^(?:const\s+)?(\w+)\s*(\**)\s*(\w+)$")]
	private static partial Regex FieldPattern();

	public static WindowsHeaders Load()
	{
		var headers = new WindowsHeaders();
		var directory = Path.Combine(AppContext.BaseDirectory, "WindowsSdk");
		var sources = Files.Select(f => File.ReadAllText(Path.Combine(directory, f))).ToList();
		sources.ForEach(headers.ReadGuids);
		sources.Where((_, i) => Files[i].EndsWith(".h", StringComparison.Ordinal)).ToList().ForEach(headers.ReadDefines);
		sources.Where((_, i) => Files[i].EndsWith(".idl", StringComparison.Ordinal)).Select(Clean).ToList().ForEach(headers.ReadIdl);
		return headers;
	}

	// cpp_quote text goes straight to the C header (it holds the GUIDs, read before this); comments go too.
	static string Clean(string idl)
	{
		var text = CppQuotePattern().Replace(idl, "");
		text = Regex.Replace(text, @"/\*.*?\*/", "", RegexOptions.Singleline);
		return Regex.Replace(text, @"//[^\n]*", "");
	}

	static long Number(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
		? long.Parse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
		: long.Parse(text, CultureInfo.InvariantCulture);

	static byte[] Bytes(string list) => [.. list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(b => (byte)Number(b))];

	static Guid MakeGuid(long a, long b, long c, byte[] d) => new(unchecked((int)a), unchecked((short)b), unchecked((short)c), d);

	void ReadGuids(string text)
	{
		foreach (Match m in GuidPattern().Matches(text))
			Guids.TryAdd(m.Groups[1].Value, MakeGuid(Number("0x" + m.Groups[2].Value), Number("0x" + m.Groups[3].Value), Number("0x" + m.Groups[4].Value), Bytes(m.Groups[5].Value)));
	}

	void ReadDefines(string text)
	{
		// The last definition wins (mfapi.h's MF_SDK_VERSION is 1 before Windows 7, then 2).
		foreach (Match m in DefinePattern().Matches(text))
			Defines[m.Groups[1].Value] = Number(m.Groups[2].Value);

		// DEFINE_MEDIATYPE_GUID(name, format): the format code over mfapi.h's base GUID.
		var baseMatch = MediaTypeBasePattern().Match(text);
		if (!baseMatch.Success)
			return;
		var b = Number("0x" + baseMatch.Groups[1].Value);
		var c = Number("0x" + baseMatch.Groups[2].Value);
		var tail = Bytes(baseMatch.Groups[3].Value);
		foreach (Match m in MediaTypePattern().Matches(text).Where(m => m.Groups[2].Success || Defines.ContainsKey(m.Groups[3].Value)))
		{
			// FCC('H264') puts the first character in the lowest byte.
			var code = m.Groups[2].Success
				? m.Groups[2].Value.Select((ch, i) => (uint)ch << (8 * i)).Aggregate(0u, (a, v) => a | v)
				: (uint)Defines[m.Groups[3].Value];
			Guids.TryAdd(m.Groups[1].Value, MakeGuid(code, b, c, tail));
		}
	}

	void ReadIdl(string text)
	{
		foreach (Match m in InterfacePattern().Matches(text))
		{
			// A [call_as] method is the remote form of the [local] one before it: it has no slot in the C vtable.
			var methods = m.Groups[5].Value.Split(';')
				.Select(s => Regex.Replace(s, @"\s+", " ").Trim())
				.Where(s => !Regex.IsMatch(s, @"^(typedef|struct|enum|union)\b"))
				.Select(s => MethodPattern().Match(s))
				.Where(mm => mm.Success && !mm.Groups["attrs"].Value.Contains("call_as", StringComparison.Ordinal))
				.Select(mm => mm.Groups["name"].Value)
				.ToList();
			Interfaces.TryAdd(m.Groups[3].Value, (new Guid(m.Groups[2].Value), m.Groups[4].Value, methods));
		}

		foreach (Match m in EnumPattern().Matches(text))
		{
			Enums.Add(m.Groups[1].Value);
			Enums.Add(m.Groups[3].Value);
			long? next = 0;
			foreach (var entry in m.Groups[2].Value.Split(',').Select(e => EnumEntryPattern().Match(e)).Where(e => e.Success))
			{
				var value = entry.Groups[2].Success ? Value(entry.Groups[2].Value) : next;
				if (value is { } known)
					Constants.TryAdd(entry.Groups[1].Value, known);
				next = value + 1;
			}
		}

		foreach (Match m in ConstPattern().Matches(text))
			Constants.TryAdd(m.Groups[1].Value, Number(m.Groups[2].Value));

		foreach (Match m in StructPattern().Matches(text))
		{
			var fields = m.Groups[2].Value.Split(';')
				// Field attributes ([unique] on a pointer) aren't part of the C layout.
				.Select(f => FieldPattern().Match(Regex.Replace(Regex.Replace(f, @"\[[^\]]*\]", ""), @"\s+", " ").Trim()))
				.Where(f => f.Success)
				.Select(f => (Name: f.Groups[3].Value, Type: f.Groups[1].Value + f.Groups[2].Value))
				.ToList();
			_structs.TryAdd(m.Groups[1].Value, fields);
		}
	}

	// An enum value: a number, or an earlier name; anything else (an expression) is left unknown.
	long? Value(string text)
	{
		var trimmed = text.Trim();
		if (Regex.IsMatch(trimmed, @"^(0x[0-9a-fA-F]+|\d+)$"))
			return Number(trimmed);
		return Constants.TryGetValue(trimmed, out var known) ? known : null;
	}

	public List<string> Slots(string name)
	{
		if (name == "IUnknown")
			return ["QueryInterface", "AddRef", "Release"];
		var (_, baseName, methods) = Interfaces[name];
		return [.. Slots(baseName), .. methods];
	}

	/// <summary>A struct's fields in order, nested structs flattened as Outer.Inner.</summary>
	public List<(string Name, string Type)> Fields(string name) =>
		[.. _structs[name].SelectMany(f => _structs.ContainsKey(f.Type)
			? Fields(f.Type).Select(inner => ($"{f.Name}.{inner.Name}", inner.Type))
			: [f])];
}
