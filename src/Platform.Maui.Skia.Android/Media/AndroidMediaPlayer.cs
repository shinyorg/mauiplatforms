using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.Opengl;
using Android.OS;
using Android.Views;
using SkiaSharp;
using AndroidUri = Android.Net.Uri;
using Exception = System.Exception;
using Math = System.Math;

namespace Microsoft.Maui.Platform.Skia.Android.Media;

using Microsoft.Maui.Platform.Skia.Media;

/// <summary>
/// The Android host's media engines: players on <see cref="MediaPlayer"/> (no extra libraries), decoding into a
/// SurfaceTexture on the window's GL context so each frame is drawn as a texture inside the scene. No cameras yet.
/// </summary>
public sealed class AndroidMediaPlatform : ISkiaMediaPlatform
{
	public ISkiaMediaPlayer CreatePlayer() => new AndroidMediaPlayer(global::Android.App.Application.Context);

	public ISkiaCamera? Camera => null;
}

/// <summary>
/// A <see cref="MediaPlayer"/> as an <see cref="ISkiaMediaPlayer"/>. Created and driven on the UI thread, where its
/// callbacks arrive too. Video goes to <see cref="AndroidVideoSource"/>'s surface.
/// </summary>
public sealed class AndroidMediaPlayer : ISkiaMediaPlayer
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
		_video = new AndroidVideoSource(this);
	}

	public ISkiaVideoFrameSource Video => _video;

	public SkiaMediaFeatures Features => SkiaMediaFeatures.Volume | SkiaMediaFeatures.PlaybackRate | SkiaMediaFeatures.BufferProgress;

	public event EventHandler<SkiaMediaEvent>? Event;

	public void Open(SkiaMediaSource? source)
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

	void SetDataSource(MediaPlayer player, SkiaMediaSource source)
	{
		switch (source.Kind)
		{
			case SkiaMediaSourceKind.Url:
				var url = source.Path ?? throw new ArgumentException("The source has no URL.");
				// Network URLs by path (the Context overload asks content providers first); content:// and the like through the resolver.
				if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
					player.SetDataSource(url);
				else
					player.SetDataSource(_context, AndroidUri.Parse(url)!);
				break;
			case SkiaMediaSourceKind.File:
				player.SetDataSource(source.Path ?? throw new ArgumentException("The source has no path."));
				break;
			case SkiaMediaSourceKind.AppPackage:
				SetAssetSource(player, (source.Path ?? throw new ArgumentException("The source has no path.")).TrimStart('/'));
				break;
			case SkiaMediaSourceKind.Bytes:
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
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Opened, Duration.TotalSeconds));
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Duration, Duration.TotalSeconds));
		if (_playWhenPrepared)
		{
			Play();
			return;
		}
		ShowCurrentFrame();
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Paused));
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
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Ended));
	}

	void OnError(int generation, string message)
	{
		if (generation != _generation || _disposed)
			return;
		SetPlaying(false);
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Error, Text: message));
	}

	void OnInfo(int generation, MediaInfo what)
	{
		if (!Current(generation))
			return;
		if (what == MediaInfo.BufferingStart)
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Buffering));
		else if (what == MediaInfo.BufferingEnd && _playing)
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Playing));
	}

	void OnBuffering(int generation, int percent)
	{
		if (!Current(generation))
			return;
		var buffered = Math.Clamp(percent / 100.0, 0, 1);
		if (Math.Abs(buffered - _buffered) < 0.001)
			return;
		_buffered = buffered;
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Progress, buffered));
	}

	void OnVideoSize(int generation, int width, int height)
	{
		if (!Current(generation) || width <= 0 || height <= 0)
			return;
		if (_video.SetFrameSize(new SKSizeI(width, height)))
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Size));
	}

	void Raise(SkiaMediaEvent e) => Event?.Invoke(this, e);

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
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Playing));
		}
		catch (Java.Lang.IllegalStateException ex)
		{
			Raise(new SkiaMediaEvent(SkiaMediaEventKind.Error, Text: ex.Message));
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
		Raise(new SkiaMediaEvent(SkiaMediaEventKind.Paused));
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

	public SKSizeI VideoSize => _video.FrameSize;

	// Media session (now-playing, background audio) and picture-in-picture: not on Android yet (the features don't claim them).
	public void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl)
	{
	}

	public Task<bool> EnterPictureInPictureAsync() => Task.FromResult(false);

	public Task ExitPictureInPictureAsync() => Task.CompletedTask;

	/// <summary>The video source made (or lost) its surface: the decoder draws there from now on.</summary>
	internal void OnSurfaceChanged(Surface? surface)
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
/// A player's picture: the decoder renders into a SurfaceTexture attached to a GL_TEXTURE_EXTERNAL_OES texture on the
/// window's GL context (made the first time a node draws it, on that context). A new frame raises
/// <see cref="FrameAvailable"/>; the frame is latched (updateTexImage) and wrapped for Skia only when a node draws.
/// </summary>
public sealed class AndroidVideoSource : ISkiaVideoFrameSource, IDisposable
{
	readonly AndroidMediaPlayer _player;
	readonly Handler _mainHandler = new(Looper.MainLooper!);
	readonly float[] _transform = new float[16];
	SurfaceTexture? _surfaceTexture;
	Surface? _surface;
	FrameListener? _listener;
	int _texture;
	int _contextGeneration = -1;
	SkiaSurfaceView? _owner;
	bool _frameWaiting;
	bool _hasFrame;
	SKImage? _image;
	SKSizeI _frameSize;
	bool _disposed;

	internal AndroidVideoSource(AndroidMediaPlayer player) => _player = player;

	public event EventHandler? FrameAvailable;

	// Always readable: the decoder renders into our own texture.
	public event EventHandler? ReadableChanged
	{
		add { }
		remove { }
	}

	public SKSizeI FrameSize => _frameSize;

	public int Rotation => 0;

	public bool IsMirrored => false;

	public bool IsReadable => true;

	internal Surface? Surface => _surface;

	internal bool SetFrameSize(SKSizeI size)
	{
		if (size == _frameSize)
			return false;
		_frameSize = size;
		_surfaceTexture?.SetDefaultBufferSize(size.Width, size.Height);
		DropImage();
		return true;
	}

	/// <summary>A new source opened: forget the old picture (the surface stays for the next one).</summary>
	internal void Reset()
	{
		_frameSize = default;
		_hasFrame = false;
		_frameWaiting = false;
		DropImage();
	}

	public SKImage? AcquireFrame(ISkiaGpuFrame? gpu, SKSizeI targetPixels)
	{
		// CPU canvases (snapshots) can't read the external texture: no picture there.
		if (_disposed || gpu is not SkiaSurfaceView view)
			return null;
		if (!EnsureTexture(view))
			return null;
		if (_frameWaiting && _surfaceTexture is { } surfaceTexture)
		{
			_frameWaiting = false;
			try
			{
				surfaceTexture.UpdateTexImage();
				surfaceTexture.GetTransformMatrix(_transform);
				_hasFrame = true;
				DropImage();
			}
			catch (Java.Lang.Exception ex)
			{
				SkiaDiagnostics.ReportUnhandled("latching a video frame", ex);
			}
			// updateTexImage bound the texture behind Skia's back.
			view.ResetSkiaGlState();
		}
		if (!_hasFrame || _frameSize.Width <= 0 || _frameSize.Height <= 0)
			return null;
		// The SurfaceTexture's transform flips rows (GL's bottom-up order) for decoders that write top-down.
		var origin = _transform[5] < 0 ? GRSurfaceOrigin.BottomLeft : GRSurfaceOrigin.TopLeft;
		_image ??= view.Wrap(new SkiaExternalTexture(SkiaExternalTextureKind.GlExternal, _texture, _frameSize.Width, _frameSize.Height, SKColorType.Rgba8888, origin));
		return _image;
	}

	/// <summary>Makes the external texture and its SurfaceTexture on the drawing view's GL context (again after the context was replaced).</summary>
	bool EnsureTexture(SkiaSurfaceView view)
	{
		if (_surfaceTexture is not null && _owner == view && _contextGeneration == view.ContextGeneration)
			return true;
		// A replaced context took the old texture along; another window's context deletes it on its next draw.
		ReleaseSurface();
		var names = new int[1];
		GLES20.GlGenTextures(1, names, 0);
		if (names[0] == 0)
			return false;
		_texture = names[0];
		GLES20.GlBindTexture(GLES11Ext.GlTextureExternalOes, _texture);
		GLES20.GlTexParameteri(GLES11Ext.GlTextureExternalOes, GLES20.GlTextureMinFilter, GLES20.GlLinear);
		GLES20.GlTexParameteri(GLES11Ext.GlTextureExternalOes, GLES20.GlTextureMagFilter, GLES20.GlLinear);
		GLES20.GlTexParameteri(GLES11Ext.GlTextureExternalOes, GLES20.GlTextureWrapS, GLES20.GlClampToEdge);
		GLES20.GlTexParameteri(GLES11Ext.GlTextureExternalOes, GLES20.GlTextureWrapT, GLES20.GlClampToEdge);
		GLES20.GlBindTexture(GLES11Ext.GlTextureExternalOes, 0);
		view.ResetSkiaGlState();

		_owner = view;
		_contextGeneration = view.ContextGeneration;
		_surfaceTexture = new SurfaceTexture(_texture);
		if (_frameSize.Width > 0 && _frameSize.Height > 0)
			_surfaceTexture.SetDefaultBufferSize(_frameSize.Width, _frameSize.Height);
		_listener = new FrameListener(this);
		_surfaceTexture.SetOnFrameAvailableListener(_listener, _mainHandler);
		_surface = new Surface(_surfaceTexture);
		_hasFrame = false;
		_player.OnSurfaceChanged(_surface);
		return true;
	}

	void OnFrameAvailable()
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

	/// <summary>Lets go of the SurfaceTexture; its GL texture is deleted on its context's next draw.</summary>
	void ReleaseSurface()
	{
		DropImage();
		if (_surfaceTexture is null)
			return;
		_player.OnSurfaceChanged(null);
		_surfaceTexture.SetOnFrameAvailableListener(null);
		_surface?.Release();
		_surface?.Dispose();
		_surfaceTexture.Release();
		_surfaceTexture.Dispose();
		// Not disposed: a frame callback already posted to the main looper may still reach it (a disposed peer would
		// recurse into Java); detached, it ignores that callback and the GC collects it.
		_listener?.Detach();
		_surface = null;
		_surfaceTexture = null;
		_listener = null;
		if (_owner is { } owner && _texture != 0)
			owner.DeleteTextureLater(_texture, _contextGeneration);
		_texture = 0;
		_hasFrame = false;
	}

	public ISkiaNativeView? CreateOverlay() => null;

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		ReleaseSurface();
		_mainHandler.Dispose();
	}

	sealed class FrameListener(AndroidVideoSource source) : Java.Lang.Object, SurfaceTexture.IOnFrameAvailableListener
	{
		AndroidVideoSource? _source = source;

		public void Detach() => _source = null;

		public void OnFrameAvailable(SurfaceTexture? surfaceTexture) => _source?.OnFrameAvailable();
	}
}
