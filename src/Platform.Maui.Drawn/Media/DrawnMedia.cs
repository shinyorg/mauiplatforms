namespace Microsoft.Maui.Platform.Drawn.Media;

/// <summary>
/// The host's media engines (video players and cameras), on whichever drawn backend the app runs. A backend adapter
/// wraps its backend's own media platform; <see cref="IDrawnPlatform.Media"/> is the app's, or null on a host without one.
/// </summary>
public interface IDrawnMediaPlatform
{
	/// <summary>A new player. Show its picture with a <see cref="DrawnVideoView"/> (<see cref="IDrawnMediaPlayer.Video"/>).</summary>
	IDrawnMediaPlayer CreatePlayer();

	/// <summary>The host's cameras, or null on a host without them.</summary>
	IDrawnCamera? Camera { get; }

	/// <summary>
	/// A JPEG with a 4×5 colour matrix applied (row-major [r g b a offset], offsets in 0..1), as a
	/// <see cref="DrawnVideoView.ColorMatrix"/> shows it, re-encoded at <paramref name="quality"/> (0..1). Null when the
	/// backend can't decode it.
	/// </summary>
	byte[]? ApplyColorMatrix(byte[] jpeg, float[] matrix, double quality);
}

/// <summary>A source of video frames (a player's or a camera's picture), shown by a <see cref="DrawnVideoView"/>.</summary>
/// <remarks>Each backend adapter wraps its backend's own frame source.</remarks>
public interface IDrawnVideoSource
{
	/// <summary>A new frame is ready (raised on whichever thread the host decodes on).</summary>
	event EventHandler? FrameAvailable;
}

/// <summary>What a player can do beyond playing.</summary>
[Flags]
public enum DrawnMediaFeatures
{
	None = 0,
	Volume = 1,
	PlaybackRate = 2,
	BufferProgress = 4,
	PictureInPicture = 8,
	/// <summary>The OS's now-playing info and remote controls, and playback in the background.</summary>
	NowPlaying = 16,
}

/// <summary>Where a <see cref="DrawnMediaSource"/> comes from.</summary>
public enum DrawnMediaSourceKind
{
	Url,
	File,
	AppPackage,
	Bytes,
}

/// <summary>What a player opens.</summary>
public sealed record DrawnMediaSource(DrawnMediaSourceKind Kind, string? Path, byte[]? Bytes = null, string? MimeType = null)
{
	public static DrawnMediaSource FromUrl(string url) => new(DrawnMediaSourceKind.Url, url);

	public static DrawnMediaSource FromFile(string path) => new(DrawnMediaSourceKind.File, path);

	public static DrawnMediaSource FromAppPackage(string path) => new(DrawnMediaSourceKind.AppPackage, path);

	public static DrawnMediaSource FromBytes(byte[] bytes, string? mimeType) => new(DrawnMediaSourceKind.Bytes, null, bytes, mimeType);
}

/// <summary>What a <see cref="DrawnMediaEvent"/> reports.</summary>
public enum DrawnMediaEventKind
{
	Opened,
	Duration,
	Size,
	Playing,
	Paused,
	Buffering,
	Ended,
	/// <summary>Playback was refused until the user interacts (a browser's autoplay rule).</summary>
	Blocked,
	Progress,
	Error,
	/// <summary>Picture in picture started (Value 1) or stopped (Value 0).</summary>
	PictureInPicture,
	RemotePlay,
	RemotePause,
	RemoteStop,
	RemoteSeek,
}

/// <summary>Something a player did.</summary>
public readonly record struct DrawnMediaEvent(DrawnMediaEventKind Kind, double Value = 0, string? Text = null);

/// <summary>A host's video and audio player.</summary>
public interface IDrawnMediaPlayer : IDisposable
{
	/// <summary>The picture, for a <see cref="DrawnVideoView"/>.</summary>
	IDrawnVideoSource Video { get; }

	DrawnMediaFeatures Features { get; }

	void Open(DrawnMediaSource? source);

	void Play();

	void Pause();

	void Stop();

	void Seek(TimeSpan position);

	double Volume { set; }

	bool Muted { set; }

	double Rate { set; }

	bool Loop { set; }

	bool KeepScreenOn { set; }

	TimeSpan Position { get; }

	TimeSpan Duration { get; }

	/// <summary>How much is buffered, 0..1.</summary>
	double Buffered { get; }

	/// <summary>The video's size in pixels (0×0 before it opens or for audio).</summary>
	(int Width, int Height) VideoSize { get; }

	void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl);

	Task<bool> EnterPictureInPictureAsync();

	Task ExitPictureInPictureAsync();

	event EventHandler<DrawnMediaEvent>? Event;
}

/// <summary>Which way a camera faces.</summary>
public enum DrawnCameraFacing
{
	Unknown,
	Front,
	Back,
	External,
}

/// <summary>A camera the host has.</summary>
public sealed record DrawnCameraDevice(string Id, string Name, DrawnCameraFacing Facing, bool IsDefault);

/// <summary>Which camera to open: by id, else by facing.</summary>
public sealed record DrawnCameraRequest(string? DeviceId, DrawnCameraFacing Facing, bool Audio = false);

/// <summary>What an open camera can change.</summary>
public sealed record DrawnCameraControls(double MinZoom, double MaxZoom, bool Torch);

/// <summary>A JPEG still.</summary>
public sealed record DrawnPhoto(byte[] Data, int Width, int Height);

/// <summary>A frame's luminance (one byte a pixel) for analysis (barcodes, motion).</summary>
public sealed record DrawnLumaFrame(byte[] Data, int Width, int Height, int Rotation, bool Mirrored, TimeSpan Timestamp);

/// <summary>A finished recording.</summary>
public sealed record DrawnRecording(byte[] Data, string MimeType, TimeSpan Duration);

/// <summary>A host's cameras.</summary>
public interface IDrawnCamera
{
	Task<bool> RequestPermissionAsync(bool microphone);

	Task<IReadOnlyList<DrawnCameraDevice>> GetDevicesAsync();

	Task<IDrawnCameraSession> OpenAsync(DrawnCameraRequest request, CancellationToken cancellationToken = default);
}

/// <summary>An open camera.</summary>
public interface IDrawnCameraSession : IAsyncDisposable
{
	/// <summary>The preview, for a <see cref="DrawnVideoView"/>.</summary>
	IDrawnVideoSource Video { get; }

	DrawnCameraFacing Facing { get; }

	DrawnCameraControls Controls { get; }

	Task SetZoomAsync(double zoom);

	Task SetTorchAsync(bool on);

	Task<DrawnPhoto> CapturePhotoAsync(double jpegQuality);

	Task StartRecordingAsync(bool audio);

	Task<DrawnRecording> StopRecordingAsync();

	/// <summary>Asks for the next frame's luminance, scaled so its longer side is at most <paramref name="maxSide"/>.</summary>
	bool RequestLuminance(int maxSide);

	event EventHandler<DrawnLumaFrame>? LuminanceReady;

	event EventHandler<string>? Failed;
}
