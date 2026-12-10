using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.TvOS;
using ShinyProgressLine = Shiny.Maui.Controls.ProgressLine;

namespace Sample.Gallery.Graphics;

/// <summary>
/// Shiny.Maui.Controls' drawn controls on Apple TV. On tvOS the app gets Shiny's platform-neutral build, which draws
/// these with ICanvas in GraphicsViews and animates them with MAUI's ticker and dispatcher timers, so they render
/// through the backend's CoreGraphics canvas and CADisplayLink ticker.
/// </summary>
public class ShinyDrawnPage : ContentPage
{
    readonly Gauge _gauge;
    readonly Grid _tiles;
    readonly ShinyProgressLine _progress;
    bool _running;

    public ShinyDrawnPage()
    {
        BackgroundColor = Theme.Background;

        _gauge = new Gauge
        {
            Minimum = 0,
            Maximum = 100,
            Value = 72,
            WidthRequest = 380,
            HeightRequest = 380,
            Title = "Bitrate",
            Units = "Mbps",
            TrackThickness = 18,
            RangeThickness = 8,
            FaceColor = Colors.Transparent,
            TextColor = Theme.TextPrimary,
            TickColor = Theme.TextSecondary,
            NeedleColor = Theme.Coral,
            HubColor = Theme.TextPrimary,
            ValueArcColor = Theme.Cyan,
            ShowPeak = true,
            Ranges =
            {
                new GaugeRange { Start = 0, End = 60, Color = Theme.Emerald },
                new GaugeRange { Start = 60, End = 85, Color = Theme.Amber },
                new GaugeRange { Start = 85, End = 100, Color = Theme.Coral },
            },
        };

        // The page's top edge: a thin animated progress line, docked by Shiny itself.
        _progress = new ShinyProgressLine
        {
            Value = 0.35,
            Maximum = 1,
            LineHeight = 6,
            UseGradient = true,
            GradientStartColor = Theme.Cyan,
            GradientEndColor = Theme.Violet,
            PulseEnabled = true,
            IsActive = true,
        };

        var grid = _tiles = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            RowDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 36,
            RowSpacing = 36,
        };
        grid.Add(Tile("AnimatedBackground · Aurora", Backdrop(new AuroraEffect
        {
            Colors = [Theme.Violet, Theme.Cyan, Theme.Pink],
            Intensity = 0.9,
        })), 0, 0);
        grid.Add(Tile("AnimatedBackground · Starfield", Backdrop(new StarfieldEffect
        {
            Color = Colors.White,
            Density = 1.6,
            MaxSize = 3.5,
            Twinkle = true,
        })), 1, 0);
        grid.Add(Tile("AnimatedBackground · Waves", Backdrop(new WavesEffect
        {
            Colors = [Theme.Indigo, Theme.Violet, Theme.Cyan],
            Amplitude = 28,
            Level = 0.55,
        })), 2, 0);
        grid.Add(Tile("Gauge", _gauge), 0, 1);
        grid.Add(Tile("BorderBeam · ShineBorder", Borders()), 1, 1);
        grid.Add(Tile("SkeletonView", Skeleton()), 2, 1);

        // The page has no padding so the progress line runs along the screen's top edge; the content keeps the
        // title-safe gutters itself.
        var content = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 28,
            Padding = new Thickness(Theme.Gutter, 50, Theme.Gutter, 50),
        };
        content.Add(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                Theme.Eyebrow("Shiny.Maui.Controls 3.1.1 · drawn with ICanvas", Theme.Pink),
                new Label { Text = "Shiny's drawn controls", FontSize = 48, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
            },
        });
        content.Add(grid, 0, 1);
        Content = new Grid { Children = { content, _progress } };

        Loaded += (_, _) =>
        {
            _running = true;
            _ = DriveAsync();
        };
        Unloaded += (_, _) => _running = false;
    }

    /// <summary>
    /// Throws confetti as the page opens (and every few seconds after), and moves the gauge and the progress line.
    /// The burst is fired from an element of this page rather than "the current page": the gallery shows demos modally.
    /// </summary>
    async Task DriveAsync()
    {
        var confetti = IPlatformApplication.Current?.Services.GetService<IConfettiService>();
        double[] readings = [72, 48, 91, 64];
        var step = 0;
        await Task.Delay(800);
        while (_running)
        {
            if (confetti != null && step % 2 == 0)
                _ = confetti.FireFromAsync(_tiles, ConfettiPreset.Fireworks);
            _gauge.Value = readings[step % readings.Length];
            _progress.Value = (step % 4 + 1) * 0.25;
            step++;
            await Task.Delay(2500);
        }
    }

    static AnimatedBackground Backdrop(BackgroundEffect effect) => new()
    {
        Effect = effect,
        CornerRadius = 24,
        Background = Color.FromArgb("#07080F"),
    };

    /// <summary>A focusable card with a beam running round it (focused on load), next to one with a shine.</summary>
    static View Borders()
    {
        var focusCard = Card("Focus me", "BorderBeam", Theme.Cyan);
        TvFocus.SetIsPreferred(focusCard, true);
        focusCard.GestureRecognizers.Add(new TapGestureRecognizer());

        var beam = new BorderBeam
        {
            CornerRadius = 22,
            BorderWidth = 3,
            Size = 140,
            ColorFrom = Theme.Cyan,
            ColorTo = Theme.Violet,
            Duration = TimeSpan.FromSeconds(4),
            Content = focusCard,
        };
        var shine = new ShineBorder
        {
            CornerRadius = 22,
            BorderWidth = 3,
            ShineColors = [Theme.Amber, Theme.Pink, Theme.Violet],
            Duration = TimeSpan.FromSeconds(6),
            Content = Card("Premium", "ShineBorder", Theme.Amber),
        };

        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 30,
            Padding = new Thickness(30),
        };
        grid.Add(beam, 0, 0);
        grid.Add(shine, 1, 0);
        return grid;
    }

    static Border Card(string title, string detail, Color accent) => new()
    {
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 22 },
        Background = Theme.SurfaceRaised,
        Padding = new Thickness(24),
        Content = new VerticalStackLayout
        {
            Spacing = 6,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = title, FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                new Label { Text = detail, FontSize = 22, TextColor = accent },
            },
        },
    };

    static View Skeleton() => new SkeletonView
    {
        IsBusy = true,
        ItemCount = 4,
        ItemHeight = 40,
        ItemSpacing = 22,
        CornerRadius = 12,
        BaseColor = Color.FromArgb("#262B3D"),
        ShimmerColor = Color.FromArgb("#3E4560"),
        Padding = new Thickness(30),
        Content = new Label { Text = "Loaded", TextColor = Theme.TextPrimary },
    };

    static View Tile(string title, View content)
    {
        var tile = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 10,
        };
        tile.Add(new Label { Text = title, FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextSecondary });
        tile.Add(new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 24 },
            Background = Theme.Surface,
            Content = content,
        }, 0, 1);
        return tile;
    }
}
