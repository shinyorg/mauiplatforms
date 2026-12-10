using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Media;
using Microsoft.Maui.Platform.Impeller.Web.Interop;

namespace Microsoft.Maui.Platform.Impeller.Web.Media;

/// <summary>The browser's media engines: players built on parked &lt;video&gt; elements.</summary>
[SupportedOSPlatform("browser")]
public sealed class WebMediaPlatform : IImpellerMediaPlatform
{
	readonly WebCamera _camera = new();

	public IImpellerMediaPlayer CreatePlayer() => new WebMediaPlayer();

	public IImpellerCamera? Camera => _camera;
}

/// <summary>
/// A player on a &lt;video&gt; element (maui-impeller-media.js). The script loads on first use; until then everything asked of
/// the player is kept here and replayed once the element exists, so a page built at startup works as normal.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class WebMediaPlayer : IImpellerMediaPlayer
{
	static readonly Dictionary<int, WebMediaPlayer> s_players = new();
	static string? s_baseUri;

	readonly WebVideoSource _video;
	int _id;
	bool _disposed;

	// Desired state, replayed onto the element once the module has loaded.
	ImpellerMediaSource? _source;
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
		if (ImpellerMediaJs.IsLoaded)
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
			await ImpellerMediaJs.EnsureLoadedAsync();
		}
		catch (Exception ex)
		{
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Error, 0, "The media script could not be loaded: " + ex.Message));
			return;
		}
		if (!_disposed)
			Create();
	}

	void Create()
	{
		_id = ImpellerMediaJs.CreatePlayer();
		s_players[_id] = this;
		ImpellerMediaJs.SetVolume(_id, _volume);
		ImpellerMediaJs.SetMuted(_id, _muted);
		ImpellerMediaJs.SetRate(_id, _rate);
		ImpellerMediaJs.SetLoop(_id, _loop);
		ImpellerMediaJs.SetKeepScreenOn(_id, _keepScreenOn);
		if (_hasSource)
			ApplySource();
		if (_nowPlaying.Enabled)
			ImpellerMediaJs.SetMediaSession(_id, true, _nowPlaying.Title, _nowPlaying.Artist, _nowPlaying.Album, _nowPlaying.Artwork);
		if (_wantPlay)
			ImpellerMediaJs.Play(_id);
	}

	internal static void Dispatch(int id, int kind, double value, string? text)
	{
		if (s_players.TryGetValue(id, out var player))
			player.OnEvent(kind, value, text);
	}

	public IImpellerVideoFrameSource Video => _video;

	public ImpellerMediaFeatures Features
	{
		get
		{
			var features = ImpellerMediaFeatures.Volume | ImpellerMediaFeatures.PlaybackRate | ImpellerMediaFeatures.BufferProgress;
			if (ImpellerMediaJs.IsLoaded && ImpellerMediaJs.SupportsPictureInPicture())
				features |= ImpellerMediaFeatures.PictureInPicture;
			if (ImpellerMediaJs.IsLoaded && ImpellerMediaJs.SupportsMediaSession())
				features |= ImpellerMediaFeatures.NowPlaying;
			return features;
		}
	}

	public TimeSpan Position => _id == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(ImpellerMediaJs.CurrentTime(_id));

	public TimeSpan Duration { get; private set; }

	public double Buffered { get; private set; }

	public RenderSizeI VideoSize { get; private set; }

	public event EventHandler<ImpellerMediaEvent>? Event;

	public void Open(ImpellerMediaSource? source)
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
			case ImpellerMediaSourceKind.Url or ImpellerMediaSourceKind.AppPackage when !string.IsNullOrEmpty(source.Path):
				// MauiAssets are served from the app's root, next to index.html.
				ImpellerMediaJs.SetSource(_id, Resolve(source.Path.Replace('\\', '/')));
				break;
			case ImpellerMediaSourceKind.File when !string.IsNullOrEmpty(source.Path):
				// The wasm file system is in memory and the browser can't see it: hand the bytes over as a blob URL.
				ImpellerMediaJs.SetBytesSource(_id, File.ReadAllBytes(source.Path), MimeFor(source.Path));
				break;
			case ImpellerMediaSourceKind.Bytes when source.Bytes is not null:
				ImpellerMediaJs.SetBytesSource(_id, source.Bytes, source.MimeType);
				break;
			default:
				ImpellerMediaJs.SetSource(_id, null);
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
			ImpellerMediaJs.Play(_id);
	}

	public void Pause()
	{
		_wantPlay = false;
		if (_id != 0)
			ImpellerMediaJs.Pause(_id);
	}

	public void Stop()
	{
		_wantPlay = false;
		if (_id != 0)
			ImpellerMediaJs.Stop(_id);
	}

	public void Seek(TimeSpan position)
	{
		if (_id != 0)
			ImpellerMediaJs.Seek(_id, position.TotalSeconds);
	}

	public double Volume
	{
		set
		{
			_volume = Math.Clamp(value, 0, 1);
			if (_id != 0)
				ImpellerMediaJs.SetVolume(_id, _volume);
		}
	}

	public bool Muted
	{
		set
		{
			_muted = value;
			if (_id != 0)
				ImpellerMediaJs.SetMuted(_id, value);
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
				ImpellerMediaJs.SetRate(_id, value);
		}
	}

	public bool Loop
	{
		set
		{
			_loop = value;
			if (_id != 0)
				ImpellerMediaJs.SetLoop(_id, value);
		}
	}

	public bool KeepScreenOn
	{
		set
		{
			_keepScreenOn = value;
			if (_id != 0)
				ImpellerMediaJs.SetKeepScreenOn(_id, value);
		}
	}

	public void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl)
	{
		_nowPlaying = (enabled, title, artist, album, string.IsNullOrEmpty(artworkUrl) ? null : Resolve(artworkUrl));
		if (_id != 0)
			ImpellerMediaJs.SetMediaSession(_id, enabled, title, artist, album, _nowPlaying.Artwork);
	}

	public async Task<bool> EnterPictureInPictureAsync()
	{
		if (_id == 0)
			return false;
		try
		{
			return await ImpellerMediaJs.EnterPictureInPicture(_id);
		}
		catch (JSException)
		{
			return false;
		}
	}

	public async Task ExitPictureInPictureAsync()
	{
		if (_id != 0)
			await ImpellerMediaJs.ExitPictureInPicture(_id);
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

		var e = new ImpellerMediaEvent((ImpellerMediaEventKind)kind, value, text);
		switch (e.Kind)
		{
			case ImpellerMediaEventKind.Opened:
				Duration = TimeSpan.FromSeconds(value);
				UpdateVideoSize();
				break;
			case ImpellerMediaEventKind.Duration:
				Duration = TimeSpan.FromSeconds(value);
				break;
			case ImpellerMediaEventKind.Size:
				UpdateVideoSize();
				break;
			case ImpellerMediaEventKind.Progress:
				Buffered = value;
				break;
			case ImpellerMediaEventKind.Blocked or ImpellerMediaEventKind.Ended or ImpellerMediaEventKind.Error:
				_wantPlay = false;
				break;
		}
		Raise(e);
	}

	void UpdateVideoSize() => SetVideoSize(new RenderSizeI(ImpellerMediaJs.VideoWidth(_id), ImpellerMediaJs.VideoHeight(_id)));

	void SetVideoSize(RenderSizeI size)
	{
		if (size == VideoSize)
			return;
		VideoSize = size;
		if (_id != 0)
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Size));
	}

	void Raise(ImpellerMediaEvent e) => Event?.Invoke(this, e);

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		if (_id != 0)
		{
			s_players.Remove(_id);
			ImpellerMediaJs.DisposePlayer(_id);
			_id = 0;
		}
		_video.Dispose();
	}
}

/// <summary>
/// A player's picture for <see cref="ImpellerVideoView"/>: pulls the &lt;video&gt;'s current frame into whatever the renderer
/// drawing the frame samples (a Dawn texture for Graphite, a GL texture for Ganesh, CPU pixels otherwise).
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebVideoSource : IImpellerVideoFrameSource, IDisposable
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
	bool _textureFailed;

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

	public RenderImage? AcquireFrame(IImpellerGpuFrame? gpu, RenderSizeI targetPixels)
	{
		var id = _player.Id;
		if (id == 0 || !_readable)
			return null;
		var kind = gpu?.TextureKind;
		var image = !_textureFailed && gpu is not null && kind is ImpellerExternalTextureKind.Dawn or ImpellerExternalTextureKind.Gl
			? AcquireTexture(gpu, id)
			: null;
		// A renderer that can't wrap the module's textures (WebGL2: Impeller would delete a texture it adopts) takes the
		// pixel path from then on, so the picture still shows.
		return image ?? AcquirePixels(id, targetPixels);
	}

	RenderImage? AcquireTexture(IImpellerGpuFrame gpu, int id)
	{
		var dawn = gpu.TextureKind == ImpellerExternalTextureKind.Dawn;
		var handle = dawn ? ImpellerMediaJs.FrameToDawn(id) : ImpellerMediaJs.FrameToGl(id);
		if (handle <= 0)
			return null;
		var texture = new ImpellerExternalTexture(gpu.TextureKind, handle, ImpellerMediaJs.FrameWidth(id), ImpellerMediaJs.FrameHeight(id));
		var image = gpu.Wrap(texture);
		if (image is null)
		{
			_textureFailed = true;
			return null;
		}
		Log($"{gpu.TextureKind} texture");
		// The previous frame's image was submitted with that frame: done with it.
		_image?.Dispose();
		_image = image;
		return image;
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
		if (!ImpellerMediaJs.FrameToPixels(id, _pixels, size.Width, size.Height))
			return _image;
		// A copy per frame (the texture reads it on upload), premultiplied as textures are.
		var pixels = (byte[])_pixels.Clone();
		RenderBitmap.Premultiply(pixels);
		var image = RenderImage.FromPixels(size.Width, size.Height, pixels);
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
		ImpellerWebJs.Log($"[maui-impeller] video: {path}");
	}

	public IImpellerNativeView? CreateOverlay() => new WebVideoOverlay(_player);

	public void Dispose()
	{
		_image?.Dispose();
		_image = null;
	}
}

/// <summary>The fallback for unreadable sources: the &lt;video&gt; itself, placed over the canvas.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebVideoOverlay : IImpellerVideoOverlay
{
	readonly WebMediaPlayer _player;

	public WebVideoOverlay(WebMediaPlayer player) => _player = player;

	public ImpellerVideoAspect Aspect { private get; set; }

	public bool Mirror { private get; set; }

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		if (_player.Id == 0)
			return;
		var fit = Aspect switch
		{
			ImpellerVideoAspect.Fill => "cover",
			ImpellerVideoAspect.Stretch => "fill",
			_ => "contain",
		};
		ImpellerMediaJs.PlaceVideo(_player.Id, bounds.X, bounds.Y, bounds.Width, bounds.Height, visible, clip.X, clip.Y, clip.Width, clip.Height, fit, Mirror);
	}

	public void Dispose() => Place(Rect.Zero, Rect.Zero, false);
}
