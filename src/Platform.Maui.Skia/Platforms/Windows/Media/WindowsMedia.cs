using Microsoft.Maui.Platform.Skia.Media;
using Microsoft.Maui.Platform.Win32;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Windows.Media;

/// <summary>
/// The Windows host's media engines, on Media Foundation (no extra libraries): players on the media engine
/// (<see cref="WindowsMediaEngine"/>, GPU-decoded and read back as BGRA frames drawn inside the scene) and webcams
/// through a source reader (<see cref="WindowsCameraCapture"/>).
/// </summary>
public sealed class WindowsMediaPlatform : ISkiaMediaPlatform
{
	readonly WindowsCamera _camera = new();

	public ISkiaMediaPlayer CreatePlayer() => new WindowsMediaPlayer();

	public ISkiaCamera? Camera => _camera;
}

/// <summary>Frames from the media engine or a camera, as CPU images (the renderer uploads them when it draws).</summary>
sealed class WindowsVideoSource : ISkiaVideoFrameSource, IDisposable
{
	readonly Action<WindowsVideoFrame>? _recycle;
	WindowsVideoFrame? _frame;
	SKImage? _image;
	long _version;
	long _imageVersion = -1;
	SKSizeI _size;

	public WindowsVideoSource(Action<WindowsVideoFrame>? recycle) => _recycle = recycle;

	public event EventHandler? FrameAvailable;

	// Always readable (Media Foundation hands over the pixels of everything it plays), so this never fires.
	public event EventHandler? ReadableChanged
	{
		add { }
		remove { }
	}

	public SKSizeI FrameSize => _size;

	public int Rotation => 0;

	public bool IsMirrored { get; init; }

	public bool IsReadable => true;

	/// <summary>The newest frame (UI thread); the one it replaces goes back to the engine.</summary>
	public void SetFrame(WindowsVideoFrame frame)
	{
		var previous = _frame;
		_frame = frame;
		_version++;
		_size = new SKSizeI(frame.Width, frame.Height);
		if (previous is not null && !ReferenceEquals(previous.Pixels, frame.Pixels))
			_recycle?.Invoke(previous);
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Forgets the frame (a new source is opening).</summary>
	public void Clear()
	{
		_frame = null;
		_version++;
		_size = SKSizeI.Empty;
		_image?.Dispose();
		_image = null;
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	public SKImage? AcquireFrame(ISkiaGpuFrame? gpu, SKSizeI targetPixels)
	{
		if (_frame is not { } frame)
			return null;
		if (_image is not null && _imageVersion == _version)
			return _image;
		_image?.Dispose();
		var info = new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
		_image = SKImage.FromPixelCopy(info, frame.Pixels, frame.Width * 4);
		_imageVersion = _version;
		return _image;
	}

	public ISkiaNativeView? CreateOverlay() => null;

	public void Dispose()
	{
		_image?.Dispose();
		_image = null;
		_frame = null;
	}
}

/// <summary>
/// A Media Foundation media engine as an <see cref="ISkiaMediaPlayer"/>. Created and driven on the UI thread, where its
/// events and frames arrive too.
/// </summary>
public sealed class WindowsMediaPlayer : ISkiaMediaPlayer
{
	readonly WindowsMediaEngine? _engine;
	readonly WindowsVideoSource _video;
	string? _tempFile;
	bool _loop;
	bool _playing;
	bool _keepScreenOn;
	bool _holdingScreen;
	double _buffered;
	bool _disposed;

	public WindowsMediaPlayer()
	{
		_engine = WindowsMediaEngine.TryCreate(WindowsPlatform.Post);
		_video = new WindowsVideoSource(frame => _engine?.Recycle(frame));
		if (_engine is null)
			return;
		_engine.FrameReady += _video.SetFrame;
		_engine.Event += OnEngineEvent;
	}

	public ISkiaVideoFrameSource Video => _video;

	public SkiaMediaFeatures Features => SkiaMediaFeatures.Volume | SkiaMediaFeatures.PlaybackRate | SkiaMediaFeatures.BufferProgress;

	public event EventHandler<SkiaMediaEvent>? Event;

	public void Open(SkiaMediaSource? source)
	{
		Close();
		if (source is null || _disposed)
			return;
		if (_engine is null)
		{
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Error, Text: "Media Foundation isn't available (Windows N needs the Media Feature Pack)."));
			return;
		}
		string? url;
		try
		{
			url = Url(source);
		}
		catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
		{
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Error, Text: $"Could not open the media: {ex.Message}"));
			return;
		}
		if (url is null)
		{
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Error, Text: $"The app has no file '{source.Path}'."));
			return;
		}
		_engine.Loop = _loop;
		_engine.Open(url);
	}

	string? Url(SkiaMediaSource source)
	{
		switch (source.Kind)
		{
			case SkiaMediaSourceKind.Url:
				var url = source.Path ?? throw new ArgumentException("The source has no URL.");
				if (Uri.TryCreate(url, UriKind.Absolute, out var absolute))
					return absolute.IsFile ? WindowsMediaSources.FileUrl(absolute.LocalPath) : url;
				return WindowsMediaSources.AppFileUrl(url) ?? url;
			case SkiaMediaSourceKind.File:
				return WindowsMediaSources.FileUrl(source.Path ?? throw new ArgumentException("The source has no path."));
			case SkiaMediaSourceKind.AppPackage:
				return WindowsMediaSources.AppFileUrl(source.Path ?? throw new ArgumentException("The source has no path."));
			default:
				_tempFile = Path.Combine(Path.GetTempPath(), $"maui-media-{Guid.NewGuid():N}{WindowsMediaSources.Extension(source.MimeType)}");
				File.WriteAllBytes(_tempFile, source.Bytes ?? []);
				return WindowsMediaSources.FileUrl(_tempFile);
		}
	}

	void Close()
	{
		_buffered = 0;
		SetPlaying(false);
		_engine?.Open(null);
		_video.Clear();
		if (_tempFile is { } file)
		{
			_tempFile = null;
			TryDelete(file);
		}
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
		catch (UnauthorizedAccessException)
		{
		}
	}

	void OnEngineEvent(WindowsMediaEventKind kind, string? text)
	{
		if (_disposed || _engine is not { } engine)
			return;
		switch (kind)
		{
			case WindowsMediaEventKind.Opened:
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Opened, engine.Duration.TotalSeconds));
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Duration, engine.Duration.TotalSeconds));
				break;
			case WindowsMediaEventKind.Duration:
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Duration, engine.Duration.TotalSeconds));
				break;
			case WindowsMediaEventKind.Size:
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Size));
				break;
			case WindowsMediaEventKind.Playing:
				SetPlaying(true);
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Playing));
				break;
			case WindowsMediaEventKind.Paused:
				SetPlaying(false);
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Paused));
				break;
			case WindowsMediaEventKind.Buffering:
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Buffering));
				break;
			case WindowsMediaEventKind.Ended when !_loop:
				SetPlaying(false);
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Ended));
				break;
			case WindowsMediaEventKind.Progress:
				UpdateBuffered(engine.Buffered);
				break;
			case WindowsMediaEventKind.Error:
				SetPlaying(false);
				Raise(new SkiaMediaEvent(SkiaMediaEventKind.Error, Text: text));
				break;
		}
	}

	void UpdateBuffered(double buffered)
	{
		if (Math.Abs(buffered - _buffered) < 0.001)
			return;
		_buffered = buffered;
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Progress, buffered));
	}

	void Raise(SkiaMediaEvent e) => Event?.Invoke(this, e);

	public void Play() => _engine?.Play();

	public void Pause() => _engine?.Pause();

	public void Stop()
	{
		Pause();
		Seek(TimeSpan.Zero);
	}

	public void Seek(TimeSpan position)
	{
		if (_engine is not null)
			_engine.Position = position < TimeSpan.Zero ? TimeSpan.Zero : position;
	}

	public double Volume
	{
		set
		{
			if (_engine is not null)
				_engine.Volume = value;
		}
	}

	public bool Muted
	{
		set
		{
			if (_engine is not null)
				_engine.Muted = value;
		}
	}

	public double Rate
	{
		set
		{
			if (_engine is not null)
				_engine.Rate = Math.Clamp(value, 0.25, 4);
		}
	}

	public bool Loop
	{
		set
		{
			_loop = value;
			if (_engine is not null)
				_engine.Loop = value;
		}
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
		_playing = playing;
		UpdateScreenOn();
	}

	void UpdateScreenOn()
	{
		var hold = _keepScreenOn && _playing && !_disposed;
		if (hold == _holdingScreen)
			return;
		_holdingScreen = hold;
		WindowsPower.Hold(hold);
	}

	public TimeSpan Position => _engine?.Position ?? TimeSpan.Zero;

	public TimeSpan Duration => _engine?.Duration ?? TimeSpan.Zero;

	public double Buffered => _buffered;

	public SKSizeI VideoSize
	{
		get
		{
			var (width, height) = _engine?.VideoSize ?? (0, 0);
			return new SKSizeI(width, height);
		}
	}

	// The system media transport controls and picture-in-picture need WinRT: not on the Win32 host (the features don't claim them).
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
		UpdateScreenOn();
		_engine?.Dispose();
		_video.Dispose();
	}
}

/// <summary>Webcams through Media Foundation.</summary>
sealed class WindowsCamera : ISkiaCamera
{
	// Desktop apps have no consent prompt: Settings > Privacy & security > Camera turns access on or off, and a camera
	// that's turned off fails to open (OpenAsync says so).
	public Task<bool> RequestPermissionAsync(bool microphone) => Task.FromResult(true);

	public Task<IReadOnlyList<SkiaCameraDevice>> GetDevicesAsync() => Task.Run(() =>
	{
		var devices = WindowsCameraCapture.Devices();
		IReadOnlyList<SkiaCameraDevice> result = devices.Select((d, i) => new SkiaCameraDevice(d.Id, d.Name, SkiaCameraFacing.Unknown, i == 0)).ToList();
		return result;
	});

	public async Task<ISkiaCameraSession> OpenAsync(SkiaCameraRequest request, CancellationToken cancellationToken = default)
	{
		var capture = await Task.Run(() => WindowsCameraCapture.Open(request.DeviceId), cancellationToken);
		if (cancellationToken.IsCancellationRequested)
		{
			capture.Dispose();
			cancellationToken.ThrowIfCancellationRequested();
		}
		return new WindowsCameraSession(capture);
	}
}

/// <summary>An open webcam: its preview (mirrored, as desktop cameras are shown), stills, recordings and analyzer frames.</summary>
sealed class WindowsCameraSession : ISkiaCameraSession
{
	readonly WindowsCameraCapture _capture;
	readonly WindowsVideoSource _video = new(null) { IsMirrored = true };
	readonly object _latestLock = new();
	byte[]? _latest;
	int _lumaMaxSide;
	string? _recordingPath;
	bool _disposed;

	public WindowsCameraSession(WindowsCameraCapture capture)
	{
		_capture = capture;
		capture.FrameCaptured += OnFrame;
		capture.Failed += message => WindowsPlatform.Post(() =>
		{
			if (!_disposed)
				Failed?.Invoke(this, message);
		});
	}

	public ISkiaVideoFrameSource Video => _video;

	public SkiaCameraFacing Facing => SkiaCameraFacing.Unknown;

	public SkiaCameraControls Controls { get; } = new(1, 1, false);

	public event EventHandler<SkiaLumaFrame>? LuminanceReady;

	public event EventHandler<string>? Failed;

	// The capture thread.
	void OnFrame(byte[] pixels, int width, int height, TimeSpan timestamp)
	{
		lock (_latestLock)
			_latest = pixels;
		var maxSide = Interlocked.Exchange(ref _lumaMaxSide, 0);
		if (maxSide > 0)
		{
			var step = SkiaCameraFrames.Step(width, height, maxSide);
			var luma = SkiaCameraFrames.LuminanceFromColor(pixels, width, height, width * 4, bgra: true, step, out var lumaWidth, out var lumaHeight);
			LuminanceReady?.Invoke(this, new SkiaLumaFrame(luma, lumaWidth, lumaHeight, 0, Mirrored: true, timestamp));
		}
		var frame = new WindowsVideoFrame(pixels, width, height);
		WindowsPlatform.Post(() =>
		{
			if (!_disposed)
				_video.SetFrame(frame);
		});
	}

	public Task SetZoomAsync(double zoom) => Task.CompletedTask;

	public Task SetTorchAsync(bool on) => Task.CompletedTask;

	public Task<SkiaPhoto> CapturePhotoAsync(double jpegQuality)
	{
		byte[]? latest;
		lock (_latestLock)
			latest = _latest;
		if (latest is null)
			throw new InvalidOperationException("The camera hasn't delivered a frame yet.");
		var info = new SKImageInfo(_capture.Width, _capture.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
		using var image = SKImage.FromPixelCopy(info, latest, _capture.Width * 4);
		using var data = image.Encode(SKEncodedImageFormat.Jpeg, (int)Math.Round(Math.Clamp(jpegQuality, 0, 1) * 100));
		return Task.FromResult(new SkiaPhoto(data.ToArray(), _capture.Width, _capture.Height));
	}

	public Task StartRecordingAsync(bool audio)
	{
		// Video only: the camera's microphone isn't captured on Windows yet.
		var path = Path.Combine(Path.GetTempPath(), $"maui-recording-{Guid.NewGuid():N}.mp4");
		_capture.StartRecording(path);
		_recordingPath = path;
		return Task.CompletedTask;
	}

	public async Task<SkiaRecording> StopRecordingAsync()
	{
		var (path, duration) = _capture.StopRecording();
		_recordingPath = null;
		var data = await File.ReadAllBytesAsync(path);
		TryDelete(path);
		return new SkiaRecording(data, "video/mp4", duration);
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
		catch (UnauthorizedAccessException)
		{
		}
	}

	public bool RequestLuminance(int maxSide)
	{
		Interlocked.Exchange(ref _lumaMaxSide, Math.Max(1, maxSide));
		return true;
	}

	public ValueTask DisposeAsync()
	{
		if (_disposed)
			return ValueTask.CompletedTask;
		_disposed = true;
		_capture.FrameCaptured -= OnFrame;
		_capture.Dispose();
		if (_recordingPath is { } path)
			TryDelete(path);
		_video.Dispose();
		return ValueTask.CompletedTask;
	}
}
