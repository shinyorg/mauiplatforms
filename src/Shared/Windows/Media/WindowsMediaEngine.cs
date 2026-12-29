// Compiled into each drawn backend's Windows host as an internal type; each host's player (Media/WindowsMedia.cs) maps
// it onto its backend's media contract.
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using static Microsoft.Maui.Platform.Win32.MediaFoundationAbi;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>A decoded video frame: BGRA pixels, rows packed, opaque. Returned to the engine with <see cref="WindowsMediaEngine.Recycle"/>.</summary>
sealed record WindowsVideoFrame(byte[] Pixels, int Width, int Height);

/// <summary>
/// Media Foundation's media engine (IMFMediaEngine, the engine behind HTML video in Windows) in frame-server mode: audio
/// plays through the engine, video frames are decoded on the GPU (Direct3D 11) and read back to the CPU by a frame
/// thread, then handed to the UI thread as BGRA pixels. Created and driven on the UI thread; events and frames arrive
/// there through <c>post</c>.
/// </summary>
sealed unsafe class WindowsMediaEngine : IDisposable
{
	readonly Action<Action> _post;
	readonly D3D11FrameReader? _frames;
	readonly MediaEngineNotify _notify;
	readonly ConcurrentBag<byte[]> _spare = new();
	readonly Thread? _frameThread;
	nint _engine;
	volatile bool _disposed;
	volatile bool _hasSource;
	int _width;
	int _height;

	/// <summary>An engine event, mapped (on the UI thread).</summary>
	public event Action<WindowsMediaEventKind, string?>? Event;

	/// <summary>A new frame (on the UI thread).</summary>
	public event Action<WindowsVideoFrame>? FrameReady;

	WindowsMediaEngine(Action<Action> post)
	{
		_post = post;
		_notify = new MediaEngineNotify(OnEngineEvent);
		_frames = D3D11FrameReader.Create();
		var attributes = MediaFoundation.CreateAttributes(3);
		var notify = Win32Com.Pointer(_notify, new Guid(IID_IMFMediaEngineNotify));
		MediaFoundation.SetUnknown(attributes, MF_MEDIA_ENGINE_CALLBACK, notify);
		if (_frames is not null)
			MediaFoundation.SetUnknown(attributes, MF_MEDIA_ENGINE_DXGI_MANAGER, _frames.Manager);
		MediaFoundation.SetUInt32(attributes, MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT, DXGI_FORMAT_B8G8R8A8_UNORM);

		nint factory = 0;
		var clsid = CLSID_MFMediaEngineClassFactory;
		var iid = IID_IMFMediaEngineClassFactory;
		var hr = Win32Com.CoCreateInstance(&clsid, 0, 1, &iid, &factory);
		if (hr >= 0)
		{
			nint engine = 0;
			hr = ((delegate* unmanaged[Stdcall]<nint, uint, nint, nint*, int>)Win32Com.Slot(factory, EngineFactory.CreateInstance))(factory, 0, attributes, &engine);
			_engine = hr < 0 ? 0 : engine;
			Win32Com.Release(factory);
		}
		Win32Com.Release(notify);
		Win32Com.Release(attributes);
		if (_engine == 0)
		{
			MediaFoundation.Log($"The media engine couldn't be created (0x{hr:X8}).");
			return;
		}
		_frameThread = new Thread(FrameLoop) { IsBackground = true, Name = "Media frames" };
		_frameThread.Start();
	}

	/// <summary>A media engine, or null when Media Foundation isn't available (Windows N without the Media Feature Pack).</summary>
	public static WindowsMediaEngine? TryCreate(Action<Action> post)
	{
		if (!OperatingSystem.IsWindows() || !MediaFoundation.Startup())
			return null;
		var engine = new WindowsMediaEngine(post);
		if (engine._engine != 0)
			return engine;
		engine.Dispose();
		return null;
	}

	/// <summary>Opens <paramref name="url"/> (http(s) or file:///), or closes the current source with null.</summary>
	public void Open(string? url)
	{
		if (_engine == 0)
			return;
		_hasSource = url is not null;
		_width = _height = 0;
		// An empty source stops loading, as an HTML video element's removed src does.
		Win32Com.Call(_engine, Engine.SetSource, url ?? string.Empty, bstr: true);
		if (url is not null)
			Win32Com.Call(_engine, Engine.Load);
	}

	public void Play()
	{
		if (_engine != 0)
			Win32Com.Call(_engine, Engine.Play);
	}

	public void Pause()
	{
		if (_engine != 0)
			Win32Com.Call(_engine, Engine.Pause);
	}

	public TimeSpan Position
	{
		get => _engine == 0 ? TimeSpan.Zero : WindowsMediaEvents.Seconds(((delegate* unmanaged[Stdcall]<nint, double>)Win32Com.Slot(_engine, Engine.GetCurrentTime))(_engine));
		set
		{
			if (_engine != 0)
				Win32Com.Call(_engine, Engine.SetCurrentTime, value.TotalSeconds);
		}
	}

	public TimeSpan Duration => _engine == 0 ? TimeSpan.Zero : WindowsMediaEvents.Seconds(((delegate* unmanaged[Stdcall]<nint, double>)Win32Com.Slot(_engine, Engine.GetDuration))(_engine));

	public bool IsPaused => _engine == 0 || ((delegate* unmanaged[Stdcall]<nint, int>)Win32Com.Slot(_engine, Engine.IsPaused))(_engine) != 0;

	public double Volume
	{
		set
		{
			if (_engine != 0)
				Win32Com.Call(_engine, Engine.SetVolume, Math.Clamp(value, 0, 1));
		}
	}

	public bool Muted
	{
		set
		{
			if (_engine != 0)
				Win32Com.Call(_engine, Engine.SetMuted, value ? 1 : 0);
		}
	}

	public double Rate
	{
		set
		{
			if (_engine == 0 || value <= 0)
				return;
			Win32Com.Call(_engine, Engine.SetDefaultPlaybackRate, value);
			Win32Com.Call(_engine, Engine.SetPlaybackRate, value);
		}
	}

	public bool Loop
	{
		set
		{
			if (_engine != 0)
				Win32Com.Call(_engine, Engine.SetLoop, value ? 1 : 0);
		}
	}

	/// <summary>The video's natural size in pixels (0 × 0 before metadata and for audio).</summary>
	public (int Width, int Height) VideoSize
	{
		get
		{
			if (_engine == 0)
				return (0, 0);
			uint width = 0;
			uint height = 0;
			((delegate* unmanaged[Stdcall]<nint, uint*, uint*, int>)Win32Com.Slot(_engine, Engine.GetNativeVideoSize))(_engine, &width, &height);
			return ((int)width, (int)height);
		}
	}

	/// <summary>The buffered fraction (0..1) up to the furthest buffered range.</summary>
	public double Buffered
	{
		get
		{
			if (_engine == 0)
				return 0;
			var ranges = Win32Com.GetPointer(_engine, Engine.GetBuffered);
			if (ranges == 0)
				return 0;
			try
			{
				var count = ((delegate* unmanaged[Stdcall]<nint, uint>)Win32Com.Slot(ranges, TimeRange.GetLength))(ranges);
				var list = new List<(double, double)>();
				for (uint i = 0; i < count; i++)
				{
					double start = 0;
					double end = 0;
					((delegate* unmanaged[Stdcall]<nint, uint, double*, int>)Win32Com.Slot(ranges, TimeRange.GetStart))(ranges, i, &start);
					((delegate* unmanaged[Stdcall]<nint, uint, double*, int>)Win32Com.Slot(ranges, TimeRange.GetEnd))(ranges, i, &end);
					list.Add((start, end));
				}
				return WindowsVideoPixels.BufferedFraction(list, ((delegate* unmanaged[Stdcall]<nint, double>)Win32Com.Slot(_engine, Engine.GetDuration))(_engine));
			}
			finally
			{
				Win32Com.Release(ranges);
			}
		}
	}

	/// <summary>Gives a frame's buffer back for reuse once the UI no longer needs it.</summary>
	public void Recycle(WindowsVideoFrame frame) => _spare.Add(frame.Pixels);

	string ErrorText()
	{
		var error = Win32Com.GetPointer(_engine, Engine.GetError);
		if (error == 0)
			return "Playback failed.";
		var code = ((delegate* unmanaged[Stdcall]<nint, ushort>)Win32Com.Slot(error, MediaError.GetErrorCode))(error);
		var extended = ((delegate* unmanaged[Stdcall]<nint, int>)Win32Com.Slot(error, MediaError.GetExtendedErrorCode))(error);
		Win32Com.Release(error);
		return WindowsMediaEvents.ErrorText(code, extended);
	}

	// Media Foundation's thread: map, then hand to the UI thread.
	void OnEngineEvent(uint code, nuint param1, uint param2)
	{
		if (_disposed)
			return;
		var kind = WindowsMediaEvents.Map(code);
		if (kind == WindowsMediaEventKind.None)
			return;
		var text = kind == WindowsMediaEventKind.Error ? ErrorText() : null;
		_post(() =>
		{
			if (!_disposed)
				Event?.Invoke(kind, text);
		});
	}

	/// <summary>
	/// Reads new frames while a source is open: OnVideoStreamTick says when the engine has one, TransferVideoFrame
	/// draws it into the BGRA target and the staging copy brings it to the CPU. About every 4 ms while playing, so
	/// 60 fps video keeps up; slower while paused (a seek still shows its frame).
	/// </summary>
	void FrameLoop()
	{
		Win32Com.EnsureInitialized(multithreaded: true);
		while (!_disposed)
		{
			var produced = _hasSource && _frames is not null && TryReadFrame();
			Thread.Sleep(produced || !IsPaused ? 4 : 30);
		}
	}

	bool TryReadFrame()
	{
		long pts = 0;
		if (((delegate* unmanaged[Stdcall]<nint, long*, int>)Win32Com.Slot(_engine, Engine.OnVideoStreamTick))(_engine, &pts) != 0)
			return false;
		var (width, height) = VideoSize;
		if (width <= 0 || height <= 0)
			return false;
		var target = _frames!.Target((uint)width, (uint)height);
		if (target == 0)
			return false;
		var destination = new NativeRect(0, 0, width, height);
		// MFARGB: blue, green, red, alpha — opaque black bars.
		var border = 0xFF000000u;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint, void*, NativeRect*, uint*, int>)Win32Com.Slot(_engine, Engine.TransferVideoFrame))(_engine, target, null, &destination, &border);
		if (hr < 0)
			return false;
		var size = width * height * 4;
		var pixels = _spare.TryTake(out var spare) && spare.Length == size ? spare : new byte[size];
		if (!_frames.Read(pixels))
			return false;
		var frame = new WindowsVideoFrame(pixels, width, height);
		_post(() =>
		{
			if (_disposed)
				return;
			if (width != _width || height != _height)
			{
				_width = width;
				_height = height;
				Event?.Invoke(WindowsMediaEventKind.Size, null);
			}
			FrameReady?.Invoke(frame);
		});
		return true;
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_frameThread?.Join(500);
		if (_engine != 0)
		{
			Win32Com.Call(_engine, Engine.Shutdown);
			Win32Com.Release(_engine);
			_engine = 0;
		}
		_frames?.Dispose();
	}
}

/// <summary>Where a media source's bytes are: a URL the engine opens (files as file:/// URLs).</summary>
static class WindowsMediaSources
{
	/// <summary>A URL for a file path.</summary>
	public static string FileUrl(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;

	/// <summary>A file the app ships, next to the executable (MauiAsset items), as a URL; null when it isn't there.</summary>
	public static string? AppFileUrl(string name)
	{
		var path = Path.Combine(AppContext.BaseDirectory, name.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
		return File.Exists(path) ? FileUrl(path) : null;
	}

	/// <summary>An extension for bytes of <paramref name="mimeType"/> written to a temporary file.</summary>
	public static string Extension(string? mimeType) => mimeType switch
	{
		"video/webm" => ".webm",
		"audio/mpeg" => ".mp3",
		"audio/mp4" => ".m4a",
		"audio/wav" or "audio/x-wav" => ".wav",
		"video/quicktime" => ".mov",
		_ => ".mp4",
	};
}

/// <summary>Keeps the display on while something plays (SetThreadExecutionState, per thread: the UI thread).</summary>
static partial class WindowsPower
{
	const uint ES_CONTINUOUS = 0x80000000;
	const uint ES_SYSTEM_REQUIRED = 0x00000001;
	const uint ES_DISPLAY_REQUIRED = 0x00000002;

	static int s_holders;

	public static void Hold(bool on)
	{
		s_holders = Math.Max(0, s_holders + (on ? 1 : -1));
		if (OperatingSystem.IsWindows())
			SetThreadExecutionState(s_holders > 0 ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED : ES_CONTINUOUS);
	}

	[System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
	private static partial uint SetThreadExecutionState(uint flags);
}
