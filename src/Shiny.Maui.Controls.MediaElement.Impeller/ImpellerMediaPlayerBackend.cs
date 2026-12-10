using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Media;
using Shiny.Controls.Analysis;
using Shiny.Controls.Media;

namespace Shiny.Maui.Controls.Media.Impeller;

/// <summary>
/// The Shiny <see cref="IMediaPlayerBackend"/> over the host's <see cref="IImpellerMediaPlayer"/>. The picture goes to the
/// <see cref="ImpellerVideoView"/> of whichever <see cref="MediaSurface"/> is current (<see cref="SetOutput"/>), so going
/// fullscreen re-points the same player at the modal page's surface and playback never re-buffers.
/// </summary>
public sealed class ImpellerMediaPlayerBackend : IMediaPlayerBackend
{
	readonly IImpellerMediaPlayer? _player;
	ImpellerVideoView? _output;
	MediaAspect _aspect = MediaAspect.AspectFit;
	bool _disposed;
	// Stop() pauses, which reports Paused; without this the state would read Paused instead of Stopped.
	bool _stopping;

	public ImpellerMediaPlayerBackend()
	{
		_player = ResolvePlatform()?.CreatePlayer();
		if (_player is not null)
			_player.Event += OnEvent;
	}

	/// <summary>The host's media platform, from the running app's services (a lookup: nothing is activated by type).</summary>
	internal static IImpellerMediaPlatform? ResolvePlatform()
		=> IPlatformApplication.Current?.Services.GetService<IImpellerMediaPlatform>();

	public MediaPlaybackCapabilities Capabilities
	{
		get
		{
			var features = _player?.Features ?? ImpellerMediaFeatures.None;
			var caps = MediaPlaybackCapabilities.None;
			if (features.HasFlag(ImpellerMediaFeatures.Volume))
				caps |= MediaPlaybackCapabilities.Volume;
			if (features.HasFlag(ImpellerMediaFeatures.PlaybackRate))
				caps |= MediaPlaybackCapabilities.PlaybackRate;
			if (features.HasFlag(ImpellerMediaFeatures.BufferProgress))
				caps |= MediaPlaybackCapabilities.BufferProgress;
			if (features.HasFlag(ImpellerMediaFeatures.PictureInPicture))
				caps |= MediaPlaybackCapabilities.PictureInPicture;
			if (features.HasFlag(ImpellerMediaFeatures.NowPlaying))
				caps |= MediaPlaybackCapabilities.BackgroundAudio;
			return caps;
		}
	}

	public MediaElementState State { get; private set; } = MediaElementState.None;

	public TimeSpan Position => _player?.Position ?? TimeSpan.Zero;

	public TimeSpan Duration => _player?.Duration ?? TimeSpan.Zero;

	public double BufferedProgress => _player?.Buffered ?? 0;

	public Size VideoSize => _player is { VideoSize: var size } ? new Size(size.Width, size.Height) : Size.Zero;

	public bool IsPictureInPictureActive { get; private set; }

	public event EventHandler<MediaElementState>? StateChanged;
	public event EventHandler? MediaOpened;
	public event EventHandler? VideoSizeChanged;
	public event EventHandler? MediaEnded;
	public event EventHandler<MediaFailure>? Failed;
	public event EventHandler<bool>? PictureInPictureChanged;
	public event EventHandler<MediaRemoteCommand>? RemoteCommandReceived;

	/// <summary>Shows the picture in <paramref name="nativeView"/> (a surface's <see cref="ImpellerVideoView"/>), or nowhere for null.</summary>
	public void SetOutput(object? nativeView)
	{
		var node = nativeView as ImpellerVideoView;
		if (ReferenceEquals(node, _output))
			return;
		if (_output is not null && ReferenceEquals(_output.Source, _player?.Video))
			_output.Source = null;
		_output = node;
		if (node is null)
			return;
		node.Aspect = ToAspect(_aspect);
		node.Source = _player?.Video;
	}

	static ImpellerVideoAspect ToAspect(MediaAspect aspect) => aspect switch
	{
		MediaAspect.AspectFill => ImpellerVideoAspect.Fill,
		MediaAspect.Fill => ImpellerVideoAspect.Stretch,
		_ => ImpellerVideoAspect.Fit,
	};

	public Task OpenAsync(MediaSource? source, CancellationToken ct = default)
	{
		_stopping = false;
		if (_player is null)
		{
			RaiseFailed(new MediaFailure("No media player on this host (it registers no IImpellerMediaPlatform).", null));
			return Task.CompletedTask;
		}
		if (source is null)
		{
			_player.Open(null);
			SetState(MediaElementState.None);
			return Task.CompletedTask;
		}

		var skiaSource = source switch
		{
			UriMediaSource { Uri: { } uri } => ImpellerMediaSource.FromUrl(uri.OriginalString),
			ResourceMediaSource { Path: { Length: > 0 } path } => ImpellerMediaSource.FromAppPackage(path),
			FileMediaSource { Path: { Length: > 0 } path } => ImpellerMediaSource.FromFile(path),
			_ => null,
		};
		if (skiaSource is null)
		{
			RaiseFailed(new MediaFailure($"Could not resolve media source '{source}'", null));
			return Task.CompletedTask;
		}

		SetState(MediaElementState.Opening);
		try
		{
			_player.Open(skiaSource);
		}
		catch (Exception ex)
		{
			RaiseFailed(new MediaFailure($"Could not open media source '{source}'", ex));
		}
		VideoSizeChanged?.Invoke(this, EventArgs.Empty);
		return Task.CompletedTask;
	}

	public void Play()
	{
		_stopping = false;
		_player?.Play();
	}

	public void Pause() => _player?.Pause();

	public void Stop()
	{
		_stopping = true;
		_player?.Stop();
		SetState(MediaElementState.Stopped);
	}

	public void Seek(TimeSpan position) => _player?.Seek(position);

	public void SetVolume(double volume)
	{
		if (_player is not null)
			_player.Volume = volume;
	}

	public void SetMuted(bool muted)
	{
		if (_player is not null)
			_player.Muted = muted;
	}

	public void SetRate(double rate)
	{
		if (_player is not null)
			_player.Rate = rate;
	}

	public void SetLooping(bool looping)
	{
		if (_player is not null)
			_player.Loop = looping;
	}

	public void SetAspect(MediaAspect aspect)
	{
		_aspect = aspect;
		if (_output is not null)
			_output.Aspect = ToAspect(aspect);
	}

	public void SetKeepScreenOn(bool keepOn)
	{
		if (_player is not null)
			_player.KeepScreenOn = keepOn;
	}

	public void SetBackgroundPlayback(bool enabled, MediaMetadata? metadata)
		=> _player?.SetNowPlaying(enabled, metadata?.Title, metadata?.Artist, metadata?.Album, metadata?.ArtworkUri);

	public Task<bool> TryEnterPictureInPictureAsync() => _player?.EnterPictureInPictureAsync() ?? Task.FromResult(false);

	public Task ExitPictureInPictureAsync() => _player?.ExitPictureInPictureAsync() ?? Task.CompletedTask;

	// Frame and audio analysis are M6 in docs/skia/media-camera-plan.md; the capabilities don't claim them.
	public void SetAnalysisSink(IMediaAnalysisSink? sink)
	{
	}

	public IAsyncEnumerable<AudioFrame> DecodeAudio(MediaSource source, AudioAnalysisFormat format, CancellationToken ct = default)
		=> throw new NotSupportedException("Decoding audio isn't supported on the Impeller backend yet.");

	void OnEvent(object? sender, ImpellerMediaEvent e)
	{
		if (_disposed)
			return;
		switch (e.Kind)
		{
			case ImpellerMediaEventKind.Opened:
				if (State is MediaElementState.Opening or MediaElementState.Buffering)
					SetState(MediaElementState.Paused);
				MediaOpened?.Invoke(this, EventArgs.Empty);
				break;
			case ImpellerMediaEventKind.Size:
				VideoSizeChanged?.Invoke(this, EventArgs.Empty);
				break;
			case ImpellerMediaEventKind.Playing:
				_stopping = false;
				SetState(MediaElementState.Playing);
				break;
			case ImpellerMediaEventKind.Paused:
				SetState(_stopping ? MediaElementState.Stopped : MediaElementState.Paused);
				break;
			case ImpellerMediaEventKind.Blocked:
				// Autoplay refused until the user interacts with the page: the transport bar offers play again.
				if (State is not MediaElementState.Failed)
					SetState(MediaElementState.Paused);
				break;
			case ImpellerMediaEventKind.Buffering:
				if (State is not (MediaElementState.Opening or MediaElementState.Stopped))
					SetState(MediaElementState.Buffering);
				break;
			case ImpellerMediaEventKind.Ended:
				SetState(MediaElementState.Paused);
				MediaEnded?.Invoke(this, EventArgs.Empty);
				break;
			case ImpellerMediaEventKind.Error:
				RaiseFailed(new MediaFailure(e.Text ?? "Playback failed", null));
				break;
			case ImpellerMediaEventKind.PictureInPicture:
				IsPictureInPictureActive = e.Value != 0;
				PictureInPictureChanged?.Invoke(this, IsPictureInPictureActive);
				break;
			// The OS's transport controls replace the browser's defaults: apply them, then tell the control.
			case ImpellerMediaEventKind.RemotePlay:
				Play();
				RemoteCommandReceived?.Invoke(this, MediaRemoteCommand.Play);
				break;
			case ImpellerMediaEventKind.RemotePause:
				Pause();
				RemoteCommandReceived?.Invoke(this, MediaRemoteCommand.Pause);
				break;
			case ImpellerMediaEventKind.RemoteStop:
				Stop();
				RemoteCommandReceived?.Invoke(this, MediaRemoteCommand.Stop);
				break;
			case ImpellerMediaEventKind.RemoteSeek:
				RemoteCommandReceived?.Invoke(this, MediaRemoteCommand.Seek);
				break;
		}
	}

	void SetState(MediaElementState state)
	{
		if (State == state)
			return;
		State = state;
		StateChanged?.Invoke(this, state);
	}

	void RaiseFailed(MediaFailure failure)
	{
		if (State == MediaElementState.Failed)
			return;
		State = MediaElementState.Failed;
		StateChanged?.Invoke(this, MediaElementState.Failed);
		Failed?.Invoke(this, failure);
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		SetOutput(null);
		if (_player is not null)
		{
			_player.Event -= OnEvent;
			_player.Dispose();
		}
	}
}

/// <summary>A <see cref="MediaSurface"/> as a <see cref="ImpellerVideoView"/> the backend draws its picture into.</summary>
public class ImpellerMediaSurfaceHandler : Microsoft.Maui.Platform.Impeller.Handlers.ImpellerViewHandler<MediaSurface, ImpellerVideoView>
{
	public static IPropertyMapper<MediaSurface, ImpellerMediaSurfaceHandler> Mapper =
		new PropertyMapper<MediaSurface, ImpellerMediaSurfaceHandler>(Microsoft.Maui.Platform.Impeller.Handlers.ImpellerViewHandler.ViewMapper);

	public ImpellerMediaSurfaceHandler() : base(Mapper)
	{
	}

	protected override ImpellerVideoView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerVideoView platformView)
	{
		base.ConnectHandler(platformView);
		AttachOutput(VirtualView, platformView);
	}

	protected override void DisconnectHandler(ImpellerVideoView platformView)
	{
		if (CurrentView is { } surface)
			DetachOutput(surface);
		platformView.Source = null;
		base.DisconnectHandler(platformView);
	}

	// A video surface has no natural size: it takes what the layout offers.
	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 180);

	// MediaSurface's binding hooks are internal to the package. UnsafeAccessor binds them at compile time: no
	// reflection, trim and AOT safe.
	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "AttachOutput")]
	static extern void AttachOutput(MediaSurface surface, object nativeView);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "DetachOutput")]
	static extern void DetachOutput(MediaSurface surface);
}
