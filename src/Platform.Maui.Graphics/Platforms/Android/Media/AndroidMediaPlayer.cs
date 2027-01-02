using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.OS;
using Android.Views;
using AndroidUri = Android.Net.Uri;
using Exception = System.Exception;
using Math = System.Math;

namespace Microsoft.Maui.Platform.MauiGraphics.Android.Media;

using Microsoft.Maui.Platform.MauiGraphics.Media;

/// <summary>
/// The Android host's media engines: players on <see cref="MediaPlayer"/> (no extra libraries), decoding into a
/// SurfaceTexture on the window's GL context so each frame is drawn as a texture inside the scene, and cameras on
/// Camera2 (<see cref="AndroidCamera"/>) through the same texture path.
/// </summary>
public sealed class AndroidMediaPlatform : IMgMediaPlatform
{
	readonly AndroidCamera _camera = new(global::Android.App.Application.Context);

	public IMgMediaPlayer CreatePlayer() => new AndroidMediaPlayer(global::Android.App.Application.Context);

	public IMgCamera? Camera => _camera;
}

/// <summary>
/// A <see cref="MediaPlayer"/> as an <see cref="IMgMediaPlayer"/>. Created and driven on the UI thread, where its
/// callbacks arrive too. Video goes to <see cref="AndroidVideoSource"/>'s surface.
/// </summary>
public sealed class AndroidMediaPlayer : IMgMediaPlayer
{
	readonly Context _context;
	readonly AndroidVideoSource _video;
	MediaPlayer? _player;
	string? _tempFile;
	bool _prepared;
	bool _playWhenPrepared;
	bool _playing;
	bool _loop;
	bool _muted;
	bool _keepScreenOn;
	double _volume = 1;
	double _rate = 1;
	double _buffered;
	int _generation;
	bool _disposed;

	public AndroidMediaPlayer(Context context)
	{
		_context = context;
		// MediaPlayer reports a rotated video's size as shown (width and height already swapped), while its rotation
		// reaches the SurfaceTexture's transform.
		_video = new AndroidVideoSource(OnSurfaceChanged) { SizeIsUpright = true };
	}

	public IMgVideoFrameSource Video => _video;

	public MgMediaFeatures Features => MgMediaFeatures.Volume | MgMediaFeatures.PlaybackRate | MgMediaFeatures.BufferProgress;

	public event EventHandler<MgMediaEvent>? Event;

	public void Open(MgMediaSource? source)
	{
		Close();
		if (source is null || _disposed)
			return;
		var generation = ++_generation;
		var player = new MediaPlayer();
		_player = player;
		player.SetAudioAttributes(new AudioAttributes.Builder()
			.SetUsage(AudioUsageKind.Media)!
			.SetContentType(AudioContentType.Movie)!
			.Build()!);
		player.Prepared += (_, _) => OnPrepared(generation);
		player.Completion += (_, _) => OnCompleted(generation);
		player.Error += (_, e) =>
		{
			e.Handled = true;
			OnError(generation, $"MediaPlayer error {e.What} ({e.Extra})");
		};
		player.Info += (_, e) => OnInfo(generation, e.What);
		player.BufferingUpdate += (_, e) => OnBuffering(generation, e.Percent);
		player.VideoSizeChanged += (_, e) => OnVideoSize(generation, e.Width, e.Height);
		player.Looping = _loop;
		ApplyVolume();
		if (_video.Surface is { } surface)
			player.SetSurface(surface);
		try
		{
			SetDataSource(player, source);
			player.PrepareAsync();
		}
		catch (Exception ex)
		{
			OnError(generation, $"Could not open the media: {ex.Message}");
		}
	}

	void SetDataSource(MediaPlayer player, MgMediaSource source)
	{
		switch (source.Kind)
		{
			case MgMediaSourceKind.Url:
				var url = source.Path ?? throw new ArgumentException("The source has no URL.");
				// Network URLs by path (the Context overload asks content providers first); content:// and the like through the resolver.
				if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
					player.SetDataSource(url);
				else
					player.SetDataSource(_context, AndroidUri.Parse(url)!);
				break;
			case MgMediaSourceKind.File:
				player.SetDataSource(source.Path ?? throw new ArgumentException("The source has no path."));
				break;
			case MgMediaSourceKind.AppPackage:
				SetAssetSource(player, (source.Path ?? throw new ArgumentException("The source has no path.")).TrimStart('/'));
				break;
			case MgMediaSourceKind.Bytes:
				_tempFile = System.IO.Path.Combine(_context.CacheDir?.AbsolutePath ?? System.IO.Path.GetTempPath(), $"skia-media-{Guid.NewGuid():N}{Extension(source.MimeType)}");
				File.WriteAllBytes(_tempFile, source.Bytes ?? []);
				player.SetDataSource(_tempFile);
				break;
		}
	}

	/// <summary>
	/// A file packaged as an Android asset. Media types are stored uncompressed, so the player reads the APK directly;
	/// a compressed one is copied to the cache first.
	/// </summary>
	void SetAssetSource(MediaPlayer player, string name)
	{
		var assets = _context.Assets ?? throw new InvalidOperationException("The app has no assets.");
		global::Android.Content.Res.AssetFileDescriptor? descriptor = null;
		try
		{
			descriptor = assets.OpenFd(name);
		}
		catch (Java.IO.IOException)
		{
			// Compressed in the APK: OpenFd can't map it.
		}
		if (descriptor is { FileDescriptor: { } fd })
		{
			using (descriptor)
				player.SetDataSource(fd, descriptor.StartOffset, descriptor.Length);
			return;
		}
		_tempFile = System.IO.Path.Combine(_context.CacheDir?.AbsolutePath ?? System.IO.Path.GetTempPath(), $"skia-media-{Guid.NewGuid():N}{System.IO.Path.GetExtension(name)}");
		using (var input = assets.Open(name))
		using (var output = File.Create(_tempFile))
			input.CopyTo(output);
		player.SetDataSource(_tempFile);
	}

	static string Extension(string? mimeType) => mimeType switch
	{
		"video/webm" => ".webm",
		"audio/mpeg" => ".mp3",
		"audio/mp4" => ".m4a",
		_ => ".mp4",
	};

	void Close()
	{
		_generation++;
		_prepared = false;
		_playWhenPrepared = false;
		_buffered = 0;
		SetPlaying(false);
		if (_player is { } player)
		{
			_player = null;
			player.Release();
			player.Dispose();
		}
		if (_tempFile is { } file)
		{
			_tempFile = null;
			TryDelete(file);
		}
		_video.Reset();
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

	// ── Player callbacks (UI thread) ─────────────────────────────────────────

	bool Current(int generation) => generation == _generation && !_disposed && _player is not null;

	void OnPrepared(int generation)
	{
		if (!Current(generation) || _player is not { } player)
			return;
		_prepared = true;
		if (player.VideoWidth > 0 && player.VideoHeight > 0)
			OnVideoSize(generation, player.VideoWidth, player.VideoHeight);
		Raise(new MgMediaEvent(MgMediaEventKind.Opened, Duration.TotalSeconds));
		Raise(new MgMediaEvent(MgMediaEventKind.Duration, Duration.TotalSeconds));
		if (_playWhenPrepared)
		{
			Play();
			return;
		}
		ShowCurrentFrame();
		Raise(new MgMediaEvent(MgMediaEventKind.Paused));
	}

	/// <summary>A paused MediaPlayer draws nothing until it plays or seeks: seeking in place shows the frame there (the poster).</summary>
	void ShowCurrentFrame()
	{
		if (_player is { } player && _prepared && !_playing && _video.Surface is not null)
			player.SeekTo(player.CurrentPosition, MediaPlayerSeekMode.Closest);
	}

	void OnCompleted(int generation)
	{
		if (!Current(generation) || _loop)
			return;
		SetPlaying(false);
		Raise(new MgMediaEvent(MgMediaEventKind.Ended));
	}

	void OnError(int generation, string message)
	{
		if (generation != _generation || _disposed)
			return;
		SetPlaying(false);
		Raise(new MgMediaEvent(MgMediaEventKind.Error, Text: message));
	}

	void OnInfo(int generation, MediaInfo what)
	{
		if (!Current(generation))
			return;
		if (what == MediaInfo.BufferingStart)
			Raise(new MgMediaEvent(MgMediaEventKind.Buffering));
		else if (what == MediaInfo.BufferingEnd && _playing)
			Raise(new MgMediaEvent(MgMediaEventKind.Playing));
	}

	void OnBuffering(int generation, int percent)
	{
		if (!Current(generation))
			return;
		var buffered = Math.Clamp(percent / 100.0, 0, 1);
		if (Math.Abs(buffered - _buffered) < 0.001)
			return;
		_buffered = buffered;
		Raise(new MgMediaEvent(MgMediaEventKind.Progress, buffered));
	}

	void OnVideoSize(int generation, int width, int height)
	{
		if (!Current(generation) || width <= 0 || height <= 0)
			return;
		if (_video.SetFrameSize(new RenderSizeI(width, height)))
			Raise(new MgMediaEvent(MgMediaEventKind.Size));
	}

	void Raise(MgMediaEvent e) => Event?.Invoke(this, e);

	// ── Transport ────────────────────────────────────────────────────────────

	public void Play()
	{
		if (_player is not { } player)
			return;
		if (!_prepared)
		{
			_playWhenPrepared = true;
			return;
		}
		try
		{
			// Setting a speed on a paused MediaPlayer starts it: the rate is applied as playback starts.
			if (Math.Abs(_rate - 1) > 0.001 || player.PlaybackParams.Speed != 1)
				player.PlaybackParams = player.PlaybackParams.SetSpeed((float)_rate);
			player.Start();
			SetPlaying(true);
			Raise(new MgMediaEvent(MgMediaEventKind.Playing));
		}
		catch (Java.Lang.IllegalStateException ex)
		{
			Raise(new MgMediaEvent(MgMediaEventKind.Error, Text: ex.Message));
		}
	}

	public void Pause()
	{
		_playWhenPrepared = false;
		if (_player is not { } player || !_prepared)
			return;
		if (player.IsPlaying)
			player.Pause();
		SetPlaying(false);
		Raise(new MgMediaEvent(MgMediaEventKind.Paused));
	}

	public void Stop()
	{
		Pause();
		Seek(TimeSpan.Zero);
	}

	public void Seek(TimeSpan position)
	{
		if (_player is not { } player || !_prepared)
			return;
		var ms = (long)Math.Max(0, position.TotalMilliseconds);
		player.SeekTo(ms, MediaPlayerSeekMode.Closest);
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
		var volume = _muted ? 0f : (float)_volume;
		_player?.SetVolume(volume, volume);
	}

	public double Rate
	{
		set
		{
			_rate = Math.Clamp(value, 0.25, 4);
			if (_player is { } player && _prepared && _playing)
				player.PlaybackParams = player.PlaybackParams.SetSpeed((float)_rate);
		}
	}

	public bool Loop
	{
		set
		{
			_loop = value;
			_player?.Looping = value;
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
		if (_playing == playing)
			return;
		_playing = playing;
		UpdateScreenOn();
	}

	/// <summary>The current activity's window stays awake while a player that asked for it plays.</summary>
	void UpdateScreenOn()
	{
		var window = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window;
		if (window is null)
			return;
		if (_keepScreenOn && _playing)
			window.AddFlags(WindowManagerFlags.KeepScreenOn);
		else
			window.ClearFlags(WindowManagerFlags.KeepScreenOn);
	}

	public TimeSpan Position => _player is { } player && _prepared ? TimeSpan.FromMilliseconds(player.CurrentPosition) : TimeSpan.Zero;

	public TimeSpan Duration => _player is { } player && _prepared && player.Duration > 0 ? TimeSpan.FromMilliseconds(player.Duration) : TimeSpan.Zero;

	public double Buffered => _buffered;

	public RenderSizeI VideoSize => _video.ReportedSize;

	// Media session (now-playing, background audio) and picture-in-picture: not on Android yet (the features don't claim them).
	public void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl)
	{
	}

	public Task<bool> EnterPictureInPictureAsync() => Task.FromResult(false);

	public Task ExitPictureInPictureAsync() => Task.CompletedTask;

	/// <summary>The video source made (or lost) its surface: the decoder draws there from now on.</summary>
	void OnSurfaceChanged(Surface? surface)
	{
		if (_player is not { } player)
			return;
		try
		{
			player.SetSurface(surface);
			ShowCurrentFrame();
		}
		catch (Java.Lang.IllegalStateException)
		{
			// Released meanwhile.
		}
	}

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
/// A player's or camera's picture: the decoder (or camera) renders into an ImageReader's surface in RGBA, and the newest
/// image is copied into a <see cref="RenderImage"/> when a node draws (the backend draws through Microsoft.Maui.Graphics'
/// canvas, so frames are CPU images). A new frame raises <see cref="FrameAvailable"/>.
/// </summary>
public sealed class AndroidVideoSource : IMgVideoFrameSource, IDisposable
{
	// HardwareBuffer.USAGE_CPU_READ_OFTEN and USAGE_GPU_SAMPLED_IMAGE.
	const long CpuReadOften = 3, GpuSampledImage = 0x100;

	readonly Action<Surface?> _onSurfaceChanged;
	readonly Handler _mainHandler = new(Looper.MainLooper!);
	ImageReader? _reader;
	FrameListener? _listener;
	bool _frameWaiting;
	RenderImage? _image;
	RenderSizeI _frameSize;
	bool _disposed;

	/// <param name="onSurfaceChanged">Told when the surface the producer should render into is made (or released).</param>
	internal AndroidVideoSource(Action<Surface?> onSurfaceChanged) => _onSurfaceChanged = onSurfaceChanged;

	public event EventHandler? FrameAvailable;

	// Always readable: the decoder renders into our own reader.
	public event EventHandler? ReadableChanged
	{
		add { }
		remove { }
	}

	/// <summary>The size before <see cref="Rotation"/>.</summary>
	public RenderSizeI FrameSize => _frameSize;

	/// <summary>The size as the producer reported it (<see cref="SetFrameSize"/>).</summary>
	internal RenderSizeI ReportedSize => _frameSize;

	/// <summary>True when the reported size is the picture as shown (MediaPlayer), false when it's the buffer's (cameras).</summary>
	internal bool SizeIsUpright { get; init; }

	/// <summary>The clockwise turn to show the buffer upright (<see cref="ExtraRotation"/>: a camera's sensor and display turn).</summary>
	public int Rotation => ((ExtraRotation % 360) + 360) % 360;

	/// <summary>The clockwise turn the producer asks for (a camera's sensor orientation against the display).</summary>
	internal int ExtraRotation { get; set; }

	/// <summary>Whether to show the picture mirrored (<see cref="Mirrored"/>: a front camera).</summary>
	public bool IsMirrored => Mirrored;

	/// <summary>Whether the producer wants its picture shown mirrored (a front camera).</summary>
	internal bool Mirrored { get; set; }

	public bool IsReadable => true;

	internal Surface? Surface => _reader?.Surface;

	/// <summary>The producer's buffer size: the reader (and its surface) is made, or remade, at it.</summary>
	internal bool SetFrameSize(RenderSizeI size)
	{
		if (size == _frameSize)
			return false;
		_frameSize = size;
		DropImage();
		if (size.Width > 0 && size.Height > 0 && !_disposed)
			CreateReader(size);
		return true;
	}

	/// <summary>A new source opened: forget the old picture (the surface stays for the next one).</summary>
	internal void Reset()
	{
		_frameWaiting = false;
		DropImage();
	}

	void CreateReader(RenderSizeI size)
	{
		ReleaseReader();
		// CPU-readable buffers: the decoder (or camera) writes, the backend copies the pixels out.
		_reader = OperatingSystem.IsAndroidVersionAtLeast(29)
			? ImageReader.NewInstance(size.Width, size.Height, (ImageFormatType)(int)Format.Rgba8888, 3,
				CpuReadOften | GpuSampledImage)
			: ImageReader.NewInstance(size.Width, size.Height, (ImageFormatType)(int)Format.Rgba8888, 3);
		_listener = new FrameListener(this);
		_reader.SetOnImageAvailableListener(_listener, _mainHandler);
		_onSurfaceChanged(_reader.Surface);
	}

	public RenderImage? AcquireFrame(IMgGpuFrame? gpu, RenderSizeI targetPixels)
	{
		if (_disposed || _reader is not { } reader)
			return null;
		if (!_frameWaiting)
			return _image;
		_frameWaiting = false;
		var frame = reader.AcquireLatestImage();
		if (frame is null)
			return _image;
		int width = frame.Width, height = frame.Height;
		// One image for every frame of a size: its pixels are rewritten and the platform image updated in place.
		var image = _image is { Bitmap: { } current } && current.Width == width && current.Height == height ? _image : null;
		var target = image?.Bitmap ?? new RenderBitmap(width, height);
		bool read;
		try
		{
			read = OperatingSystem.IsAndroidVersionAtLeast(29) ? ReadHardwareBuffer(frame, target) : ReadPlane(frame, target);
		}
		finally
		{
			// Image.close, not just the peer: the reader has three buffers.
			frame.Close();
			frame.Dispose();
		}
		if (!read)
			return _image;
		if (image is not null)
		{
			image.PixelsChanged();
			return image;
		}
		DropImage();
		_image = RenderImage.FromBitmap(target);
		return _image;
	}

	/// <summary>The frame's buffer through the GPU: wrapped as a hardware bitmap and copied to a software one (decoder buffers often can't be mapped for the CPU).</summary>
	[System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
	static bool ReadHardwareBuffer(global::Android.Media.Image frame, RenderBitmap target)
	{
		using var buffer = frame.HardwareBuffer;
		if (buffer is null)
			return false;
		using var colorSpace = ColorSpace.Get(ColorSpace.Named.Srgb!);
		using var hardware = Bitmap.WrapHardwareBuffer(buffer, colorSpace);
		using var software = hardware?.Copy(Bitmap.Config.Argb8888!, false);
		hardware?.Recycle();
		if (software is null || software.Width != target.Width || software.Height != target.Height)
		{
			software?.Recycle();
			return false;
		}
		PixelBuffers.ToManaged(software, target.Pixels);
		software.Recycle();
		return true;
	}

	/// <summary>The frame's RGBA plane, row by row (Android 8 and 9).</summary>
	static bool ReadPlane(global::Android.Media.Image frame, RenderBitmap target)
	{
		if (frame.GetPlanes() is not [var plane, ..] || plane.Buffer is not { } buffer || plane.PixelStride != 4)
			return false;
		var rowBytes = target.Width * 4;
		var stride = plane.RowStride;
		var address = global::Android.Runtime.JNIEnv.GetDirectBufferAddress(buffer.Handle);
		var capacity = buffer.Capacity();
		if (address == 0)
			return false;
		for (var y = 0; y < target.Height && (long)y * stride + rowBytes <= capacity; y++)
			System.Runtime.InteropServices.Marshal.Copy(address + y * stride, target.Pixels, y * rowBytes, rowBytes);
		return true;
	}

	void OnImageAvailable()
	{
		if (_disposed)
			return;
		_frameWaiting = true;
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	void DropImage()
	{
		_image?.Dispose();
		_image = null;
	}

	void ReleaseReader()
	{
		if (_reader is null)
			return;
		_onSurfaceChanged(null);
		_reader.SetOnImageAvailableListener(null, null);
		_listener?.Detach();
		_reader.Close();
		_reader.Dispose();
		_reader = null;
		_listener = null;
	}

	public IMgNativeView? CreateOverlay() => null;

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		DropImage();
		ReleaseReader();
		_mainHandler.Dispose();
	}

	sealed class FrameListener(AndroidVideoSource source) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
	{
		AndroidVideoSource? _source = source;

		public void Detach() => _source = null;

		public void OnImageAvailable(ImageReader? reader) => _source?.OnImageAvailable();
	}
}
