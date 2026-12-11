using AVFoundation;
using CoreGraphics;
using Foundation;
using MediaPlayer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>The kind of media playing.</summary>
public enum NowPlayingMediaType
{
    Video,
    Audio,
}

/// <summary>What is playing: shown by the system Now Playing view (the TV button's Control Center) and used by Siri.</summary>
public sealed record NowPlayingInfo
{
    public required string Title { get; init; }

    /// <summary>The artist, or the show for an episode.</summary>
    public string? Artist { get; init; }

    /// <summary>The album, or the series / season ("Orbital · Season 1").</summary>
    public string? Series { get; init; }

    /// <summary>Artwork: a URL, file or bundle image, loaded through <see cref="ITvImageLoader"/>.</summary>
    public string? ArtworkUrl { get; init; }

    public TimeSpan? Duration { get; init; }
    public TimeSpan Elapsed { get; init; }

    /// <summary>1 while playing, 0 while paused (the system extrapolates the position from it).</summary>
    public double Rate { get; init; } = 1;

    /// <summary>A live stream: no duration or scrubbing.</summary>
    public bool IsLiveStream { get; init; }

    public NowPlayingMediaType MediaType { get; init; } = NowPlayingMediaType.Video;
}

/// <summary>The system remote commands (Siri Remote, Control Center, Siri, other devices' remotes).</summary>
public enum NowPlayingCommand
{
    Play,
    Pause,
    TogglePlayPause,
    Stop,
    SkipForward,
    SkipBackward,

    /// <summary>Scrub to a position (<see cref="NowPlayingCommandEventArgs.Position"/>).</summary>
    Seek,

    NextTrack,
    PreviousTrack,
}

/// <summary>A remote command arrived.</summary>
public sealed class NowPlayingCommandEventArgs(NowPlayingCommand command, TimeSpan? interval = null, TimeSpan? position = null) : EventArgs
{
    public NowPlayingCommand Command { get; } = command;

    /// <summary>How far to skip, for <see cref="NowPlayingCommand.SkipForward"/> / <see cref="NowPlayingCommand.SkipBackward"/>.</summary>
    public TimeSpan? Interval { get; } = interval;

    /// <summary>Where to go, for <see cref="NowPlayingCommand.Seek"/>.</summary>
    public TimeSpan? Position { get; } = position;

    /// <summary>Set false when the command can't be carried out (the system then reports a failure).</summary>
    public bool Handled { get; set; } = true;
}

/// <summary>
/// Makes the system Now Playing view, Control Center and Siri ("pause", "skip ahead 30 seconds") work for the app:
/// publishes <c>MPNowPlayingInfoCenter</c> info and routes <c>MPRemoteCommandCenter</c> commands to events and handlers.
/// </summary>
/// <remarks>
/// tvOS only shows an app as Now Playing while it plays media through an active audio session (AVPlayer does this).
/// An app with its own player has that already; one without (a demo, or video drawn some other way) can turn on
/// <see cref="KeepsAudioSessionActive"/>.
/// </remarks>
public interface INowPlayingService
{
    /// <summary>
    /// While info is published, keeps a playback <c>AVAudioSession</c> active and plays a silent, looping
    /// <c>AVPlayer</c> item (paused with the rate) in an active <c>MPNowPlayingSession</c>, so tvOS treats the app as
    /// the Now Playing app (the Control Center tile, and Play/Pause on the remote from anywhere) without a player of
    /// its own. The info and the remote commands then go through that session. Off by default: an app that plays
    /// its own media doesn't need it. tvOS shows the Control Center tile for audio only
    /// (<see cref="NowPlayingMediaType.Audio"/>): a video is expected to be on screen.
    /// </summary>
    bool KeepsAudioSessionActive { get; set; }

    /// <summary>Whether the silent session is running now (see <see cref="KeepsAudioSessionActive"/>).</summary>
    bool IsAudioSessionActive { get; }

    /// <summary>What was published last, or null.</summary>
    NowPlayingInfo? Current { get; }

    /// <summary>Publishes <paramref name="info"/> (the artwork follows when it has loaded) and turns on the remote commands.</summary>
    Task SetAsync(NowPlayingInfo info, CancellationToken cancellationToken = default);

    /// <summary>Updates the position and rate only: call it on play, pause and seek (not every frame).</summary>
    void UpdatePlayback(TimeSpan elapsed, double rate);

    /// <summary>Removes the Now Playing info and turns the remote commands off.</summary>
    void Clear();

    /// <summary>The commands offered to the system (the others are greyed out). Default: everything.</summary>
    IReadOnlySet<NowPlayingCommand> EnabledCommands { get; set; }

    /// <summary>The skip forward / back step offered to the system (default 10 seconds).</summary>
    TimeSpan SkipInterval { get; set; }

    /// <summary>Every remote command, after the registered handlers have run.</summary>
    event EventHandler<NowPlayingCommandEventArgs>? CommandReceived;

    /// <summary>Runs <paramref name="handler"/> for <paramref name="command"/>; dispose the result to remove it.</summary>
    IDisposable Handle(NowPlayingCommand command, Action<NowPlayingCommandEventArgs> handler);
}

/// <summary>The default <see cref="INowPlayingService"/>, on <c>MPNowPlayingInfoCenter</c> and <c>MPRemoteCommandCenter</c>.</summary>
public class NowPlayingService(ITvImageLoader imageLoader) : INowPlayingService
{
    static readonly NowPlayingCommand[] AllCommands = Enum.GetValues<NowPlayingCommand>();

    readonly Dictionary<NowPlayingCommand, List<Action<NowPlayingCommandEventArgs>>> handlers = [];
    readonly List<(MPRemoteCommand Command, NSObject Token)> targets = [];
    IReadOnlySet<NowPlayingCommand> enabled = new HashSet<NowPlayingCommand>(AllCommands);
    TimeSpan skipInterval = TimeSpan.FromSeconds(10);
    MPMediaItemArtwork? artwork;
    string? artworkSource;
    int version;

    public NowPlayingInfo? Current { get; private set; }

    public event EventHandler<NowPlayingCommandEventArgs>? CommandReceived;

    bool keepsSession;
    AVQueuePlayer? silentPlayer;
    AVPlayerLooper? silentLooper;
    MPNowPlayingSession? session;

    /// <summary>Where the info goes: the silent session's center while it runs, otherwise the default one.</summary>
    public MPNowPlayingInfoCenter InfoCenter => session?.NowPlayingInfoCenter ?? MPNowPlayingInfoCenter.DefaultCenter;

    MPRemoteCommandCenter Commands => session?.RemoteCommandCenter ?? MPRemoteCommandCenter.Shared;

    public bool KeepsAudioSessionActive
    {
        get => keepsSession;
        set
        {
            keepsSession = value;
            if (value && Current != null)
                StartSession();
            else if (!value)
                StopSession();
        }
    }

    public bool IsAudioSessionActive => silentPlayer != null;

    public IReadOnlySet<NowPlayingCommand> EnabledCommands
    {
        get => enabled;
        set
        {
            enabled = value ?? new HashSet<NowPlayingCommand>();
            if (targets.Count > 0)
                ApplyEnabled();
        }
    }

    public TimeSpan SkipInterval
    {
        get => skipInterval;
        set
        {
            skipInterval = value;
            var center = Commands;
            center.SkipForwardCommand.PreferredIntervals = [value.TotalSeconds];
            center.SkipBackwardCommand.PreferredIntervals = [value.TotalSeconds];
        }
    }

    public async Task SetAsync(NowPlayingInfo info, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(info);
        var token = ++version;
        Current = info;
        AttachCommands();
        if (keepsSession)
            StartSession();

        if (!string.Equals(artworkSource, info.ArtworkUrl, StringComparison.Ordinal))
        {
            artworkSource = info.ArtworkUrl;
            artwork = ArtworkFrom(info.ArtworkUrl == null ? null : imageLoader.GetCached(info.ArtworkUrl));
        }
        Publish();

        if (artwork != null || info.ArtworkUrl == null)
            return;

        var image = await imageLoader.LoadAsync(info.ArtworkUrl, cancellationToken);
        // a newer SetAsync (or Clear) wins
        if (token != version || image == null)
            return;
        artwork = ArtworkFrom(image);
        Publish();
    }

    public void UpdatePlayback(TimeSpan elapsed, double rate)
    {
        if (Current == null)
            return;
        Current = Current with { Elapsed = elapsed, Rate = rate };
        Publish();
        SyncSilentRate();
    }

    public void Clear()
    {
        version++;
        Current = null;
        artwork = null;
        artworkSource = null;
        InfoCenter.NowPlaying = new MPNowPlayingInfo();
        DetachCommands();
        StopSession();
    }

    // ── The silent session ─────────────────────────────────────────────

    void StartSession()
    {
        if (silentPlayer == null)
        {
            var audio = AVAudioSession.SharedInstance();
            // long-form playback is what makes the system offer the app as Now Playing
            audio.SetCategory(AVAudioSessionCategory.Playback.GetConstant()!, AVAudioSessionMode.MoviePlayback.GetConstant()!,
                AVAudioSessionRouteSharingPolicy.LongFormAudio, 0, out var category);
            if (category != null)
                Console.Error.WriteLine($"[NowPlaying] audio session category: {category.LocalizedDescription}");
            var activated = audio.SetActive(true);
            if (activated != null)
                Console.Error.WriteLine($"[NowPlaying] audio session: {activated.LocalizedDescription}");

            var item = AVPlayerItem.FromUrl(NSUrl.FromFilename(SilenceFile()));
            silentPlayer = new AVQueuePlayer { AllowsExternalPlayback = false };
            silentLooper = AVPlayerLooper.FromPlayer(silentPlayer, item);

            // the session's player is what tvOS reads the playing / paused state from; the info and the commands
            // move over to the session's own centers
            var attached = targets.Count > 0;
            DetachCommands();
            ClearInfo();
            session = new MPNowPlayingSession([silentPlayer]) { AutomaticallyPublishesNowPlayingInfo = false };
            session.BecomeActiveIfPossible(active =>
            {
                if (!active)
                    Console.Error.WriteLine("[NowPlaying] the Now Playing session couldn't become active");
            });
            if (attached)
                AttachCommands();
            Publish();
        }
        SyncSilentRate();
    }

    void ClearInfo() => InfoCenter.NowPlaying = new MPNowPlayingInfo();

    void SyncSilentRate()
    {
        if (silentPlayer == null)
            return;
        if (Current is { Rate: > 0 })
            silentPlayer.Play();
        else
            silentPlayer.Pause();
    }

    void StopSession()
    {
        if (silentPlayer == null)
            return;
        silentLooper?.DisableLooping();
        silentLooper?.Dispose();
        silentLooper = null;
        var attached = targets.Count > 0;
        DetachCommands();
        ClearInfo();
        session?.Dispose();
        session = null;

        silentPlayer.Pause();
        silentPlayer.RemoveAllItems();
        silentPlayer.Dispose();
        silentPlayer = null;
        AVAudioSession.SharedInstance().SetActive(false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation, out _);

        // still publishing: back on the default centers
        if (attached && Current != null)
        {
            AttachCommands();
            Publish();
        }
    }

    // a second of 16-bit mono silence, written once to the caches folder (no bundled asset to ship)
    static string SilenceFile()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "shiny-nowplaying-silence.wav");
        if (File.Exists(path))
            return path;

        const int rate = 44100;
        const int bytes = rate * 2;
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        writer.Write(new byte[bytes]);
        return path;
    }

    public IDisposable Handle(NowPlayingCommand command, Action<NowPlayingCommandEventArgs> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (!handlers.TryGetValue(command, out var list))
        {
            list = [];
            handlers[command] = list;
        }
        list.Add(handler);
        return new Registration(() => list.Remove(handler));
    }

    void Publish()
    {
        var info = Current;
        if (info == null)
            return;

        var nowPlaying = new MPNowPlayingInfo
        {
            Title = info.Title,
            Artist = info.Artist,
            AlbumTitle = info.Series,
            ElapsedPlaybackTime = info.IsLiveStream ? null : info.Elapsed.TotalSeconds,
            PlaybackDuration = info.IsLiveStream ? null : info.Duration?.TotalSeconds,
            PlaybackRate = info.Rate,
            DefaultPlaybackRate = 1,
            IsLiveStream = info.IsLiveStream,
            MediaType = info.MediaType == NowPlayingMediaType.Audio ? MPNowPlayingInfoMediaType.Audio : MPNowPlayingInfoMediaType.Video,
            Artwork = artwork,
        };
        InfoCenter.NowPlaying = nowPlaying;
    }

    static MPMediaItemArtwork? ArtworkFrom(UIImage? image) =>
        image == null ? null : new MPMediaItemArtwork(image.Size, (CGSize _) => image);

    void AttachCommands()
    {
        if (targets.Count > 0)
            return;

        var center = Commands;
        center.SkipForwardCommand.PreferredIntervals = [skipInterval.TotalSeconds];
        center.SkipBackwardCommand.PreferredIntervals = [skipInterval.TotalSeconds];

        Attach(center.PlayCommand, _ => new(NowPlayingCommand.Play));
        Attach(center.PauseCommand, _ => new(NowPlayingCommand.Pause));
        Attach(center.TogglePlayPauseCommand, _ => new(NowPlayingCommand.TogglePlayPause));
        Attach(center.StopCommand, _ => new(NowPlayingCommand.Stop));
        Attach(center.SkipForwardCommand, e => new(NowPlayingCommand.SkipForward, interval: SkipFrom(e)));
        Attach(center.SkipBackwardCommand, e => new(NowPlayingCommand.SkipBackward, interval: SkipFrom(e)));
        Attach(center.ChangePlaybackPositionCommand, e => new(NowPlayingCommand.Seek, position: PositionFrom(e)));
        Attach(center.NextTrackCommand, _ => new(NowPlayingCommand.NextTrack));
        Attach(center.PreviousTrackCommand, _ => new(NowPlayingCommand.PreviousTrack));
        ApplyEnabled();
    }

    TimeSpan SkipFrom(MPRemoteCommandEvent e) =>
        e is MPSkipIntervalCommandEvent skip ? TimeSpan.FromSeconds(skip.Interval) : skipInterval;

    static TimeSpan? PositionFrom(MPRemoteCommandEvent e) =>
        e is MPChangePlaybackPositionCommandEvent seek ? TimeSpan.FromSeconds(seek.PositionTime) : null;

    void Attach(MPRemoteCommand command, Func<MPRemoteCommandEvent, NowPlayingCommandEventArgs> map)
    {
        var token = command.AddTarget(e => Dispatch(map(e)));
        targets.Add((command, token));
    }

    MPRemoteCommandHandlerStatus Dispatch(NowPlayingCommandEventArgs args)
    {
        var registered = handlers.TryGetValue(args.Command, out var list) ? list.ToArray() : [];
        var listeners = CommandReceived;
        if (registered.Length == 0 && listeners == null)
            return MPRemoteCommandHandlerStatus.NoActionableNowPlayingItem;

        try
        {
            foreach (var handler in registered)
                handler(args);
            listeners?.Invoke(this, args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[NowPlaying] {args.Command} handler failed: {ex}");
            return MPRemoteCommandHandlerStatus.CommandFailed;
        }
        return args.Handled ? MPRemoteCommandHandlerStatus.Success : MPRemoteCommandHandlerStatus.CommandFailed;
    }

    void ApplyEnabled()
    {
        var center = Commands;
        center.PlayCommand.Enabled = enabled.Contains(NowPlayingCommand.Play);
        center.PauseCommand.Enabled = enabled.Contains(NowPlayingCommand.Pause);
        center.TogglePlayPauseCommand.Enabled = enabled.Contains(NowPlayingCommand.TogglePlayPause);
        center.StopCommand.Enabled = enabled.Contains(NowPlayingCommand.Stop);
        center.SkipForwardCommand.Enabled = enabled.Contains(NowPlayingCommand.SkipForward);
        center.SkipBackwardCommand.Enabled = enabled.Contains(NowPlayingCommand.SkipBackward);
        center.ChangePlaybackPositionCommand.Enabled = enabled.Contains(NowPlayingCommand.Seek);
        center.NextTrackCommand.Enabled = enabled.Contains(NowPlayingCommand.NextTrack);
        center.PreviousTrackCommand.Enabled = enabled.Contains(NowPlayingCommand.PreviousTrack);
    }

    void DetachCommands()
    {
        foreach (var (command, token) in targets)
        {
            command.RemoveTarget(token);
            command.Enabled = false;
        }
        targets.Clear();
    }

    sealed class Registration(Action dispose) : IDisposable
    {
        Action? onDispose = dispose;

        public void Dispose()
        {
            onDispose?.Invoke();
            onDispose = null;
        }
    }
}

static partial class TvControlsRegistration
{
    static partial void AddNowPlayingServices(IServiceCollection services, TvControlsOptions options) =>
        services.TryAddSingleton<INowPlayingService>(sp => new NowPlayingService(sp.GetRequiredService<ITvImageLoader>()));
}
