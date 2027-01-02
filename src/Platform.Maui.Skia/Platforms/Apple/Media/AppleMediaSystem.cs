using Foundation;
using MediaPlayer;
using Microsoft.Maui.Platform.Skia.Media;
#if __IOS__ || __TVOS__
using AVFoundation;
using UIKit;
#else
using AppKit;
#endif

namespace Microsoft.Maui.Platform.Skia.Apple.Media;

/// <summary>The app's audio session (iOS): playback, so media plays with the silent switch on and can take the remote controls.</summary>
internal static class AppleAudioSession
{
	static bool s_configured;

	public static void EnsurePlayback()
	{
		if (s_configured)
			return;
		s_configured = true;
#if __IOS__ || __TVOS__
		// Not mixable: only a non-mixable session receives the lock screen's remote commands. AVPlayer activates it on play.
		AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.Playback.GetConstant()!, out _);
#endif
	}
}

/// <summary>Keeps the display from sleeping while held.</summary>
internal static class AppleScreenAwake
{
#if __IOS__ || __TVOS__
	static int s_count;

	public static IDisposable Acquire()
	{
		s_count++;
		UIApplication.SharedApplication.IdleTimerDisabled = true;
		return new Release(static () =>
		{
			s_count--;
			if (s_count <= 0)
				UIApplication.SharedApplication.IdleTimerDisabled = false;
		});
	}
#else
	public static IDisposable Acquire()
	{
		var activity = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.IdleDisplaySleepDisabled | NSActivityOptions.UserInitiated, "Playing media");
		return new Release(() => NSProcessInfo.ProcessInfo.EndActivity(activity));
	}
#endif

	sealed class Release(Action release) : IDisposable
	{
		Action? _release = release;

		public void Dispose()
		{
			_release?.Invoke();
			_release = null;
		}
	}
}

/// <summary>
/// Now-playing metadata (MPNowPlayingInfoCenter) and the OS's transport controls (MPRemoteCommandCenter: lock screen,
/// Control Center, the Mac's media keys and Now Playing menu) for one player.
/// </summary>
internal sealed class AppleNowPlaying : IDisposable
{
	readonly string? _title;
	readonly string? _artist;
	readonly string? _album;
	readonly List<(MPRemoteCommand Command, NSObject Target)> _targets = [];
	MPMediaItemArtwork? _artwork;
	bool _disposed;

	public AppleNowPlaying(AppleMediaPlayer player, string? title, string? artist, string? album, string? artworkUrl)
	{
		_title = title;
		_artist = artist;
		_album = album;
		var center = MPRemoteCommandCenter.Shared;
		Add(center.PlayCommand, _ => player.OnRemote(SkiaMediaEventKind.RemotePlay));
		Add(center.PauseCommand, _ => player.OnRemote(SkiaMediaEventKind.RemotePause));
		Add(center.StopCommand, _ => player.OnRemote(SkiaMediaEventKind.RemoteStop));
		Add(center.TogglePlayPauseCommand, _ => player.OnRemote(player.CurrentRate != 0 ? SkiaMediaEventKind.RemotePause : SkiaMediaEventKind.RemotePlay));
		Add(center.ChangePlaybackPositionCommand, e =>
		{
			if (e is MPChangePlaybackPositionCommandEvent position)
				player.OnRemote(SkiaMediaEventKind.RemoteSeek, position.PositionTime);
		});
		if (!string.IsNullOrEmpty(artworkUrl))
			_ = LoadArtworkAsync(player, artworkUrl);
	}

	void Add(MPRemoteCommand command, Action<MPRemoteCommandEvent> handler)
	{
		command.Enabled = true;
		var target = command.AddTarget(e =>
		{
			handler(e);
			return MPRemoteCommandHandlerStatus.Success;
		});
		_targets.Add((command, target));
	}

	async Task LoadArtworkAsync(AppleMediaPlayer player, string url)
	{
		try
		{
			byte[] bytes;
			if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile)
			{
				using var http = new HttpClient();
				bytes = await http.GetByteArrayAsync(absolute);
			}
			else
			{
				var path = absolute?.LocalPath ?? AppleMediaPlayer.BundleUrl(url)?.Path;
				if (path is null || !File.Exists(path))
					return;
				bytes = await File.ReadAllBytesAsync(path);
			}
			if (_disposed)
				return;
			using var data = NSData.FromArray(bytes);
#if __IOS__ || __TVOS__
			var image = UIImage.LoadFromData(data);
#else
			var image = new NSImage(data);
#endif
			if (image is null)
				return;
			_artwork = new MPMediaItemArtwork(image.Size, _ => image);
			Update(player);
		}
		catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
		{
			// No artwork: the metadata still shows.
		}
	}

	public void Update(AppleMediaPlayer player)
	{
		if (_disposed)
			return;
		var info = new MPNowPlayingInfo
		{
			Title = _title,
			Artist = _artist,
			AlbumTitle = _album,
			PlaybackDuration = player.Duration.TotalSeconds,
			ElapsedPlaybackTime = player.Position.TotalSeconds,
			PlaybackRate = player.CurrentRate,
			Artwork = _artwork,
		};
		MPNowPlayingInfoCenter.DefaultCenter.NowPlaying = info;
#if !__IOS__ && !__TVOS__
		MPNowPlayingInfoCenter.DefaultCenter.PlaybackState = player.CurrentRate != 0 ? MPNowPlayingPlaybackState.Playing : MPNowPlayingPlaybackState.Paused;
#endif
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		foreach (var (command, target) in _targets)
			command.RemoveTarget(target);
		_targets.Clear();
		MPNowPlayingInfoCenter.DefaultCenter.NowPlaying = new MPNowPlayingInfo();
	}
}
