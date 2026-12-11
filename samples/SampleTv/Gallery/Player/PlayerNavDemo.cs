using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>Bits shared by the player, multiview and navigation demos: artwork, headings and a pretend playback clock.</summary>
static class PlayerNavDemo
{
    /// <summary>What SAMPLETV_FOCUS asked for (headless snapshots pick a state with it).</summary>
    public static string? FocusRequest => Environment.GetEnvironmentVariable("SAMPLETV_FOCUS") is { Length: > 0 } value ? value.Trim().ToLowerInvariant() : null;

    public static readonly IReadOnlyList<TransportChapter> Chapters =
    [
        new(TimeSpan.Zero, "Cold Open"),
        new(TimeSpan.FromMinutes(4.5), "Main Titles"),
        new(TimeSpan.FromMinutes(11), "The Signal"),
        new(TimeSpan.FromMinutes(22.25), "Dead Reckoning"),
        new(TimeSpan.FromMinutes(34), "Burn"),
        new(TimeSpan.FromMinutes(45.5), "Splashdown"),
    ];

    /// <summary>A still for a scrub position: a different picture every two minutes.</summary>
    public static Task<ImageSource?> Thumbnail(TimeSpan at) =>
        Task.FromResult<ImageSource?>(ImageSource.FromUri(new Uri($"https://picsum.photos/seed/orbital-{(int)at.TotalMinutes / 2}/384/216")));

    /// <summary>Full-bleed artwork over its gradient, standing in for video.</summary>
    public static Grid Backdrop(Show show, double dim = 0) => new()
    {
        Background = show.Art,
        Children =
        {
            new Image { Source = show.BackdropUrl, Aspect = Aspect.AspectFill },
            new BoxView { Color = Colors.Black, Opacity = dim, InputTransparent = true },
        },
    };

    public static VerticalStackLayout Heading(string eyebrow, string title, string body) => new()
    {
        Spacing = 6,
        Children =
        {
            Theme.Eyebrow(eyebrow, Theme.Cyan),
            Theme.Title(title),
            Theme.Body(body),
        },
    };

    /// <summary>A small hint in the corner: the remote's keys for this demo.</summary>
    public static Border Hint(string text) => new()
    {
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 14 },
        BackgroundColor = Colors.Black.WithAlpha(0.45f),
        Padding = new Thickness(22, 12),
        HorizontalOptions = LayoutOptions.Start,
        Content = new Label { Text = text, FontSize = 21, TextColor = Colors.White.WithAlpha(0.8f) },
    };

    /// <summary>A focusable 2:3 poster (lifts with a ring when focused).</summary>
    public static Border Poster(Show show, double width = 220)
    {
        var poster = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Background = show.Art,
            WidthRequest = width,
            HeightRequest = width * 1.5,
            Content = new Grid
            {
                Children =
                {
                    new Label { Text = show.Glyph, FontSize = 72, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
                    new Image { Source = show.PosterUrl, Aspect = Aspect.AspectFill },
                },
            },
        };
        SemanticProperties.SetDescription(poster, show.Title);
        poster.GestureRecognizers.Add(new TapGestureRecognizer());
        return poster;
    }

    /// <summary>A row of posters that scrolls sideways.</summary>
    public static ScrollView PosterRow(IEnumerable<Show> shows, double width = 220)
    {
        // room on every side for a focused poster to grow without the scroller cutting its edge off; the margin keeps
        // the first poster lined up with the text above
        var row = new HorizontalStackLayout { Spacing = 36, Padding = new Thickness(24) };
        foreach (var show in shows)
            row.Children.Add(Poster(show, width));
        // sized up front: a sideways scroller inside a vertical stack has no height of its own
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, HeightRequest = width * 1.5 + 48, Margin = new Thickness(-24, 0), Content = row };
    }

    /// <summary>Moves a transport bar along once a second while "playing", like a player would.</summary>
    public static IDispatcherTimer Play(VisualElement owner, TransportBar bar, Func<bool> playing)
    {
        var timer = owner.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += (_, _) =>
        {
            if (!playing() || bar.IsScrubbing || bar.IsLive)
                return;
            var next = bar.Position + TimeSpan.FromSeconds(1);
            bar.Position = next > bar.Duration ? bar.Duration : next;
            var buffered = bar.Position + TimeSpan.FromMinutes(5);
            bar.BufferedPosition = buffered > bar.Duration ? bar.Duration : buffered;
        };
        timer.Start();
        return timer;
    }
}
