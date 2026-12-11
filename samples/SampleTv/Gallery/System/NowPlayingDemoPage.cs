using System.Collections.ObjectModel;
using MediaPlayer;
using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.SystemDemos;

/// <summary>
/// Publishes Now Playing info for a sample show through INowPlayingService and logs the remote commands as they arrive
/// (Control Center, Siri, the iPhone remote), next to what MPNowPlayingInfoCenter holds now.
/// </summary>
public class NowPlayingDemoPage : ContentPage
{
    readonly INowPlayingService nowPlaying;
    readonly ObservableCollection<LogEntry> log = [];
    readonly IReadOnlyList<Show> playlist = Catalog.Shows.Take(5).ToList();
    readonly Image backdrop = new() { Aspect = Aspect.AspectFill };
    readonly Label eyebrow = Theme.Eyebrow("", Theme.Pink);
    readonly Label title = new() { FontSize = 56, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
    readonly Label subtitle = new() { FontSize = 24, TextColor = Colors.White.WithAlpha(0.8f) };
    readonly BoxView progressFill = new() { Color = Colors.White, HorizontalOptions = LayoutOptions.Start };
    readonly Label elapsedLabel = new() { FontSize = 22, FontFamily = SystemUi.Mono, TextColor = Colors.White.WithAlpha(0.85f) };
    readonly Label remainingLabel = new() { FontSize = 22, FontFamily = SystemUi.Mono, TextColor = Colors.White.WithAlpha(0.85f), HorizontalOptions = LayoutOptions.End };
    readonly Button playButton = Theme.PrimaryButton("❚❚  Pause");
    readonly Button sessionButton = Theme.SecondaryButton("Audio session: on");
    readonly Button mediaButton = Theme.SecondaryButton("Media: audio");
    readonly VerticalStackLayout systemInfo = new() { Spacing = 14 };
    readonly IDispatcherTimer clock;
    const double TrackWidth = 852;

    int index;
    bool playing = true;
    NowPlayingMediaType mediaType = NowPlayingMediaType.Audio;
    TimeSpan elapsed = TimeSpan.FromMinutes(12) + TimeSpan.FromSeconds(4);
    TimeSpan duration = TimeSpan.FromMinutes(44);

    public NowPlayingDemoPage()
    {
        nowPlaying = IPlatformApplication.Current!.Services.GetRequiredService<INowPlayingService>();
        Background = Theme.PageBackground;

        clock = Dispatcher.CreateTimer();
        clock.Interval = TimeSpan.FromSeconds(1);
        clock.Tick += (_, _) => Tick();

        playButton.Clicked += (_, _) => Apply(new NowPlayingCommandEventArgs(NowPlayingCommand.TogglePlayPause), "App");
        Shiny.Maui.Controls.TvOS.TvFocus.SetIsPreferred(playButton, true);
        mediaButton.Clicked += async (_, _) =>
        {
            // tvOS's Control Center shows the Now Playing tile for audio only: a video is expected to be on screen
            mediaType = mediaType == NowPlayingMediaType.Audio ? NowPlayingMediaType.Video : NowPlayingMediaType.Audio;
            log.Insert(0, LogEntry.Now("App", $"Media type {mediaType}", Theme.Violet));
            await PublishAsync();
        };
        sessionButton.Clicked += (_, _) =>
        {
            // the demo has no player of its own: the silent session is what makes tvOS list it as Now Playing
            nowPlaying.KeepsAudioSessionActive = !nowPlaying.KeepsAudioSessionActive;
            log.Insert(0, LogEntry.Now("App", nowPlaying.KeepsAudioSessionActive ? "Audio session on" : "Audio session off", Theme.Violet));
            RenderSystemInfo();
        };

        var transport = new HorizontalStackLayout
        {
            Spacing = 18,
            Children =
            {
                Transport("⏮\uFE0E", NowPlayingCommand.PreviousTrack),
                Transport("↺ 10", NowPlayingCommand.SkipBackward),
                playButton,
                Transport("10 ↻", NowPlayingCommand.SkipForward),
                Transport("⏭\uFE0E", NowPlayingCommand.NextTrack),
            },
        };

        var track = new Grid
        {
            HeightRequest = 8,
            WidthRequest = TrackWidth,
            HorizontalOptions = LayoutOptions.Start,
            BackgroundColor = Colors.White.WithAlpha(0.25f),
            Children = { progressFill },
        };

        var player = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 28 },
            HeightRequest = 440,
            Content = new Grid
            {
                Children =
                {
                    backdrop,
                    new Grid { Background = Theme.Scrim },
                    new VerticalStackLayout
                    {
                        Spacing = 14,
                        Padding = new Thickness(44, 0, 44, 40),
                        VerticalOptions = LayoutOptions.End,
                        Children =
                        {
                            eyebrow,
                            title,
                            subtitle,
                            new VerticalStackLayout
                            {
                                Spacing = 8,
                                Margin = new Thickness(0, 12, 0, 0),
                                Children = { track, new Grid { WidthRequest = TrackWidth, HorizontalOptions = LayoutOptions.Start, Children = { elapsedLabel, remainingLabel } } },
                            },
                        },
                    },
                },
            },
        };

        var options = new HorizontalStackLayout { Spacing = 18, Children = { mediaButton, sessionButton } };
        var left = new VerticalStackLayout
        {
            Spacing = 24,
            Children = { player, transport, options },
        };

        var right = new VerticalStackLayout
        {
            Spacing = 32,
            Children =
            {
                SystemUi.Panel("Remote commands", SystemUi.Log(log, "Waiting for a command…", 300)),
                SystemUi.Panel("MPNowPlayingInfoCenter now", systemInfo),
            },
        };

        var columns = new Grid
        {
            ColumnDefinitions = { new(new GridLength(940)), new(GridLength.Star) },
            ColumnSpacing = 48,
            Children = { left, right },
        };
        Grid.SetColumn(right, 1);

        // fits on one screen: no ScrollView, so focusing the transport doesn't scroll the header away
        Content = new VerticalStackLayout
        {
            Spacing = 40,
            Padding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 80),
            Children =
            {
                SystemUi.Header("System  ·  MediaPlayer", "Now Playing",
                    "What's playing, in Control Center and for Siri. Play, pause, skip and scrub come back as commands.",
                    Theme.Pink),
                columns,
            },
        };
    }

    Button Transport(string text, NowPlayingCommand command)
    {
        var button = Theme.SecondaryButton(text);
        button.Clicked += (_, _) => Apply(new NowPlayingCommandEventArgs(command, interval: TimeSpan.FromSeconds(10)), "App");
        return button;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        nowPlaying.SkipInterval = TimeSpan.FromSeconds(10);
        nowPlaying.KeepsAudioSessionActive = true;
        nowPlaying.CommandReceived += OnCommand;
        TvRemote.Pressed += OnRemote;
        clock.Start();
        log.Insert(0, LogEntry.Now("Ready", "9 commands on  ·  skip ±10 s", Theme.Indigo));
        await PublishAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        nowPlaying.CommandReceived -= OnCommand;
        TvRemote.Pressed -= OnRemote;
        clock.Stop();
        nowPlaying.Clear();
        nowPlaying.KeepsAudioSessionActive = false;
    }

    void OnCommand(object? sender, NowPlayingCommandEventArgs e) => Apply(e, "Remote");

    // the Siri Remote's Play/Pause reaches the app itself while it is in front
    void OnRemote(object? sender, RemoteButtonEventArgs e)
    {
        if (e.Button != RemoteButton.PlayPause)
            return;
        e.Handled = true;
        if (!e.IsDown)
            Apply(new NowPlayingCommandEventArgs(NowPlayingCommand.TogglePlayPause), "Siri Remote");
    }

    void Apply(NowPlayingCommandEventArgs e, string source)
    {
        var detail = e.Command switch
        {
            NowPlayingCommand.Play => Set(playing: true),
            NowPlayingCommand.Pause => Set(playing: false),
            NowPlayingCommand.TogglePlayPause => Set(!playing),
            NowPlayingCommand.Stop => Stop(),
            NowPlayingCommand.SkipForward => Seek(elapsed + (e.Interval ?? TimeSpan.FromSeconds(10))),
            NowPlayingCommand.SkipBackward => Seek(elapsed - (e.Interval ?? TimeSpan.FromSeconds(10))),
            NowPlayingCommand.Seek => Seek(e.Position ?? elapsed),
            NowPlayingCommand.NextTrack => Move(1),
            NowPlayingCommand.PreviousTrack => Move(-1),
            _ => "",
        };
        var color = source == "Remote" ? Theme.Pink : source == "App" ? Theme.Violet : Theme.Cyan;
        log.Insert(0, LogEntry.Now(source, $"{e.Command}  {detail}".Trim(), color));
        while (log.Count > 40)
            log.RemoveAt(log.Count - 1);
    }

    string Set(bool playing)
    {
        this.playing = playing;
        nowPlaying.UpdatePlayback(elapsed, playing ? 1 : 0);
        Render();
        RenderSystemInfo();
        return playing ? "▶ playing" : "❚❚ paused";
    }

    string Stop()
    {
        playing = false;
        elapsed = TimeSpan.Zero;
        nowPlaying.UpdatePlayback(elapsed, 0);
        Render();
        RenderSystemInfo();
        return "■ stopped";
    }

    string Seek(TimeSpan to)
    {
        elapsed = to < TimeSpan.Zero ? TimeSpan.Zero : to > duration ? duration : to;
        nowPlaying.UpdatePlayback(elapsed, playing ? 1 : 0);
        Render();
        RenderSystemInfo();
        return $"→ {Format(elapsed)}";
    }

    string Move(int step)
    {
        index = (index + step + playlist.Count) % playlist.Count;
        elapsed = TimeSpan.Zero;
        _ = PublishAsync();
        return $"→ {playlist[index].Title}";
    }

    async Task PublishAsync()
    {
        var show = playlist[index];
        duration = TimeSpan.FromMinutes(38 + show.Title.Length);
        Render();
        await nowPlaying.SetAsync(new NowPlayingInfo
        {
            Title = show.Title,
            Artist = $"Season 1 · Episode {index + 3}",
            Series = "Shiny TV Originals",
            ArtworkUrl = show.BackdropUrl,
            Duration = duration,
            Elapsed = elapsed,
            Rate = playing ? 1 : 0,
            MediaType = mediaType,
        });
        RenderSystemInfo();
    }

    void Tick()
    {
        if (!playing)
            return;
        elapsed += TimeSpan.FromSeconds(1);
        if (elapsed >= duration)
        {
            Move(1);
            return;
        }
        Render();
    }

    void Render()
    {
        var show = playlist[index];
        backdrop.Source = show.BackdropUrl;
        eyebrow.Text = $"{show.Title.ToUpperInvariant()}  ·  SEASON 1  ·  EPISODE {index + 3}";
        title.Text = show.Title;
        subtitle.Text = show.Synopsis;
        progressFill.WidthRequest = TrackWidth * Math.Clamp(elapsed / duration, 0, 1);
        elapsedLabel.Text = Format(elapsed);
        remainingLabel.Text = "-" + Format(duration - elapsed);
        playButton.Text = playing ? "❚❚  Pause" : "▶  Play";
    }

    // read back from the system: proves the info really reached MPNowPlayingInfoCenter
    void RenderSystemInfo()
    {
        // the silent session's own center while it runs, the default one otherwise
        var info = ((nowPlaying as NowPlayingService)?.InfoCenter ?? MPNowPlayingInfoCenter.DefaultCenter).NowPlaying;
        var artwork = info.Artwork?.Bounds.Size;
        systemInfo.Children.Clear();
        systemInfo.Children.Add(SystemUi.StatusRow("Title", info.Title ?? "–", info.Title == null ? StatusKind.Error : StatusKind.Ok));
        systemInfo.Children.Add(SystemUi.StatusRow("Artist · album", $"{info.Artist ?? "–"} · {info.AlbumTitle ?? "–"}", StatusKind.Ok));
        systemInfo.Children.Add(SystemUi.StatusRow("Position", $"{Format(TimeSpan.FromSeconds(info.ElapsedPlaybackTime ?? 0))} of {Format(TimeSpan.FromSeconds(info.PlaybackDuration ?? 0))} · rate {info.PlaybackRate ?? 0:0.#}", StatusKind.Ok));
        systemInfo.Children.Add(SystemUi.StatusRow("Artwork", artwork is { } size ? $"{size.Width:0} × {size.Height:0}" : "loading…", artwork == null ? StatusKind.Warning : StatusKind.Ok));
        systemInfo.Children.Add(SystemUi.StatusRow("Audio session", nowPlaying.IsAudioSessionActive ? "active · silent player" : "off (no player: tvOS won't list the app)",
            nowPlaying.IsAudioSessionActive ? StatusKind.Ok : StatusKind.Warning));
        sessionButton.Text = nowPlaying.KeepsAudioSessionActive ? "Audio session: on" : "Audio session: off";
        mediaButton.Text = mediaType == NowPlayingMediaType.Audio ? "Media: audio" : "Media: video";
        systemInfo.Children.Add(SystemUi.StatusRow("Media type", $"{info.MediaType?.ToString() ?? "–"} · live {(info.IsLiveStream == true ? "yes" : "no")}", StatusKind.Ok));
    }

    static string Format(TimeSpan value) => value.TotalHours >= 1 ? value.ToString(@"h\:mm\:ss") : value.ToString(@"m\:ss");
}
