using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>
/// TransportBar over a still: an episode with chapters, buffering and scrub thumbnails, and two live streams (behind
/// live, and at the live edge). SAMPLETV_FOCUS=scrub opens a scrub on the first bar to show the bubble.
/// </summary>
public class TransportBarDemoPage : ContentPage
{
    readonly TransportBar episode;
    readonly Label status = new() { FontSize = 24, TextColor = Colors.White.WithAlpha(0.7f), VerticalOptions = LayoutOptions.Center };
    IDispatcherTimer? clock;

    public TransportBarDemoPage()
    {
        var show = Catalog.Featured;
        BackgroundColor = Colors.Black;

        episode = new TransportBar
        {
            Duration = TimeSpan.FromMinutes(52.5),
            Position = TimeSpan.FromMinutes(18) + TimeSpan.FromSeconds(42),
            BufferedPosition = TimeSpan.FromMinutes(24),
            Chapters = PlayerNavDemo.Chapters,
            ThumbnailProvider = PlayerNavDemo.Thumbnail,
        };
        TvFocus.SetIsPreferred(episode, true);
        episode.SeekRequested += (_, e) =>
        {
            episode.Position = e.Position;
            status.Text = $"Jumped to {e.Position:h\\:mm\\:ss}";
        };
        episode.ScrubChanged += (_, e) =>
        {
            if (e.State == TransportScrubState.Cancelled)
                status.Text = "Scrub put back";
        };

        var behindLive = new TransportBar
        {
            IsLive = true,
            Duration = TimeSpan.FromHours(2),
            Position = TimeSpan.FromHours(2) - TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(15),
        };
        behindLive.SeekRequested += (_, e) => behindLive.Position = e.Position;

        var atLive = new TransportBar
        {
            IsLive = true,
            Duration = TimeSpan.FromMinutes(90),
            Position = TimeSpan.FromMinutes(90),
            TintColor = TvTheme.Current.Live,
        };
        atLive.SeekRequested += (_, e) => atLive.Position = e.Position;

        Content = new Grid
        {
            Children =
            {
                PlayerNavDemo.Backdrop(show, 0.25),
                new BoxView
                {
                    Background = new LinearGradientBrush(
                        [new GradientStop(Colors.Transparent, 0f), new GradientStop(Colors.Black.WithAlpha(0.7f), 0.4f), new GradientStop(Colors.Black.WithAlpha(0.88f), 1f)],
                        new Point(0, 0), new Point(0, 1)),
                    InputTransparent = true,
                },
                new VerticalStackLayout
                {
                    VerticalOptions = LayoutOptions.End,
                    Padding = new Thickness(TvTheme.Current.Gutter, 0, TvTheme.Current.Gutter, TvTheme.Current.TopGutter),
                    Spacing = 0,
                    Children =
                    {
                        PlayerNavDemo.Heading("Transport bar", show.Title, "Season 1, Episode 3 · Dead Reckoning"),
                        Section("On demand · chapters, buffer, thumbnails", episode, 48),
                        Section("Live · 2 hours to rewind, behind live", behindLive, 56),
                        Section("Live · at the live edge", atLive, 56),
                        new HorizontalStackLayout
                        {
                            Spacing = 24,
                            Margin = new Thickness(0, 40, 0, 0),
                            Children =
                            {
                                PlayerNavDemo.Hint("◀ ▶  10 s   ·   swipe to scrub   ·   Select jumps   ·   Menu puts it back"),
                                status,
                            },
                        },
                    },
                },
            },
        };
    }

    static View Section(string caption, TransportBar bar, double top) => new VerticalStackLayout
    {
        Spacing = 18,
        Margin = new Thickness(0, top, 0, 0),
        Children =
        {
            new Label { Text = caption.ToUpperInvariant(), FontSize = 20, FontAttributes = FontAttributes.Bold, CharacterSpacing = 2, TextColor = Colors.White.WithAlpha(0.55f) },
            bar,
        },
    };

    protected override void OnAppearing()
    {
        base.OnAppearing();
        clock ??= PlayerNavDemo.Play(this, episode, () => true);
        if (PlayerNavDemo.FocusRequest == "scrub")
        {
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(900), () =>
            {
                TvFocus.Focus(episode);
                episode.Scrub(episode.Position + TimeSpan.FromMinutes(6.5));
            });
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        clock?.Stop();
        clock = null;
    }
}
