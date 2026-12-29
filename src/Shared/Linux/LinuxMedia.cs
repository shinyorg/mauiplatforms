using System.Diagnostics;
using static Microsoft.Maui.Platform.LinuxHost.GObjectNative;
using static Microsoft.Maui.Platform.LinuxHost.GstNative;

namespace Microsoft.Maui.Platform.LinuxHost;

// The backend's media types are named per backend (SkiaMediaEvent, ImpellerMediaEvent ...): each host maps the aliases
// used here (MediaPlayerI, MediaEventT, FrameImageT ...) to its own in a global using file, and supplies the two
// partial methods that make a drawable image and a JPEG from RGBA pixels.

/// <summary>
/// The Linux hosts' media engines, on GStreamer: players are a playbin whose video ends in an appsink delivering RGBA
/// frames, drawn as images inside the scene (so drawn content sits on top of them); cameras are the devices GStreamer's
/// device monitor finds (V4L2, PipeWire) through the same appsink. GStreamer is loaded when the first player or camera
/// starts: without it a player reports an error and there are no cameras.
/// </summary>
sealed class LinuxMediaPlatform : MediaPlatformI
{
	readonly LinuxCamera _camera = new();

	public MediaPlayerI CreatePlayer() => new LinuxMediaPlayer();

	public CameraI? Camera => _camera;
}

/// <summary>
/// The newest frame an appsink holds, polled from the GLib main loop: samples are pulled without blocking (the sink keeps
/// only the latest, dropping older ones), copied into packed RGBA and handed to a <see cref="LinuxVideoSource"/>.
/// </summary>
static unsafe class LinuxAppSink
{
	/// <summary>The sink's newest sample (or, paused, its preroll) when it's a new one, as packed RGBA.</summary>
	public static bool TryPull(nint sink, bool preroll, ref nint lastBuffer, out byte[] rgba, out int width, out int height)
	{
		rgba = [];
		width = 0;
		height = 0;
		var sample = preroll ? AppSinkTryPullPreroll(sink, 0) : AppSinkTryPullSample(sink, 0);
		if (sample == 0)
			return false;
		try
		{
			var buffer = SampleGetBuffer(sample);
			var caps = SampleGetCaps(sample);
			if (buffer == 0 || caps == 0 || buffer == lastBuffer)
				return false;
			var structure = CapsGetStructure(caps, 0);
			int w = 0, h = 0;
			if (StructureGetInt(structure, "width", &w) == 0 || StructureGetInt(structure, "height", &h) == 0 || w <= 0 || h <= 0)
				return false;
			GstMapInfo map = default;
			if (BufferMap(buffer, &map, MapRead) == 0)
				return false;
			try
			{
				var packed = w * 4;
				var stride = (int)((long)map.Size / h);
				if (stride < packed)
					return false;
				var pixels = new byte[packed * h];
				var source = new ReadOnlySpan<byte>(map.Data, (int)map.Size);
				if (stride == packed)
				{
					source[..pixels.Length].CopyTo(pixels);
				}
				else
				{
					for (var y = 0; y < h; y++)
						source.Slice(y * stride, packed).CopyTo(pixels.AsSpan(y * packed, packed));
				}
				rgba = pixels;
				width = w;
				height = h;
				lastBuffer = buffer;
				return true;
			}
			finally
			{
				BufferUnmap(buffer, &map);
			}
		}
		finally
		{
			MiniObjectUnref(sample);
		}
	}

	/// <summary>A GError's text for a pipeline that wouldn't build.</summary>
	public static string ErrorText(GError* error, string fallback) => TakeError(error) ?? fallback;
}

/// <summary>
/// A player's or camera's picture: the newest RGBA frame, made into an image for the scene only when a node draws it
/// (CPU pixels, uploaded by the renderer). Always readable: the frames are ours.
/// </summary>
sealed partial class LinuxVideoSource : VideoFrameSourceI, IDisposable
{
	byte[]? _pixels;
	int _width;
	int _height;
	int _version;
	int _imageVersion = -1;
	FrameImageT? _image;

	public event EventHandler? FrameAvailable;

	public event EventHandler? ReadableChanged
	{
		add { }
		remove { }
	}

	public FrameSizeT FrameSize => new(_width, _height);

	public int Rotation => 0;

	/// <summary>Desktop webcams show mirrored (as a mirror would); videos don't.</summary>
	public bool IsMirrored { get; init; }

	public bool IsReadable => true;

	/// <summary>The newest frame's pixels (RGBA, packed), or null before the first.</summary>
	internal (byte[] Pixels, int Width, int Height)? Latest => _pixels is { } pixels ? (pixels, _width, _height) : null;

	/// <summary>A new frame; true when its size changed.</summary>
	internal bool SetFrame(byte[] rgba, int width, int height)
	{
		var resized = width != _width || height != _height;
		_pixels = rgba;
		_width = width;
		_height = height;
		_version++;
		FrameAvailable?.Invoke(this, EventArgs.Empty);
		return resized;
	}

	internal void Reset()
	{
		_pixels = null;
		_width = 0;
		_height = 0;
		DropImage();
	}

	public FrameImageT? AcquireFrame(GpuFrameI? gpu, FrameSizeT targetPixels)
	{
		if (_pixels is not { } pixels)
			return null;
		if (_imageVersion != _version || _image is null)
		{
			// The previous frame's image was drawn (and submitted) with that frame: done with it.
			_image?.Dispose();
			_image = CreateImage(pixels, _width, _height);
			_imageVersion = _version;
		}
		return _image;
	}

	/// <summary>An image of opaque RGBA pixels the scene can draw (each host makes its own kind).</summary>
	private static partial FrameImageT? CreateImage(byte[] rgba, int width, int height);

	public NativeViewI? CreateOverlay() => null;

	void DropImage()
	{
		_image?.Dispose();
		_image = null;
		_imageVersion = -1;
	}

	public void Dispose() => DropImage();
}

/// <summary>
/// A GStreamer playbin as a media player. Created and driven on the UI thread; the pipeline's bus and its video sink are
/// polled from the GLib main loop, so every event arrives there too.
/// </summary>
sealed unsafe class LinuxMediaPlayer : MediaPlayerI
{
	const string VideoSinkDescription = "videoconvert ! videoscale ! video/x-raw,format=RGBA,pixel-aspect-ratio=1/1 ! appsink name=sink";

	readonly LinuxVideoSource _video = new();
	nint _playbin;
	nint _sink;
	nint _bus;
	nint _lastBuffer;
	uint _timer;
	string? _tempFile;
	bool _opened;
	bool _playWhenOpened;
	bool _playing;
	bool _buffering;
	bool _loop;
	bool _muted;
	bool _keepScreenOn;
	uint _inhibit;
	double _volume = 1;
	double _rate = 1;
	double _buffered;
	bool _disposed;

	public VideoFrameSourceI Video => _video;

	public MediaFeaturesT Features => MediaFeaturesT.Volume | MediaFeaturesT.PlaybackRate | MediaFeaturesT.BufferProgress;

	public event EventHandler<MediaEventT>? Event;

	public void Open(MediaSourceT? source)
	{
		Close();
		if (source is null || _disposed)
			return;
		if (!EnsureInitialized())
		{
			Raise(new MediaEventT(MediaEventKindT.Error, Text: "GStreamer isn't installed (gstreamer1.0 with its base and good plug-ins): media can't play."));
			return;
		}
		string uri;
		try
		{
			uri = SourceUri(source);
		}
		catch (Exception ex)
		{
			Raise(new MediaEventT(MediaEventKindT.Error, Text: $"Could not open the media: {ex.Message}"));
			return;
		}
		var playbin = ElementFactoryMake("playbin", null);
		if (playbin == 0)
		{
			Raise(new MediaEventT(MediaEventKindT.Error, Text: "GStreamer has no playbin (install its base plug-ins)."));
			return;
		}
		_playbin = ObjectRefSink(playbin);
		GError* error = null;
		var videoBin = ParseBinFromDescription(VideoSinkDescription, 1, &error);
		if (videoBin == 0)
		{
			var message = LinuxAppSink.ErrorText(error, "the video sink wouldn't build");
			Close();
			Raise(new MediaEventT(MediaEventKindT.Error, Text: $"GStreamer: {message}"));
			return;
		}
		videoBin = ObjectRefSink(videoBin);
		_sink = BinGetByName(videoBin, "sink");
		AppSinkSetMaxBuffers(_sink, 1);
		AppSinkSetDrop(_sink, 1);
		SetObject(_playbin, "video-sink", ElementGetType(), videoBin);
		ObjectUnref(videoBin);
		SetString(_playbin, "uri", uri);
		ApplyVolume();
		_bus = ElementGetBus(_playbin);
		_buffered = source.Kind is MediaSourceKindT.Url && !uri.StartsWith("file:", StringComparison.Ordinal) ? 0 : 1;
		// Paused first: the pipeline prerolls (reads the duration, decodes the first frame for the poster).
		if (ElementSetState(_playbin, StatePaused) == StateChangeFailure)
		{
			Close();
			Raise(new MediaEventT(MediaEventKindT.Error, Text: $"GStreamer couldn't open {uri}."));
			return;
		}
		_timer = GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 15, Tick);
	}

	string SourceUri(MediaSourceT source)
	{
		switch (source.Kind)
		{
			case MediaSourceKindT.Url:
				var url = source.Path ?? throw new ArgumentException("The source has no URL.");
				if (Uri.TryCreate(url, UriKind.Absolute, out var absolute))
					return absolute.IsFile ? FileUri(absolute.LocalPath) : url;
				return FileUri(Path.Combine(AppContext.BaseDirectory, url.TrimStart('/')));
			case MediaSourceKindT.File:
				return FileUri(source.Path ?? throw new ArgumentException("The source has no path."));
			case MediaSourceKindT.AppPackage:
				return FileUri(Path.Combine(AppContext.BaseDirectory, (source.Path ?? throw new ArgumentException("The source has no path.")).TrimStart('/')));
			default:
				_tempFile = Path.Combine(Path.GetTempPath(), $"maui-media-{Guid.NewGuid():N}{Extension(source.MimeType)}");
				File.WriteAllBytes(_tempFile, source.Bytes ?? []);
				return FileUri(_tempFile);
		}
	}

	static string FileUri(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;

	static string Extension(string? mimeType) => mimeType switch
	{
		"video/webm" => ".webm",
		"audio/mpeg" => ".mp3",
		"audio/mp4" => ".m4a",
		"audio/ogg" => ".ogg",
		_ => ".mp4",
	};

	void Close()
	{
		_opened = false;
		_playWhenOpened = false;
		_buffering = false;
		_buffered = 0;
		_lastBuffer = 0;
		SetPlaying(false);
		if (_timer != 0)
		{
			GLib.Functions.SourceRemove(_timer);
			_timer = 0;
		}
		if (_playbin != 0)
			ElementSetState(_playbin, StateNull);
		if (_bus != 0)
		{
			ObjectUnref(_bus);
			_bus = 0;
		}
		if (_sink != 0)
		{
			ObjectUnref(_sink);
			_sink = 0;
		}
		if (_playbin != 0)
		{
			ObjectUnref(_playbin);
			_playbin = 0;
		}
		if (_tempFile is { } file)
		{
			_tempFile = null;
			try
			{
				File.Delete(file);
			}
			catch (IOException)
			{
			}
		}
		_video.Reset();
	}

	// ── The main-loop poll ───────────────────────────────────────────────────

	bool Tick()
	{
		if (_playbin == 0 || _disposed)
			return false;
		try
		{
			DrainBus();
			// Drain may have closed the player (an error).
			if (_sink != 0 && LinuxAppSink.TryPull(_sink, preroll: !_playing, ref _lastBuffer, out var rgba, out var width, out var height))
			{
				if (_video.SetFrame(rgba, width, height))
					Raise(new MediaEventT(MediaEventKindT.Size));
			}
		}
		catch (Exception ex)
		{
			DiagnosticsT.ReportUnhandled("media player", ex);
		}
		return _playbin != 0;
	}

	void DrainBus()
	{
		var message = _bus == 0 ? 0 : BusPop(_bus);
		while (message != 0)
		{
			try
			{
				OnMessage(message);
			}
			finally
			{
				MiniObjectUnref(message);
			}
			message = _bus == 0 ? 0 : BusPop(_bus);
		}
	}

	void OnMessage(nint message)
	{
		var type = MessageType(message);
		if (type == MessageError)
		{
			GError* error = null;
			byte* debug = null;
			MessageParseError(message, &error, &debug);
			TakeUtf8(debug);
			var text = TakeError(error) ?? "GStreamer failed to play the media.";
			SetPlaying(false);
			Raise(new MediaEventT(MediaEventKindT.Error, Text: text));
		}
		else if (type == MessageEos)
		{
			OnEnded();
		}
		else if (type == MessageAsyncDone && MessageSource(message) == _playbin)
		{
			OnPrerolled();
		}
		else if (type == MessageDurationChanged)
		{
			Raise(new MediaEventT(MediaEventKindT.Duration, Duration.TotalSeconds));
		}
		else if (type == MessageBuffering)
		{
			int percent = 0;
			MessageParseBuffering(message, &percent);
			OnBuffering(percent);
		}
	}

	void OnPrerolled()
	{
		if (_opened)
			return;
		_opened = true;
		Raise(new MediaEventT(MediaEventKindT.Opened, Duration.TotalSeconds));
		Raise(new MediaEventT(MediaEventKindT.Duration, Duration.TotalSeconds));
		if (_buffered >= 1)
			Raise(new MediaEventT(MediaEventKindT.Progress, 1));
		if (_playWhenOpened)
		{
			Play();
			return;
		}
		Raise(new MediaEventT(MediaEventKindT.Paused));
	}

	void OnEnded()
	{
		if (_loop)
		{
			ElementSeek(_playbin, _rate, FormatTime, SeekFlagFlush | SeekFlagAccurate, SeekTypeSet, 0, SeekTypeNone, -1);
			return;
		}
		ElementSetState(_playbin, StatePaused);
		SetPlaying(false);
		Raise(new MediaEventT(MediaEventKindT.Ended));
	}

	/// <summary>Network streams: pause while the buffer refills (GStreamer's buffering protocol), resume at 100%.</summary>
	void OnBuffering(int percent)
	{
		var buffered = Math.Clamp(percent / 100.0, 0, 1);
		if (Math.Abs(buffered - _buffered) >= 0.01)
		{
			_buffered = buffered;
			Raise(new MediaEventT(MediaEventKindT.Progress, buffered));
		}
		if (!_playing)
			return;
		if (percent < 100 && !_buffering)
		{
			_buffering = true;
			ElementSetState(_playbin, StatePaused);
			Raise(new MediaEventT(MediaEventKindT.Buffering));
		}
		else if (percent >= 100 && _buffering)
		{
			_buffering = false;
			ElementSetState(_playbin, StatePlaying);
			Raise(new MediaEventT(MediaEventKindT.Playing));
		}
	}

	void Raise(MediaEventT e) => Event?.Invoke(this, e);

	// ── Transport ────────────────────────────────────────────────────────────

	public void Play()
	{
		if (_playbin == 0)
			return;
		if (!_opened)
		{
			_playWhenOpened = true;
			return;
		}
		if (ElementSetState(_playbin, StatePlaying) == StateChangeFailure)
		{
			Raise(new MediaEventT(MediaEventKindT.Error, Text: "GStreamer couldn't start playing."));
			return;
		}
		SetPlaying(true);
		if (Math.Abs(_rate - 1) > 0.001)
			ApplyRate();
		Raise(new MediaEventT(MediaEventKindT.Playing));
	}

	public void Pause()
	{
		_playWhenOpened = false;
		if (_playbin == 0 || !_opened)
			return;
		ElementSetState(_playbin, StatePaused);
		SetPlaying(false);
		// Paused, the sink holds the frame it stopped on as its preroll.
		_lastBuffer = 0;
		Raise(new MediaEventT(MediaEventKindT.Paused));
	}

	public void Stop()
	{
		Pause();
		Seek(TimeSpan.Zero);
	}

	public void Seek(TimeSpan position)
	{
		if (_playbin == 0 || !_opened)
			return;
		var ns = (long)Math.Max(0, position.TotalMilliseconds) * 1_000_000;
		ElementSeek(_playbin, _rate, FormatTime, SeekFlagFlush | SeekFlagAccurate, SeekTypeSet, ns, SeekTypeNone, -1);
		_lastBuffer = 0;
	}

	void ApplyRate()
	{
		long position = 0;
		if (ElementQueryPosition(_playbin, FormatTime, &position) == 0)
			position = 0;
		ElementSeek(_playbin, _rate, FormatTime, SeekFlagFlush | SeekFlagAccurate, SeekTypeSet, position, SeekTypeNone, -1);
	}

	public double Volume
	{
		set
		{
			_volume = Math.Clamp(value, 0, 1);
			ApplyVolume();
		}
	}

	public bool Muted
	{
		set
		{
			_muted = value;
			ApplyVolume();
		}
	}

	void ApplyVolume()
	{
		if (_playbin == 0)
			return;
		SetDouble(_playbin, "volume", _volume);
		SetBool(_playbin, "mute", _muted);
	}

	public double Rate
	{
		set
		{
			_rate = Math.Clamp(value, 0.25, 4);
			if (_playbin != 0 && _opened && _playing)
				ApplyRate();
		}
	}

	public bool Loop
	{
		set => _loop = value;
	}

	public bool KeepScreenOn
	{
		set
		{
			_keepScreenOn = value;
			UpdateScreenOn();
		}
	}

	void SetPlaying(bool playing)
	{
		if (_playing == playing)
			return;
		_playing = playing;
		UpdateScreenOn();
	}

	/// <summary>The session stays awake (gtk_application_inhibit, idle) while a player that asked for it plays.</summary>
	void UpdateScreenOn()
	{
		var app = Gio.Application.GetDefault() as Gtk.Application;
		var wanted = _keepScreenOn && _playing;
		if (wanted && _inhibit == 0 && app is not null)
			_inhibit = app.Inhibit(null, Gtk.ApplicationInhibitFlags.Idle, "Playing media");
		else if (!wanted && _inhibit != 0)
		{
			app?.Uninhibit(_inhibit);
			_inhibit = 0;
		}
	}

	public TimeSpan Position
	{
		get
		{
			long position = 0;
			return _playbin != 0 && _opened && ElementQueryPosition(_playbin, FormatTime, &position) != 0 && position > 0
				? TimeSpan.FromTicks(position / 100)
				: TimeSpan.Zero;
		}
	}

	public TimeSpan Duration
	{
		get
		{
			long duration = 0;
			return _playbin != 0 && ElementQueryDuration(_playbin, FormatTime, &duration) != 0 && duration > 0
				? TimeSpan.FromTicks(duration / 100)
				: TimeSpan.Zero;
		}
	}

	public double Buffered => _buffered;

	public FrameSizeT VideoSize => _video.FrameSize;

	// Now-playing (MPRIS) and picture-in-picture: not on Linux yet (the features don't claim them).
	public void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl)
	{
	}

	public Task<bool> EnterPictureInPictureAsync() => Task.FromResult(false);

	public Task ExitPictureInPictureAsync() => Task.CompletedTask;

	public void Dispose()
	{
		if (_disposed)
			return;
		Close();
		_disposed = true;
		_video.Dispose();
	}
}

/// <summary>
/// The cameras GStreamer's device monitor finds (Video/Source: V4L2 webcams, PipeWire camera nodes). Linux asks no
/// permission of its own for a webcam (access is the device node's), so the request succeeds when GStreamer runs.
/// <c>MAUI_LINUX_TEST_CAMERA=1</c> adds a test-pattern camera (videotestsrc), for machines without one.
/// </summary>
sealed unsafe class LinuxCamera : CameraI
{
	internal const string TestCameraId = "maui-test-pattern";

	static bool TestCamera => Environment.GetEnvironmentVariable("MAUI_LINUX_TEST_CAMERA") is "1" or "true";

	public Task<bool> RequestPermissionAsync(bool microphone) => Task.FromResult(EnsureInitialized());

	public Task<IReadOnlyList<CameraDeviceT>> GetDevicesAsync()
	{
		var devices = new List<CameraDeviceT>();
		if (EnsureInitialized())
		{
			foreach (var (id, name, device) in Enumerate())
			{
				devices.Add(new CameraDeviceT(id, name, CameraFacingT.Unknown, devices.Count == 0));
				ObjectUnref(device);
			}
			if (TestCamera)
				devices.Add(new CameraDeviceT(TestCameraId, "Test pattern", CameraFacingT.Unknown, devices.Count == 0));
		}
		return Task.FromResult<IReadOnlyList<CameraDeviceT>>(devices);
	}

	public Task<CameraSessionI> OpenAsync(CameraRequestT request, CancellationToken cancellationToken = default)
	{
		if (!EnsureInitialized())
			throw new NotSupportedException("GStreamer isn't installed (gstreamer1.0 with its base and good plug-ins): there are no cameras.");
		cancellationToken.ThrowIfCancellationRequested();
		var found = Enumerate();
		var match = found.FirstOrDefault(d => d.Id == request.DeviceId);
		if (match.Device == 0 && request.DeviceId != TestCameraId)
			match = found.FirstOrDefault();
		foreach (var other in found.Where(d => d.Device != match.Device))
			ObjectUnref(other.Device);
		Func<nint> createSource;
		if (match.Device != 0)
		{
			var device = match.Device;
			createSource = () => DeviceCreateElement(device, null);
			var session = new LinuxCameraSession(createSource, () => ObjectUnref(device));
			session.Start();
			return Task.FromResult<CameraSessionI>(session);
		}
		if (!TestCamera)
			throw new InvalidOperationException("No camera was found (GStreamer's device monitor lists no Video/Source).");
		createSource = static () =>
		{
			var test = ElementFactoryMake("videotestsrc", null);
			if (test != 0)
				SetBool(test, "is-live", true);
			return test;
		};
		var testSession = new LinuxCameraSession(createSource, null);
		testSession.Start();
		return Task.FromResult<CameraSessionI>(testSession);
	}

	/// <summary>The video sources the device monitor lists now: an id, a name, and the device (a reference the caller owns).</summary>
	static List<(string Id, string Name, nint Device)> Enumerate()
	{
		var result = new List<(string, string, nint)>();
		var monitor = DeviceMonitorNew();
		if (monitor == 0)
			return result;
		DeviceMonitorAddFilter(monitor, "Video/Source", 0);
		var list = DeviceMonitorGetDevices(monitor);
		var index = 0;
		for (var node = list; node is not null; node = node->Next)
		{
			var device = node->Data;
			var name = TakeUtf8(DeviceGetDisplayName(device)) ?? $"Camera {index + 1}";
			result.Add((DeviceId(device, name, index), name, device));
			index++;
		}
		ListFree(list);
		ObjectUnref(monitor);
		return result;
	}

	/// <summary>The device node (V4L2) or PipeWire object path when GStreamer gives one; else the name and position.</summary>
	static string DeviceId(nint device, string name, int index)
	{
		var properties = DeviceGetProperties(device);
		if (properties == 0)
			return $"{name}#{index}";
		try
		{
			var path = Utf8(StructureGetString(properties, "api.v4l2.path"))
				?? Utf8(StructureGetString(properties, "device.path"))
				?? Utf8(StructureGetString(properties, "object.path"));
			return path ?? $"{name}#{index}";
		}
		finally
		{
			StructureFree(properties);
		}
	}
}

/// <summary>
/// An open camera: <c>source ! tee</c>, one branch converting to RGBA for an appsink (the preview, stills and analyzer
/// frames), and while recording another encoding VP8 (with Opus audio when asked) into WebM (gst-plugins-good). The
/// pipeline is rebuilt to start and end a recording.
/// </summary>
sealed partial class LinuxCameraSession : CameraSessionI
{
	const string PreviewBranch = "queue leaky=downstream max-size-buffers=2 ! tee name=t ! queue leaky=downstream max-size-buffers=2 ! videoconvert ! video/x-raw,format=RGBA ! appsink name=sink";

	readonly Func<nint> _createSource;
	readonly Action? _release;
	readonly LinuxVideoSource _video = new() { IsMirrored = true };
	readonly Stopwatch _clock = Stopwatch.StartNew();
	nint _pipeline;
	nint _sink;
	nint _bus;
	nint _lastBuffer;
	uint _timer;
	int _lumaMaxSide;
	string? _recordingFile;
	string _recordingMime = "video/webm";
	Stopwatch? _recordingClock;
	TaskCompletionSource? _recordingEnded;
	TaskCompletionSource? _nextFrame;
	bool _disposed;

	internal LinuxCameraSession(Func<nint> createSource, Action? release)
	{
		_createSource = createSource;
		_release = release;
	}

	public VideoFrameSourceI Video => _video;

	public CameraFacingT Facing => CameraFacingT.Unknown;

	// Desktop webcams: no zoom or torch that GStreamer exposes generally.
	public CameraControlsT Controls { get; } = new(1, 1, false);

	public event EventHandler<LumaFrameT>? LuminanceReady;

	public event EventHandler<string>? Failed;

	internal void Start() => Build(null, false);

	unsafe void Build(string? recordTo, bool audio)
	{
		Teardown();
		var description = PreviewBranch;
		if (recordTo is not null)
		{
			description += $" t. ! queue ! videoconvert ! vp8enc deadline=1 ! webmmux name=mux ! filesink location=\"{recordTo}\"";
			if (audio)
				description += " autoaudiosrc ! queue ! audioconvert ! audioresample ! opusenc ! mux.";
		}
		var source = _createSource();
		if (source == 0)
			throw new InvalidOperationException("The camera's GStreamer source couldn't be made.");
		GError* error = null;
		var bin = ParseBinFromDescription(description, 1, &error);
		if (bin == 0)
		{
			ObjectUnref(ObjectRefSink(source));
			throw new InvalidOperationException($"GStreamer: {LinuxAppSink.ErrorText(error, "the camera pipeline wouldn't build")}");
		}
		_pipeline = ObjectRefSink(PipelineNew(null));
		BinAdd(_pipeline, source);
		BinAdd(_pipeline, bin);
		if (ElementLink(source, bin) == 0)
		{
			Teardown();
			throw new InvalidOperationException("The camera's output couldn't be linked to the preview.");
		}
		_sink = BinGetByName(bin, "sink");
		AppSinkSetMaxBuffers(_sink, 1);
		AppSinkSetDrop(_sink, 1);
		_bus = ElementGetBus(_pipeline);
		if (ElementSetState(_pipeline, StatePlaying) == StateChangeFailure)
		{
			Teardown();
			throw new InvalidOperationException("The camera wouldn't start (is another app using it?).");
		}
		_timer = GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 15, Tick);
	}

	void Teardown()
	{
		if (_timer != 0)
		{
			GLib.Functions.SourceRemove(_timer);
			_timer = 0;
		}
		if (_pipeline != 0)
			ElementSetState(_pipeline, StateNull);
		if (_bus != 0)
		{
			ObjectUnref(_bus);
			_bus = 0;
		}
		if (_sink != 0)
		{
			ObjectUnref(_sink);
			_sink = 0;
		}
		if (_pipeline != 0)
		{
			ObjectUnref(_pipeline);
			_pipeline = 0;
		}
		_lastBuffer = 0;
	}

	bool Tick()
	{
		if (_pipeline == 0 || _disposed)
			return false;
		try
		{
			DrainBus();
			if (_sink != 0 && LinuxAppSink.TryPull(_sink, preroll: false, ref _lastBuffer, out var rgba, out var width, out var height))
				OnFrame(rgba, width, height);
		}
		catch (Exception ex)
		{
			DiagnosticsT.ReportUnhandled("camera", ex);
		}
		return _pipeline != 0;
	}

	unsafe void DrainBus()
	{
		var message = _bus == 0 ? 0 : BusPop(_bus);
		while (message != 0)
		{
			try
			{
				var type = MessageType(message);
				if (type == MessageError)
				{
					GError* error = null;
					byte* debug = null;
					MessageParseError(message, &error, &debug);
					TakeUtf8(debug);
					var text = TakeError(error) ?? "The camera stopped.";
					if (_recordingEnded is { } ended)
						ended.TrySetException(new InvalidOperationException(text));
					else
						Failed?.Invoke(this, text);
				}
				else if (type == MessageEos)
				{
					_recordingEnded?.TrySetResult();
				}
			}
			finally
			{
				MiniObjectUnref(message);
			}
			message = _bus == 0 ? 0 : BusPop(_bus);
		}
	}

	void OnFrame(byte[] rgba, int width, int height)
	{
		_video.SetFrame(rgba, width, height);
		_nextFrame?.TrySetResult();
		_nextFrame = null;
		var maxSide = _lumaMaxSide;
		if (maxSide <= 0)
			return;
		_lumaMaxSide = 0;
		var step = CameraFramesT.Step(width, height, maxSide);
		var luma = CameraFramesT.LuminanceFromColor(rgba, width, height, width * 4, false, step, out var lumaWidth, out var lumaHeight);
		LuminanceReady?.Invoke(this, new LumaFrameT(luma, lumaWidth, lumaHeight, 0, _video.IsMirrored, _clock.Elapsed));
	}

	public Task SetZoomAsync(double zoom) => Task.CompletedTask;

	public Task SetTorchAsync(bool on) => Task.CompletedTask;

	public async Task<PhotoT> CapturePhotoAsync(double jpegQuality)
	{
		if (_video.Latest is null)
		{
			var next = _nextFrame ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			await next.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}
		var (pixels, width, height) = _video.Latest ?? throw new InvalidOperationException("The camera has no frame yet.");
		var quality = (int)Math.Round(Math.Clamp(jpegQuality, 0.05, 1) * 100);
		var jpeg = EncodeJpeg(pixels, width, height, quality) ?? throw new InvalidOperationException("The still couldn't be encoded as JPEG.");
		return new PhotoT(jpeg, width, height);
	}

	/// <summary>RGBA pixels as a JPEG (each host encodes with its own codec).</summary>
	private static partial byte[]? EncodeJpeg(byte[] rgba, int width, int height, int quality);

	public Task StartRecordingAsync(bool audio)
	{
		if (_recordingFile is not null)
			throw new InvalidOperationException("The camera is already recording.");
		if (!HasFactory("vp8enc") || !HasFactory("webmmux") || (audio && !HasFactory("opusenc")))
			throw new NotSupportedException("Recording needs GStreamer's vp8enc and webmmux (gst-plugins-good), and opusenc for audio.");
		var file = Path.Combine(Path.GetTempPath(), $"maui-recording-{Guid.NewGuid():N}.webm");
		Build(file, audio);
		_recordingFile = file;
		_recordingMime = "video/webm";
		_recordingClock = Stopwatch.StartNew();
		return Task.CompletedTask;
	}

	public async Task<RecordingT> StopRecordingAsync()
	{
		if (_recordingFile is not { } file || _pipeline == 0)
			throw new InvalidOperationException("The camera isn't recording.");
		var duration = _recordingClock?.Elapsed ?? TimeSpan.Zero;
		var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		_recordingEnded = ended;
		// The muxer finishes the file when the end of stream reaches it.
		ElementSendEvent(_pipeline, EventNewEos());
		try
		{
			await ended.Task.WaitAsync(TimeSpan.FromSeconds(10));
		}
		finally
		{
			_recordingEnded = null;
			_recordingFile = null;
			_recordingClock = null;
		}
		Teardown();
		byte[] data;
		try
		{
			data = await File.ReadAllBytesAsync(file);
		}
		finally
		{
			TryDelete(file);
		}
		if (!_disposed)
			Build(null, false);
		return new RecordingT(data, _recordingMime, duration);
	}

	static void TryDelete(string file)
	{
		try
		{
			File.Delete(file);
		}
		catch (IOException)
		{
		}
	}

	public bool RequestLuminance(int maxSide)
	{
		_lumaMaxSide = Math.Max(16, maxSide);
		return true;
	}

	public ValueTask DisposeAsync()
	{
		if (_disposed)
			return ValueTask.CompletedTask;
		_disposed = true;
		Teardown();
		if (_recordingFile is { } file)
		{
			_recordingFile = null;
			TryDelete(file);
		}
		_video.Dispose();
		_release?.Invoke();
		return ValueTask.CompletedTask;
	}
}
