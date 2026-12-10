using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>
/// PlayerInfoOverlay over a still standing in for video, open from the start: Info, Subtitles, Audio and a Chapters tab
/// of our own. SAMPLETV_FOCUS: "subtitles" opens on the Subtitles tab, "scrub" opens a scrub, "hidden" starts closed.
/// </summary>
public class PlayerOverlayDemoPage : ContentPage
{
    readonly PlayerInfoOverlay overlay;
    readonly Label playState = new() { FontSize = 26, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 60, 80, 0), Opacity = 0 };
    IDispatcherTimer? clock;
    bool playing = true;

    public PlayerOverlayDemoPage()
    {
        var show = Catalog.Featured;
        BackgroundColor = Colors.Black;

        overlay = new PlayerInfoOverlay
        {
            Subtitle = "Season 1, Episode 3 · Dead Reckoning",
            Title = show.Title,
            Description = show.Synopsis + " With the station's orbit decaying, Commander Reyes has to choose between the crew's last escape pod and a signal nobody else can hear.",
            Pills = ["TV-14", "4K", "Dolby Vision", "Dolby Atmos", "CC", "AD"],
            // long enough to look around before it tucks itself away
            AutoHideDelay = TimeSpan.FromSeconds(12),
            IsShown = PlayerNavDemo.FocusRequest != "hidden",
        };

        var transport = overlay.Transport;
        transport.Duration = TimeSpan.FromMinutes(52.5);
        transport.Position = TimeSpan.FromMinutes(18) + TimeSpan.FromSeconds(42);
        transport.BufferedPosition = TimeSpan.FromMinutes(24);
        transport.Chapters = PlayerNavDemo.Chapters;
        transport.ThumbnailProvider = PlayerNavDemo.Thumbnail;
        transport.SeekRequested += (_, e) => transport.Position = e.Position;

        var subtitles = PlayerOverlayTab.Choices("Subtitles", ["Off", "English", "English (SDH)", "Français", "Español", "日本語"], 1);
        var audio = PlayerOverlayTab.Choices("Audio", ["English · Dolby Atmos", "English · Stereo", "Français · 5.1", "Audio Description"]);
        overlay.Tabs = [PlayerOverlayTab.Info(), PlayerOverlayTab.Custom("Chapters", ChapterRow(transport)), subtitles, audio];
        overlay.OptionSelected += (_, e) => Flash($"{e.Tab.Title}: {e.Option}");
        overlay.PlayPausePressed += (_, _) =>
        {
            playing = !playing;
            Flash(playing ? "▶  Playing" : "❚❚  Paused");
        };
        if (PlayerNavDemo.FocusRequest == "subtitles")
            overlay.SelectedTabIndex = 2;

        Content = new Grid
        {
            Children =
            {
                PlayerNavDemo.Backdrop(show),
                overlay,
                playState,
            },
        };
    }

    // the custom tab: a card per chapter; Select jumps there
    static View ChapterRow(TransportBar transport)
    {
        var row = new HorizontalStackLayout { Spacing = 18 };
        foreach (var chapter in PlayerNavDemo.Chapters)
        {
            var card = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                BackgroundColor = Colors.White.WithAlpha(0.1f),
                Padding = new Thickness(22, 12),
                Content = new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label { Text = chapter.Title, FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                        new Label { Text = $"{chapter.Start:m\\:ss}", FontSize = 20, TextColor = Colors.White.WithAlpha(0.6f) },
                    },
                },
            };
            TvFocus.SetEffect(card, TvFocusEffect.Scale);
            card.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => transport.Position = chapter.Start) });
            row.Children.Add(card);
        }
        return row;
    }

    void Flash(string text)
    {
        playState.Text = text;
        playState.Opacity = 1;
        Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), () => UIKit.UIView.Animate(0.4, () => playState.Opacity = 0));
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        clock ??= PlayerNavDemo.Play(this, overlay.Transport, () => playing);
        if (PlayerNavDemo.FocusRequest == "scrub")
        {
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(900), () =>
                overlay.Transport.Scrub(overlay.Transport.Position + TimeSpan.FromMinutes(9)));
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        clock?.Stop();
        clock = null;
    }
}
