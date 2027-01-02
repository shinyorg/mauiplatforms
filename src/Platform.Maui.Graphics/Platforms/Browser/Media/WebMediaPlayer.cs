using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics.Media;
using Microsoft.Maui.Platform.MauiGraphics.Web.Interop;

namespace Microsoft.Maui.Platform.MauiGraphics.Web.Media;

/// <summary>The browser's media engines: players built on parked &lt;video&gt; elements.</summary>
[SupportedOSPlatform("browser")]
public sealed class WebMediaPlatform : IMgMediaPlatform
{
	readonly WebCamera _camera = new();

	public IMgMediaPlayer CreatePlayer() => new WebMediaPlayer();

	public IMgCamera? Camera => _camera;
}

/// <summary>
/// A player on a &lt;video&gt; element (maui-mg-media.js). The script loads on first use; until then everything asked of
/// the player is kept here and replayed once the element exists, so a page built at startup works as normal.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class WebMediaPlayer : IMgMediaPlayer
{
	static readonly Dictionary<int, WebMediaPlayer> s_players = new();
	static string? s_baseUri;

	readonly WebVideoSource _video;
	int _id;
	bool _disposed;

	// Desired state, replayed onto the element once the module has loaded.
	MgMediaSource? _source;
	bool _hasSource;
	bool _wantPlay;
	double _volume = 1;
	bool _muted;
	double _rate = 1;
	bool _loop;
	bool _keepScreenOn;
	(bool Enabled, string? Title, string? Artist, string? Album, string? Artwork) _nowPlaying;

	public WebMediaPlayer()
	{
		_video = new WebVideoSource(this);
		if (MgMediaJs.IsLoaded)
			Create();
		else
			_ = LoadAsync();
	}

	/// <summary>A player for an element the module already made (a camera's preview).</summary>
	internal WebMediaPlayer(int existingId, bool mirrored)
	{
		_video = new WebVideoSource(this) { IsMirrored = mirrored };
		_id = existingId;
		s_players[_id] = this;
		UpdateVideoSize();
	}

	internal int Id => _id;

	async Task LoadAsync()
	{
		try
		{
			await MgMediaJs.EnsureLoadedAsync();
		}
		catch (Exception ex)
		{
			Raise(new MgMediaEvent(MgMediaEventKind.Error, 0, "The media script could not be loaded: " + ex.Message));
			return;
		}
		if (!_disposed)
			Create();
	}

	void Create()
	{
		_id = MgMediaJs.CreatePlayer();
		s_players[_id] = this;
		MgMediaJs.SetVolume(_id, _volume);
		MgMediaJs.SetMuted(_id, _muted);
		MgMediaJs.SetRate(_id, _rate);
		MgMediaJs.SetLoop(_id, _loop);
		MgMediaJs.SetKeepScreenOn(_id, _keepScreenOn);
		if (_hasSource)
			ApplySource();
		if (_nowPlaying.Enabled)
			MgMediaJs.SetMediaSession(_id, true, _nowPlaying.Title, _nowPlaying.Artist, _nowPlaying.Album, _nowPlaying.Artwork);
		if (_wantPlay)
			MgMediaJs.Play(_id);
	}

	internal static void Dispatch(int id, int kind, double value, string? text)
	{
		if (s_players.TryGetValue(id, out var player))
			player.OnEvent(kind, value, text);
	}

	public IMgVideoFrameSource Video => _video;

	public MgMediaFeatures Features
	{
		get
		{
			var features = MgMediaFeatures.Volume | MgMediaFeatures.PlaybackRate | MgMediaFeatures.BufferProgress;
			if (MgMediaJs.IsLoaded && MgMediaJs.SupportsPictureInPicture())
				features |= MgMediaFeatures.PictureInPicture;
			if (MgMediaJs.IsLoaded && MgMediaJs.SupportsMediaSession())
				features |= MgMediaFeatures.NowPlaying;
			return features;
		}
	}

	public TimeSpan Position => _id == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(MgMediaJs.CurrentTime(_id));

	public TimeSpan Duration { get; private set; }

	public double Buffered { get; private set; }

	public RenderSizeI VideoSize { get; private set; }

	public event EventHandler<MgMediaEvent>? Event;

	public void Open(MgMediaSource? source)
	{
		_source = source;
		_hasSource = true;
		_wantPlay = false;
		Duration = TimeSpan.Zero;
		Buffered = 0;
		SetVideoSize(RenderSizeI.Empty);
		if (_id != 0)
			ApplySource();
	}

	void ApplySource()
	{
		_hasSource = false;
		var source = _source;
		switch (source?.Kind)
		{
			case MgMediaSourceKind.Url or MgMediaSourceKind.AppPackage when !string.IsNullOrEmpty(source.Path):
				// MauiAssets are served from the app's root, next to index.html.
				MgMediaJs.SetSource(_id, Resolve(source.Path.Replace('\\', '/')));
				break;
			case MgMediaSourceKind.File when !string.IsNullOrEmpty(source.Path):
				// The wasm file system is in memory and the browser can't see it: hand the bytes over as a blob URL.
				MgMediaJs.SetBytesSource(_id, File.ReadAllBytes(source.Path), MimeFor(source.Path));
				break;
			case MgMediaSourceKind.Bytes when source.Bytes is not null:
				MgMediaJs.SetBytesSource(_id, source.Bytes, source.MimeType);
				break;
			default:
				MgMediaJs.SetSource(_id, null);
				break;
		}
	}

	/// <summary>An absolute URL for <paramref name="url"/>, relative ones against the page's base URI.</summary>
	public static string Resolve(string url)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme is not "file")
			return absolute.ToString();
		s_baseUri ??= JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsString("baseURI") ?? "/";
		return new Uri(new Uri(s_baseUri), url.TrimStart('/')).ToString();
	}

	public static string? MimeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
	{
		".mp4" or ".m4v" => "video/mp4",
		".webm" => "video/webm",
		".ogv" => "video/ogg",
		".mov" => "video/quicktime",
		".mp3" => "audio/mpeg",
		".m4a" or ".aac" => "audio/mp4",
		".ogg" or ".oga" => "audio/ogg",
		".wav" => "audio/wav",
		".flac" => "audio/flac",
		_ => null,
	};

	public void Play()
	{
		_wantPlay = true;
		if (_id != 0)
			MgMediaJs.Play(_id);
	}

	public void Pause()
	{
		_wantPlay = false;
		if (_id != 0)
			MgMediaJs.Pause(_id);
	}

	public void Stop()
	{
		_wantPlay = false;
		if (_id != 0)
			MgMediaJs.Stop(_id);
	}

	public void Seek(TimeSpan position)
	{
		if (_id != 0)
			MgMediaJs.Seek(_id, position.TotalSeconds);
	}

	public double Volume
	{
		set
		{
			_volume = Math.Clamp(value, 0, 1);
			if (_id != 0)
				MgMediaJs.SetVolume(_id, _volume);
		}
	}

	public bool Muted
	{
		set
		{
			_muted = value;
			if (_id != 0)
				MgMediaJs.SetMuted(_id, value);
		}
	}

	public double Rate
	{
		set
		{
			if (value <= 0)
				return;
			_rate = value;
			if (_id != 0)
				MgMediaJs.SetRate(_id, value);
		}
	}

	public bool Loop
	{
		set
		{
			_loop = value;
			if (_id != 0)
				MgMediaJs.SetLoop(_id, value);
		}
	}

	public bool KeepScreenOn
	{
		set
		{
			_keepScreenOn = value;
			if (_id != 0)
				MgMediaJs.SetKeepScreenOn(_id, value);
		}
	}

	public void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl)
	{
		_nowPlaying = (enabled, title, artist, album, string.IsNullOrEmpty(artworkUrl) ? null : Resolve(artworkUrl));
		if (_id != 0)
			MgMediaJs.SetMediaSession(_id, enabled, title, artist, album, _nowPlaying.Artwork);
	}

	public async Task<bool> EnterPictureInPictureAsync()
	{
		if (_id == 0)
			return false;
		try
		{
			return await MgMediaJs.EnterPictureInPicture(_id);
		}
		catch (JSException)
		{
			return false;
		}
	}

	public async Task ExitPictureInPictureAsync()
	{
		if (_id != 0)
			await MgMediaJs.ExitPictureInPicture(_id);
	}

	void OnEvent(int kind, double value, string? text)
	{
		if (_disposed)
			return;
		switch (kind)
		{
			case WebVideoSource.FrameEvent:
				_video.OnFrame();
				return;
			case WebVideoSource.ReadableEvent:
				_video.SetReadable(value != 0);
				return;
		}

		var e = new MgMediaEvent((MgMediaEventKind)kind, value, text);
		switch (e.Kind)
		{
			case MgMediaEventKind.Opened:
				Duration = TimeSpan.FromSeconds(value);
				UpdateVideoSize();
				break;
			case MgMediaEventKind.Duration:
				Duration = TimeSpan.FromSeconds(value);
				break;
			case MgMediaEventKind.Size:
				UpdateVideoSize();
				break;
			case MgMediaEventKind.Progress:
				Buffered = value;
				break;
			case MgMediaEventKind.Blocked or MgMediaEventKind.Ended or MgMediaEventKind.Error:
				_wantPlay = false;
				break;
		}
		Raise(e);
	}

	void UpdateVideoSize() => SetVideoSize(new RenderSizeI(MgMediaJs.VideoWidth(_id), MgMediaJs.VideoHeight(_id)));

	void SetVideoSize(RenderSizeI size)
	{
		if (size == VideoSize)
			return;
		VideoSize = size;
		if (_id != 0)
			Raise(new MgMediaEvent(MgMediaEventKind.Size));
	}

	void Raise(MgMediaEvent e) => Event?.Invoke(this, e);

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		if (_id != 0)
		{
			s_players.Remove(_id);
			MgMediaJs.DisposePlayer(_id);
			_id = 0;
		}
		_video.Dispose();
	}
}

/// <summary>
/// A player's picture for <see cref="MgVideoView"/>: pulls the &lt;video&gt;'s current frame into whatever the renderer
/// drawing the frame samples (CPU pixels: the page is drawn through Canvas 2D).
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebVideoSource : IMgVideoFrameSource, IDisposable
{
	internal const int FrameEvent = 100;
	internal const int ReadableEvent = 101;

	readonly WebMediaPlayer _player;
	RenderImage? _image;
	byte[]? _pixels;
	long _frame;
	long _cpuFrame = -1;
	RenderSizeI _cpuSize;
	bool _readable = true;
	bool _logged;

	public WebVideoSource(WebMediaPlayer player) => _player = player;

	public event EventHandler? FrameAvailable;
	public event EventHandler? ReadableChanged;

	public RenderSizeI FrameSize => _player.VideoSize;
	public int Rotation => 0;
	public bool IsMirrored { get; init; }
	public bool IsReadable => _readable;

	internal void OnFrame()
	{
		_frame++;
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	internal void SetReadable(bool readable)
	{
		if (_readable == readable)
			return;
		_readable = readable;
		ReadableChanged?.Invoke(this, EventArgs.Empty);
	}

	public RenderImage? AcquireFrame(IMgGpuFrame? gpu, RenderSizeI targetPixels)
	{
		var id = _player.Id;
		if (id == 0 || !_readable)
			return null;
		return AcquirePixels(id, targetPixels);
	}

	RenderImage? AcquirePixels(int id, RenderSizeI target)
	{
		var natural = _player.VideoSize;
		if (natural.Width <= 0 || natural.Height <= 0)
			return null;
		// At the size it's shown (never above the video's own), so the copy costs no more than it must.
		var size = new RenderSizeI(Math.Clamp(target.Width, 1, natural.Width), Math.Clamp(target.Height, 1, natural.Height));
		if (_image is not null && _cpuFrame == _frame && _cpuSize == size)
			return _image;
		var bytes = size.Width * size.Height * 4;
		if (_pixels is null || _pixels.Length != bytes)
			_pixels = new byte[bytes];
		if (!MgMediaJs.FrameToPixels(id, _pixels, size.Width, size.Height))
			return _image;
		var copy = (byte[])_pixels.Clone();
		RenderBitmap.Premultiply(copy);
		var image = RenderImage.FromPixels(size.Width, size.Height, copy);
		Log("CPU pixels");
		_image?.Dispose();
		_image = image;
		_cpuFrame = _frame;
		_cpuSize = size;
		return image;
	}

	void Log(string path)
	{
		if (_logged)
			return;
		_logged = true;
		MgWebJs.Log($"[maui-mg] video: {path}");
	}

	public IMgNativeView? CreateOverlay() => new WebVideoOverlay(_player);

	public void Dispose()
	{
		_image?.Dispose();
		_image = null;
	}
}

/// <summary>The fallback for unreadable sources: the &lt;video&gt; itself, placed over the canvas.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebVideoOverlay : IMgVideoOverlay
{
	readonly WebMediaPlayer _player;

	public WebVideoOverlay(WebMediaPlayer player) => _player = player;

	public MgVideoAspect Aspect { private get; set; }

	public bool Mirror { private get; set; }

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		if (_player.Id == 0)
			return;
		var fit = Aspect switch
		{
			MgVideoAspect.Fill => "cover",
			MgVideoAspect.Stretch => "fill",
			_ => "contain",
		};
		MgMediaJs.PlaceVideo(_player.Id, bounds.X, bounds.Y, bounds.Width, bounds.Height, visible, clip.X, clip.Y, clip.Width, clip.Height, fit, Mirror);
	}

	public void Dispose() => Place(Rect.Zero, Rect.Zero, false);
}
