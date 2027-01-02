using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.Opengl;
using Android.OS;
using Android.Views;
using AndroidUri = Android.Net.Uri;
using Exception = System.Exception;
using Math = System.Math;

namespace Microsoft.Maui.Platform.Impeller.Android.Media;

using Microsoft.Maui.Platform.Impeller.Media;

/// <summary>
/// The Android host's media engines: players on <see cref="MediaPlayer"/> (no extra libraries), decoding into a
/// SurfaceTexture on the window's GL context so each frame is drawn as a texture inside the scene, and cameras on
/// Camera2 (<see cref="AndroidCamera"/>) through the same texture path.
/// </summary>
public sealed class AndroidMediaPlatform : IImpellerMediaPlatform
{
	readonly AndroidCamera _camera = new(global::Android.App.Application.Context);

	public IImpellerMediaPlayer CreatePlayer() => new AndroidMediaPlayer(global::Android.App.Application.Context);

	public IImpellerCamera? Camera => _camera;
}

/// <summary>
/// A <see cref="MediaPlayer"/> as an <see cref="IImpellerMediaPlayer"/>. Created and driven on the UI thread, where its
/// callbacks arrive too. Video goes to <see cref="AndroidVideoSource"/>'s surface.
/// </summary>
public sealed class AndroidMediaPlayer : IImpellerMediaPlayer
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

	public IImpellerVideoFrameSource Video => _video;

	public ImpellerMediaFeatures Features => ImpellerMediaFeatures.Volume | ImpellerMediaFeatures.PlaybackRate | ImpellerMediaFeatures.BufferProgress;

	public event EventHandler<ImpellerMediaEvent>? Event;

	public void Open(ImpellerMediaSource? source)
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

	void SetDataSource(MediaPlayer player, ImpellerMediaSource source)
	{
		switch (source.Kind)
		{
			case ImpellerMediaSourceKind.Url:
				var url = source.Path ?? throw new ArgumentException("The source has no URL.");
				// Network URLs by path (the Context overload asks content providers first); content:// and the like through the resolver.
				if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
					player.SetDataSource(url);
				else
					player.SetDataSource(_context, AndroidUri.Parse(url)!);
				break;
			case ImpellerMediaSourceKind.File:
				player.SetDataSource(source.Path ?? throw new ArgumentException("The source has no path."));
				break;
			case ImpellerMediaSourceKind.AppPackage:
				SetAssetSource(player, (source.Path ?? throw new ArgumentException("The source has no path.")).TrimStart('/'));
				break;
			case ImpellerMediaSourceKind.Bytes:
				_tempFile = System.IO.Path.Combine(_context.CacheDir?.AbsolutePath ?? System.IO.Path.GetTempPath(), $"impeller-media-{Guid.NewGuid():N}{Extension(source.MimeType)}");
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
		_tempFile = System.IO.Path.Combine(_context.CacheDir?.AbsolutePath ?? System.IO.Path.GetTempPath(), $"impeller-media-{Guid.NewGuid():N}{System.IO.Path.GetExtension(name)}");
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
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Opened, Duration.TotalSeconds));
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Duration, Duration.TotalSeconds));
		if (_playWhenPrepared)
		{
			Play();
			return;
		}
		ShowCurrentFrame();
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Paused));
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
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Ended));
	}

	void OnError(int generation, string message)
	{
		if (generation != _generation || _disposed)
			return;
		SetPlaying(false);
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Error, Text: message));
	}

	void OnInfo(int generation, MediaInfo what)
	{
		if (!Current(generation))
			return;
		if (what == MediaInfo.BufferingStart)
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Buffering));
		else if (what == MediaInfo.BufferingEnd && _playing)
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Playing));
	}

	void OnBuffering(int generation, int percent)
	{
		if (!Current(generation))
			return;
		var buffered = Math.Clamp(percent / 100.0, 0, 1);
		if (Math.Abs(buffered - _buffered) < 0.001)
			return;
		_buffered = buffered;
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Progress, buffered));
	}

	void OnVideoSize(int generation, int width, int height)
	{
		if (!Current(generation) || width <= 0 || height <= 0)
			return;
		if (_video.SetFrameSize(new RenderSizeI(width, height)))
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Size));
	}

	void Raise(ImpellerMediaEvent e) => Event?.Invoke(this, e);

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
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Playing));
		}
		catch (Java.Lang.IllegalStateException ex)
		{
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Error, Text: ex.Message));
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
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Paused));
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
/// A player's or camera's picture: the decoder (or camera) renders into a SurfaceTexture attached to a GL_TEXTURE_EXTERNAL_OES texture on the
/// window's GL context (made the first time a node draws it, on that context). A new frame raises
/// <see cref="FrameAvailable"/>; the frame is latched (updateTexImage) and wrapped for Impeller only when a node draws.
/// </summary>
public sealed class AndroidVideoSource : IImpellerVideoFrameSource, IDisposable
{
	readonly Action<Surface?> _onSurfaceChanged;
	readonly Handler _mainHandler = new(Looper.MainLooper!);
	readonly float[] _transform = new float[16];
	SurfaceTexture? _surfaceTexture;
	Surface? _surface;
	FrameListener? _listener;
	int _texture;
	int _contextGeneration = -1;
	ImpellerSurfaceView? _owner;
	bool _frameWaiting;
	bool _hasFrame;
	RenderImage? _image;
	RenderSizeI _frameSize;
	int _rotation;
	bool _transformMirrored;
	bool _disposed;

	/// <param name="onSurfaceChanged">Told when the surface the producer should render into is made (or released).</param>
	internal AndroidVideoSource(Action<Surface?> onSurfaceChanged) => _onSurfaceChanged = onSurfaceChanged;

	public event EventHandler? FrameAvailable;

	// Always readable: the decoder renders into our own texture.
	public event EventHandler? ReadableChanged
	{
		add { }
		remove { }
	}

	/// <summary>The size before <see cref="Rotation"/>: the reported size, unswapped when that was already upright.</summary>
	public RenderSizeI FrameSize => SizeIsUpright && _rotation is 90 or 270 ? new RenderSizeI(_frameSize.Height, _frameSize.Width) : _frameSize;

	/// <summary>The size as the producer reported it (<see cref="SetFrameSize"/>).</summary>
	internal RenderSizeI ReportedSize => _frameSize;

	/// <summary>True when the reported size is the picture as shown (MediaPlayer), false when it's the buffer's (cameras).</summary>
	internal bool SizeIsUpright { get; init; }

	/// <summary>The clockwise turn the SurfaceTexture's transform asks for (a camera's sensor; rotated videos), plus <see cref="ExtraRotation"/>.</summary>
	public int Rotation => (((_rotation + ExtraRotation) % 360) + 360) % 360;

	/// <summary>A turn the producer adds (a camera compensating the display's rotation).</summary>
	internal int ExtraRotation { get; set; }

	/// <summary>Whether to show the picture mirrored: <see cref="Mirrored"/>, undoing a mirror the transform already applies.</summary>
	public bool IsMirrored => Mirrored != _transformMirrored;

	/// <summary>Whether the producer wants its picture shown mirrored (a front camera).</summary>
	internal bool Mirrored { get; set; }

	/// <summary>Whether the SurfaceTexture's transform mirrors the picture (front cameras on most devices).</summary>
	internal bool TransformMirrored => _transformMirrored;

	/// <summary>The transform's own clockwise turn (0, 90, 180, 270).</summary>
	internal int TransformRotation => _rotation;

	public bool IsReadable => true;

	internal Surface? Surface => _surface;

	internal bool SetFrameSize(RenderSizeI size)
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
		_rotation = 0;
		_transformMirrored = false;
		DropImage();
	}

	public RenderImage? AcquireFrame(IImpellerGpuFrame? gpu, RenderSizeI targetPixels)
	{
		// CPU canvases (snapshots) can't read the external texture: no picture there.
		if (_disposed || gpu is not ImpellerSurfaceView view)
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
				ReadTransform();
				_hasFrame = true;
				DropImage();
			}
			catch (Java.Lang.Exception ex)
			{
				ImpellerDiagnostics.ReportUnhandled("latching a video frame", ex);
			}
			// updateTexImage bound the texture behind Impeller's back.
			view.ResetImpellerGlState();
		}
		if (!_hasFrame || _frameSize.Width <= 0 || _frameSize.Height <= 0)
			return null;
		// Impeller can't sample an external texture: the latched frame is copied into a 2D texture it owns.
		if (_image is null)
		{
			_copy ??= new AndroidExternalTextureCopy();
			_image = _copy.Copy(_texture, FrameSize.Width, FrameSize.Height) ? _copy.Image : null;
		}
		return _image;
	}

	/// <summary>
	/// Splits the SurfaceTexture's transform (column-major: s = m0·u + m4·v + m12, t = m1·u + m5·v + m13, for output
	/// coordinates u, v with v up) into what the node draws: a clockwise turn in 90° steps and a mirror, applied to the
	/// texture wrapped with its rows top-down. With screen coordinates (X, Y = 1 - v) the texture point is
	/// [[a, -b], [c, -d]]·(X, Y) + offset, so the picture reaches the screen through that matrix's transpose
	/// D = [[a, c], [-b, -d]]: a rotation, or a mirror after a rotation when det D &lt; 0. Cameras give their sensor's
	/// turn (and front cameras a mirror on most devices). The crop part (a decoder's padding rows) is ignored.
	/// </summary>
	void ReadTransform()
	{
		float a = _transform[0], b = _transform[4], c = _transform[1], d = _transform[5];
		float d00 = a, d10 = -b;
		var mirrored = a * -d - c * -b < 0;
		// D = Mirror·R, so R = Mirror·D (Mirror = diag(-1, 1)).
		if (mirrored)
			d00 = -a;
		var angle = Math.Atan2(d10, d00) * 180 / Math.PI;
		var quarter = (int)Math.Round(angle / 90);
		_rotation = (((quarter * 90) % 360) + 360) % 360;
		_transformMirrored = mirrored;
	}

	/// <summary>Makes the external texture and its SurfaceTexture on the drawing view's GL context (again after the context was replaced).</summary>
	bool EnsureTexture(ImpellerSurfaceView view)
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
		view.ResetImpellerGlState();

		_owner = view;
		_contextGeneration = view.ContextGeneration;
		_surfaceTexture = new SurfaceTexture(_texture);
		if (_frameSize.Width > 0 && _frameSize.Height > 0)
			_surfaceTexture.SetDefaultBufferSize(_frameSize.Width, _frameSize.Height);
		_listener = new FrameListener(this);
		_surfaceTexture.SetOnFrameAvailableListener(_listener, _mainHandler);
		_surface = new Surface(_surfaceTexture);
		_hasFrame = false;
		_onSurfaceChanged(_surface);
		return true;
	}

	void OnFrameAvailable()
	{
		if (_disposed)
			return;
		_frameWaiting = true;
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	AndroidExternalTextureCopy? _copy;

	/// <summary>The next frame copies the external texture again (the copy's texture is kept and reused).</summary>
	void DropImage() => _image = null;

	/// <summary>Lets go of the SurfaceTexture; its GL texture is deleted on its context's next draw.</summary>
	void ReleaseSurface()
	{
		DropImage();
		if (_surfaceTexture is null)
			return;
		_onSurfaceChanged(null);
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

	public IImpellerNativeView? CreateOverlay() => null;

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		ReleaseSurface();
		_copy?.Dispose();
		_copy = null;
		_mainHandler.Dispose();
	}

	sealed class FrameListener(AndroidVideoSource source) : Java.Lang.Object, SurfaceTexture.IOnFrameAvailableListener
	{
		AndroidVideoSource? _source = source;

		public void Detach() => _source = null;

		public void OnFrameAvailable(SurfaceTexture? surfaceTexture) => _source?.OnFrameAvailable();
	}
}
