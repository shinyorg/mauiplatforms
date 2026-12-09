
namespace Microsoft.Maui.Platform.Impeller.Media;

/// <summary>
/// A host's media engines (players now, cameras later), registered by the host with a factory
/// (<c>services.AddSingleton&lt;IImpellerMediaPlatform&gt;(_ =&gt; new WebMediaPlatform())</c>). Control adapters (the Shiny
/// MediaElement, CameraView) resolve it and map their contracts onto it, so they stay platform-neutral.
/// </summary>
public interface IImpellerMediaPlatform
{
	/// <summary>A new player. Its <see cref="IImpellerMediaPlayer.Video"/> feeds a <see cref="ImpellerVideoView"/>.</summary>
	IImpellerMediaPlayer CreatePlayer();

	/// <summary>The host's cameras, or null where it has none.</summary>
	IImpellerCamera? Camera { get; }
}

/// <summary>What a player supports beyond the basics (open, play, pause, stop, seek).</summary>
[Flags]
public enum ImpellerMediaFeatures
{
	None = 0,
	Volume = 1,
	PlaybackRate = 2,
	BufferProgress = 4,
	PictureInPicture = 8,
	/// <summary>Now-playing metadata and the OS's transport controls (Media Session, MPNowPlayingInfoCenter).</summary>
	NowPlaying = 16,
}

public enum ImpellerMediaSourceKind
{
	/// <summary>An absolute or app-relative URL.</summary>
	Url,
	/// <summary>A file in the app's file system.</summary>
	File,
	/// <summary>A file packaged with the app (a MauiAsset).</summary>
	AppPackage,
	/// <summary>Bytes in memory, with a MIME type.</summary>
	Bytes,
}

/// <summary>What a player opens.</summary>
public sealed record ImpellerMediaSource(ImpellerMediaSourceKind Kind, string? Path, byte[]? Bytes = null, string? MimeType = null)
{
	public static ImpellerMediaSource FromUrl(string url) => new(ImpellerMediaSourceKind.Url, url);
	public static ImpellerMediaSource FromFile(string path) => new(ImpellerMediaSourceKind.File, path);
	public static ImpellerMediaSource FromAppPackage(string path) => new(ImpellerMediaSourceKind.AppPackage, path);
	public static ImpellerMediaSource FromBytes(byte[] bytes, string? mimeType) => new(ImpellerMediaSourceKind.Bytes, null, bytes, mimeType);
}

public enum ImpellerMediaEventKind
{
	/// <summary>Metadata loaded: <see cref="ImpellerMediaEvent.Value"/> is the duration in seconds.</summary>
	Opened,
	/// <summary>The duration changed (seconds).</summary>
	Duration,
	/// <summary>The video size changed (<see cref="IImpellerMediaPlayer.VideoSize"/>).</summary>
	Size,
	Playing,
	Paused,
	Buffering,
	Ended,
	/// <summary>Play was refused until the user interacts with the page (autoplay policy).</summary>
	Blocked,
	/// <summary>Buffered fraction (0..1) changed.</summary>
	Progress,
	/// <summary>Playback failed: <see cref="ImpellerMediaEvent.Text"/> says why.</summary>
	Error,
	/// <summary>Picture-in-picture entered (Value 1) or left (0).</summary>
	PictureInPicture,
	RemotePlay,
	RemotePause,
	RemoteStop,
	/// <summary>The OS asked to seek: Value is the position in seconds (the player has already seeked).</summary>
	RemoteSeek,
}

public readonly record struct ImpellerMediaEvent(ImpellerMediaEventKind Kind, double Value = 0, string? Text = null);

/// <summary>A media player engine (a browser video element, AVPlayer, ExoPlayer, ...) in platform-neutral terms.</summary>
public interface IImpellerMediaPlayer : IDisposable
{
	/// <summary>The picture, for a <see cref="ImpellerVideoView"/>. Audio-only media has no frames.</summary>
	IImpellerVideoFrameSource Video { get; }

	ImpellerMediaFeatures Features { get; }

	/// <summary>Opens a source (null closes the current one). Progress arrives as <see cref="Event"/>s.</summary>
	void Open(ImpellerMediaSource? source);

	void Play();
	void Pause();
	/// <summary>Pauses and returns to the start.</summary>
	void Stop();
	void Seek(TimeSpan position);

	double Volume { set; }
	bool Muted { set; }
	double Rate { set; }
	bool Loop { set; }
	/// <summary>Keeps the display awake while playing.</summary>
	bool KeepScreenOn { set; }

	TimeSpan Position { get; }
	TimeSpan Duration { get; }
	double Buffered { get; }
	RenderSizeI VideoSize { get; }

	/// <summary>Publishes now-playing metadata and takes the OS's transport controls (or releases them).</summary>
	void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl);

	Task<bool> EnterPictureInPictureAsync();
	Task ExitPictureInPictureAsync();

	/// <summary>Everything the engine reports, on the UI thread.</summary>
	event EventHandler<ImpellerMediaEvent>? Event;
}

public enum ImpellerCameraFacing
{
	Unknown,
	Front,
	Back,
	External,
}

/// <summary>A camera the host can open.</summary>
public sealed record ImpellerCameraDevice(string Id, string Name, ImpellerCameraFacing Facing, bool IsDefault);

/// <summary>Which camera to open: a device id, or else a facing (Unknown: the default camera).</summary>
public sealed record ImpellerCameraRequest(string? DeviceId, ImpellerCameraFacing Facing, bool Audio = false);

/// <summary>What an open camera can change.</summary>
public sealed record ImpellerCameraControls(double MinZoom, double MaxZoom, bool Torch);

/// <summary>A still: encoded bytes (JPEG) and its size in pixels, never mirrored.</summary>
public sealed record ImpellerPhoto(byte[] Data, int Width, int Height);

/// <summary>
/// One frame's luminance for frame analyzers (barcodes, motion): an 8-bit grey plane, rows packed
/// (<paramref name="Width"/> × <paramref name="Height"/> bytes), downscaled from the camera frame and never mirrored.
/// <paramref name="Rotation"/> is the clockwise turn that makes it upright; <paramref name="Mirrored"/> says whether the
/// preview is shown mirrored (so analyzers report boxes that line up with it); <paramref name="Timestamp"/> is the time
/// since the camera started.
/// </summary>
public sealed record ImpellerLumaFrame(byte[] Data, int Width, int Height, int Rotation, bool Mirrored, TimeSpan Timestamp);

/// <summary>A finished recording: the encoded clip, its MIME type and length.</summary>
public sealed record ImpellerRecording(byte[] Data, string MimeType, TimeSpan Duration);

/// <summary>A host's cameras.</summary>
public interface IImpellerCamera
{
	/// <summary>Asks the user for camera (and microphone) access. True when granted.</summary>
	Task<bool> RequestPermissionAsync(bool microphone);

	Task<IReadOnlyList<ImpellerCameraDevice>> GetDevicesAsync();

	/// <summary>Opens a camera and starts its preview.</summary>
	Task<IImpellerCameraSession> OpenAsync(ImpellerCameraRequest request, CancellationToken cancellationToken = default);
}

/// <summary>An open camera: its preview as a frame source, controls, stills and recordings.</summary>
public interface IImpellerCameraSession : IAsyncDisposable
{
	/// <summary>The preview, for a <see cref="ImpellerVideoView"/>; <see cref="IImpellerVideoFrameSource.IsMirrored"/> says whether to show it mirrored.</summary>
	IImpellerVideoFrameSource Video { get; }

	/// <summary>The facing as opened (Unknown when the platform doesn't say: desktop webcams).</summary>
	ImpellerCameraFacing Facing { get; }

	ImpellerCameraControls Controls { get; }

	Task SetZoomAsync(double zoom);
	Task SetTorchAsync(bool on);

	/// <summary>A JPEG still at the camera's resolution, at <paramref name="jpegQuality"/> (0..1).</summary>
	Task<ImpellerPhoto> CapturePhotoAsync(double jpegQuality);

	Task StartRecordingAsync(bool audio);
	Task<ImpellerRecording> StopRecordingAsync();

	/// <summary>
	/// Asks for the luminance of the next camera frame, downscaled so its longer side is at most
	/// <paramref name="maxSide"/> pixels. The frame arrives once through <see cref="LuminanceReady"/> (on any thread); a
	/// second request before then only updates the size. False when the host can't read frames back.
	/// </summary>
	bool RequestLuminance(int maxSide);

	/// <summary>A frame asked for with <see cref="RequestLuminance"/>; raised on any thread.</summary>
	event EventHandler<ImpellerLumaFrame>? LuminanceReady;

	/// <summary>The camera stopped on its own (unplugged, permission revoked, track ended).</summary>
	event EventHandler<string>? Failed;
}
