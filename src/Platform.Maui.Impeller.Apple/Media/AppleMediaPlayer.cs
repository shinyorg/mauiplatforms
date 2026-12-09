using AVFoundation;
using CoreAnimation;
using CoreFoundation;
using CoreMedia;
using CoreVideo;
using Foundation;
using Microsoft.Maui.Platform.Impeller.Media;

namespace Microsoft.Maui.Platform.Impeller.Apple.Media;

/// <summary>The Apple hosts' media engines: AVPlayer for playback, AVCaptureSession for cameras.</summary>
internal sealed class AppleMediaPlatform : IImpellerMediaPlatform
{
	readonly AppleCamera _camera = new();

	public IImpellerMediaPlayer CreatePlayer() => new AppleMediaPlayer();

	public IImpellerCamera? Camera => _camera;
}

/// <summary>
/// A player on AVPlayer. Frames come from an <see cref="AVPlayerItemVideoOutput"/> (BGRA, Metal-compatible) checked at
/// each refresh of the display the video is drawn on (a display link) while an item is loaded: a new pixel buffer
/// becomes the source's frame and the nodes showing it redraw, so nothing is copied while paused. State comes from
/// key-value observing of the player and the item. Picture-in-picture goes through an AVPlayerLayer on the same player
/// (<see cref="ApplePictureInPicture"/>).
/// </summary>
internal sealed class AppleMediaPlayer : IImpellerMediaPlayer
{
	readonly AVPlayer _player;
	readonly AppleVideoSource _video = new();
	readonly AppleDrawnVideoSource _drawnVideo;
	readonly AppleDisplayLink _frameLink;
	readonly ApplePictureInPicture? _pip;
	readonly List<IDisposable> _playerObservers = [];
	readonly List<IDisposable> _itemObservers = [];
	AVPlayerItem? _item;
	AVPlayerItemVideoOutput? _output;
	string? _tempFile;
	double _rate = 1;
	bool _loop;
	bool _keepScreenOn;
	bool _opened;
	bool _disposed;
	AppleNowPlaying? _nowPlaying;
	IDisposable? _awake;

	public AppleMediaPlayer()
	{
		AppleAudioSession.EnsurePlayback();
		_player = new AVPlayer
		{
			// Looping and the end event are handled here, from the end notification.
			ActionAtItemEnd = AVPlayerActionAtItemEnd.None,
		};
		_playerObservers.Add(_player.AddObserver("timeControlStatus", NSKeyValueObservingOptions.New, _ => OnMain(OnTimeControlStatus)));
		_drawnVideo = new AppleDrawnVideoSource(_video, OnDrawn);
		_frameLink = new AppleDisplayLink(PullFrame);
		if (ApplePictureInPicture.IsSupported)
			_pip = new ApplePictureInPicture(_player, active => Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.PictureInPicture, active ? 1 : 0)));
	}

	public IImpellerVideoFrameSource Video => _drawnVideo;

	public ImpellerMediaFeatures Features => ImpellerMediaFeatures.Volume | ImpellerMediaFeatures.PlaybackRate | ImpellerMediaFeatures.BufferProgress | ImpellerMediaFeatures.NowPlaying
		| (_pip is null ? ImpellerMediaFeatures.None : ImpellerMediaFeatures.PictureInPicture);

	// A node drew the video in a host view: pace frames with that view's display, and keep the PiP layer in its window.
	void OnDrawn(AppleMetalFrame frame)
	{
		if (_disposed)
			return;
		_frameLink.Follow(frame.View);
		_pip?.Attach(frame.View);
	}

	public TimeSpan Position => Seconds(_player.CurrentTime) is var s and > 0 ? TimeSpan.FromSeconds(s) : TimeSpan.Zero;

	public TimeSpan Duration { get; private set; }

	public double Buffered { get; private set; }

	public RenderSizeI VideoSize { get; private set; }

	public event EventHandler<ImpellerMediaEvent>? Event;

	static double Seconds(CMTime time) => time.IsInvalid || time.IsIndefinite || time.IsNegativeInfinity || time.IsPositiveInfinity ? 0 : time.Seconds is var s && double.IsFinite(s) ? s : 0;

	static void OnMain(Action action)
	{
		if (NSThread.IsMain)
			action();
		else
			DispatchQueue.MainQueue.DispatchAsync(action);
	}

	void Raise(ImpellerMediaEvent e)
	{
		if (!_disposed)
			Event?.Invoke(this, e);
	}

	// ---- opening ----------------------------------------------------------------

	public void Open(ImpellerMediaSource? source)
	{
		CloseItem();
		Duration = TimeSpan.Zero;
		Buffered = 0;
		SetVideoSize(RenderSizeI.Empty);
		_video.Clear();
		if (source is null)
			return;

		var url = ResolveUrl(source);
		if (url is null)
		{
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Error, 0, $"Could not find the media '{source.Path}'."));
			return;
		}

		var item = AVPlayerItem.FromUrl(url);
		var output = new AVPlayerItemVideoOutput(new CVPixelBufferAttributes
		{
			PixelFormatType = CVPixelFormatType.CV32BGRA,
			MetalCompatibility = true,
		});
		item.AddOutput(output);
		_item = item;
		_output = output;
		_opened = false;

		_itemObservers.Add(item.AddObserver("status", NSKeyValueObservingOptions.New, _ => OnMain(() => OnStatus(item))));
		_itemObservers.Add(item.AddObserver("duration", NSKeyValueObservingOptions.New, _ => OnMain(() => OnDuration(item))));
		_itemObservers.Add(item.AddObserver("presentationSize", NSKeyValueObservingOptions.New, _ => OnMain(() => OnPresentationSize(item))));
		_itemObservers.Add(item.AddObserver("loadedTimeRanges", NSKeyValueObservingOptions.New, _ => OnMain(() => OnLoadedRanges(item))));
		_itemObservers.Add(AVPlayerItem.Notifications.ObserveDidPlayToEndTime(item, (_, _) => OnMain(() => OnEnded(item))));
		_itemObservers.Add(AVPlayerItem.Notifications.ObserveItemFailedToPlayToEndTime(item, (_, e) => OnMain(() =>
			Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Error, 0, e.Error?.LocalizedDescription ?? "Playback failed.")))));

		_player.ReplaceCurrentItemWithPlayerItem(item);
		StartFrameTimer();
	}

	NSUrl? ResolveUrl(ImpellerMediaSource source)
	{
		switch (source.Kind)
		{
			case ImpellerMediaSourceKind.Url when !string.IsNullOrEmpty(source.Path):
				if (Uri.TryCreate(source.Path, UriKind.Absolute, out var absolute))
					return absolute.IsFile ? NSUrl.FromFilename(absolute.LocalPath) : NSUrl.FromString(absolute.AbsoluteUri);
				// A relative URL is a file packaged with the app, as on the web (served next to index.html).
				return BundleUrl(source.Path);
			case ImpellerMediaSourceKind.AppPackage when !string.IsNullOrEmpty(source.Path):
				return BundleUrl(source.Path);
			case ImpellerMediaSourceKind.File when !string.IsNullOrEmpty(source.Path):
				return File.Exists(source.Path) ? NSUrl.FromFilename(source.Path) : null;
			case ImpellerMediaSourceKind.Bytes when source.Bytes is not null:
				// AVPlayer plays URLs: the bytes go to a temporary file named after their type.
				_tempFile = Path.Combine(Path.GetTempPath(), $"maui-impeller-media-{Guid.NewGuid():N}{ExtensionFor(source.MimeType)}");
				File.WriteAllBytes(_tempFile, source.Bytes);
				return NSUrl.FromFilename(_tempFile);
			default:
				return null;
		}
	}

	/// <summary>A file in the app bundle (MauiAsset, BundleResource), by its path relative to the resources folder.</summary>
	internal static NSUrl? BundleUrl(string path)
	{
		var relative = path.Replace('\\', '/').TrimStart('/');
		var bundle = NSBundle.MainBundle;
		var found = bundle.PathForResource(Path.GetFileNameWithoutExtension(relative), Path.GetExtension(relative).TrimStart('.'), Path.GetDirectoryName(relative));
		if (found is null && bundle.ResourcePath is { } root)
		{
			var candidate = Path.Combine(root, relative);
			found = File.Exists(candidate) ? candidate : null;
		}
		return found is null ? null : NSUrl.FromFilename(found);
	}

	static string ExtensionFor(string? mimeType) => mimeType?.ToLowerInvariant() switch
	{
		"video/quicktime" => ".mov",
		"video/webm" => ".webm",
		"audio/mpeg" => ".mp3",
		"audio/mp4" or "audio/aac" => ".m4a",
		"audio/wav" or "audio/x-wav" => ".wav",
		"audio/flac" => ".flac",
		_ => ".mp4",
	};

	void CloseItem()
	{
		StopFrameTimer();
		foreach (var observer in _itemObservers)
			observer.Dispose();
		_itemObservers.Clear();
		if (_item is { } item)
		{
			if (_output is not null)
				item.RemoveOutput(_output);
			_player.ReplaceCurrentItemWithPlayerItem(null);
			item.Dispose();
		}
		_output?.Dispose();
		_item = null;
		_output = null;
		_opened = false;
		if (_tempFile is not null)
		{
			TryDelete(_tempFile);
			_tempFile = null;
		}
	}

	static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	// ---- frames -------------------------------------------------------------------

	// Checked at the display's refresh rate; a check is a cheap query unless a new frame is due.
	void StartFrameTimer() => _frameLink.Start(null);

	void StopFrameTimer() => _frameLink.Stop();

	void PullFrame()
	{
		if (_output is not { } output || _disposed)
			return;
		var time = output.GetItemTime(CAAnimation.CurrentMediaTime());
		if (!output.HasNewPixelBufferForItemTime(time))
			return;
		var shown = CMTime.Invalid;
		var buffer = output.CopyPixelBuffer(time, ref shown);
		if (buffer is null)
			return;
		_video.SetFrame(buffer);
		var size = new RenderSizeI((int)buffer.Width, (int)buffer.Height);
		if (VideoSize.IsEmpty && !size.IsEmpty)
			SetVideoSize(size);
	}

	// ---- observed state -------------------------------------------------------------

	void OnStatus(AVPlayerItem item)
	{
		if (!ReferenceEquals(item, _item))
			return;
		switch (item.Status)
		{
			case AVPlayerItemStatus.ReadyToPlay when !_opened:
				_opened = true;
				Duration = TimeSpan.FromSeconds(Seconds(item.Duration));
				OnPresentationSize(item);
				Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Opened, Duration.TotalSeconds));
				_nowPlaying?.Update(this);
				break;
			case AVPlayerItemStatus.Failed:
				Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Error, 0, item.Error?.LocalizedDescription ?? "The media could not be opened."));
				break;
		}
	}

	void OnDuration(AVPlayerItem item)
	{
		if (!ReferenceEquals(item, _item))
			return;
		var duration = TimeSpan.FromSeconds(Seconds(item.Duration));
		if (duration == Duration)
			return;
		Duration = duration;
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Duration, duration.TotalSeconds));
	}

	void OnPresentationSize(AVPlayerItem item)
	{
		if (!ReferenceEquals(item, _item))
			return;
		var size = item.PresentationSize;
		SetVideoSize(new RenderSizeI((int)Math.Round(size.Width), (int)Math.Round(size.Height)));
	}

	void SetVideoSize(RenderSizeI size)
	{
		if (size == VideoSize)
			return;
		VideoSize = size;
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Size));
	}

	void OnLoadedRanges(AVPlayerItem item)
	{
		if (!ReferenceEquals(item, _item))
			return;
		var duration = Seconds(item.Duration);
		if (duration <= 0)
			return;
		// The end of the furthest loaded range, as a fraction (what a seek bar's buffer track shows).
		var end = item.LoadedTimeRanges
			.Select(v => v.CMTimeRangeValue)
			.Select(r => Seconds(r.Start) + Seconds(r.Duration))
			.DefaultIfEmpty(0)
			.Max();
		var buffered = Math.Clamp(end / duration, 0, 1);
		if (Math.Abs(buffered - Buffered) < 0.001)
			return;
		Buffered = buffered;
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Progress, buffered));
	}

	void OnTimeControlStatus()
	{
		if (_disposed || _item is null)
			return;
		switch (_player.TimeControlStatus)
		{
			case AVPlayerTimeControlStatus.Playing:
				Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Playing));
				break;
			case AVPlayerTimeControlStatus.Paused:
				Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Paused));
				break;
			case AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate:
				Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Buffering));
				break;
		}
		UpdateAwake();
		_nowPlaying?.Update(this);
	}

	void OnEnded(AVPlayerItem item)
	{
		if (!ReferenceEquals(item, _item))
			return;
		if (_loop)
		{
			_player.Seek(CMTime.Zero, CMTime.Zero, CMTime.Zero);
			_player.Rate = (float)_rate;
			return;
		}
		_player.Pause();
		Raise(new ImpellerMediaEvent(ImpellerMediaEventKind.Ended));
	}

	// ---- transport ------------------------------------------------------------------

	public void Play()
	{
		if (_item is null)
			return;
		// Played to the end: start over, as a browser's video element does.
		if (Duration > TimeSpan.Zero && Position >= Duration - TimeSpan.FromMilliseconds(50))
			_player.Seek(CMTime.Zero, CMTime.Zero, CMTime.Zero);
		_player.Rate = (float)_rate;
	}

	public void Pause() => _player.Pause();

	public void Stop()
	{
		_player.Pause();
		_player.Seek(CMTime.Zero, CMTime.Zero, CMTime.Zero);
	}

	public void Seek(TimeSpan position)
	{
		if (_item is null)
			return;
		var seconds = Math.Max(0, position.TotalSeconds);
		// Exact seeks, so a paused scrub lands on the frame asked for; the output then has a new buffer to show.
		_player.Seek(CMTime.FromSeconds(seconds, 600), CMTime.Zero, CMTime.Zero, _ => OnMain(() => _nowPlaying?.Update(this)));
	}

	public double Volume
	{
		set => _player.Volume = (float)Math.Clamp(value, 0, 1);
	}

	public bool Muted
	{
		set => _player.Muted = value;
	}

	public double Rate
	{
		set
		{
			if (value <= 0)
				return;
			_rate = value;
			if (_player.Rate != 0)
				_player.Rate = (float)value;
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
			UpdateAwake();
		}
	}

	bool IsPlaying => _player.TimeControlStatus != AVPlayerTimeControlStatus.Paused;

	// The display stays on only while playing with KeepScreenOn set.
	void UpdateAwake()
	{
		var want = _keepScreenOn && IsPlaying && !_disposed;
		if (want == (_awake is not null))
			return;
		if (want)
		{
			_awake = AppleScreenAwake.Acquire();
		}
		else
		{
			_awake?.Dispose();
			_awake = null;
		}
	}

	public void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl)
	{
		_nowPlaying?.Dispose();
		_nowPlaying = null;
		if (!enabled)
			return;
		_nowPlaying = new AppleNowPlaying(this, title, artist, album, artworkUrl);
		_nowPlaying.Update(this);
	}

	/// <summary>The OS's transport controls (lock screen, Control Center, media keys): applied, then reported.</summary>
	internal void OnRemote(ImpellerMediaEventKind kind, double value = 0)
	{
		if (kind == ImpellerMediaEventKind.RemoteSeek)
			Seek(TimeSpan.FromSeconds(value));
		Raise(new ImpellerMediaEvent(kind, value));
	}

	internal double CurrentRate => _player.Rate;

	/// <summary>Picture-in-picture, once the video has been drawn in a window (its layer goes there).</summary>
	public Task<bool> EnterPictureInPictureAsync() => _pip is not null && _item is not null ? _pip.EnterAsync() : Task.FromResult(false);

	public Task ExitPictureInPictureAsync() => _pip?.ExitAsync() ?? Task.CompletedTask;

	public void Dispose()
	{
		if (_disposed)
			return;
		_player.Pause();
		_disposed = true;
		_nowPlaying?.Dispose();
		_nowPlaying = null;
		_awake?.Dispose();
		_awake = null;
		CloseItem();
		_pip?.Dispose();
		_frameLink.Dispose();
		foreach (var observer in _playerObservers)
			observer.Dispose();
		_playerObservers.Clear();
		_player.Dispose();
		_video.Dispose();
	}
}
