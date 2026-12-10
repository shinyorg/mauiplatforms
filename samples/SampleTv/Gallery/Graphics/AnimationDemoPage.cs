using Microsoft.Maui.Controls.Shapes;

namespace Sample.Gallery.Graphics;

/// <summary>
/// MAUI's view animations (FadeTo, ScaleTo, TranslateTo, RotateTo) and a custom <see cref="Animation"/> driving a
/// GraphicsView ring, all ticked by the tvOS backend's CADisplayLink ticker. A readout shows the measured tick rate
/// and whether every tick arrived on the main thread.
/// </summary>
public class AnimationDemoPage : ContentPage
{
    readonly Label _readout;
    readonly RingDrawable _ring = new();
    readonly GraphicsView _ringView;
    bool _running;

    // Tick statistics, gathered in the custom animation's callback.
    long _ticks;
    long _offMainTicks;
    long _windowTicks;
    DateTime _windowStart = DateTime.UtcNow;

    public AnimationDemoPage()
    {
        BackgroundColor = Theme.Background;
        Background = Theme.PageBackground;
        Padding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 60);

        _readout = new Label { FontSize = 26, TextColor = Theme.TextSecondary, Text = "Waiting for the first tick…" };
        _ringView = new GraphicsView { Drawable = _ring, WidthRequest = 300, HeightRequest = 300, HorizontalOptions = LayoutOptions.Center };

        var fade = Swatch(Theme.Gradient(Theme.Violet, Theme.Indigo));
        var scale = Swatch(Theme.Gradient(Theme.Cyan, Theme.Indigo));
        var translate = Swatch(Theme.Gradient(Theme.Pink, Theme.Violet));
        var rotate = Swatch(Theme.Gradient(Theme.Amber, Theme.Coral));

        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 40,
            RowSpacing = 20,
        };
        grid.Add(Stage("FadeTo", "1 → 0.15, 900 ms each way", fade), 0, 0);
        grid.Add(Stage("ScaleTo", "1 → 1.3, cubic in-out", scale), 1, 0);
        grid.Add(Stage("TranslateTo", "±90 points, sine in-out", translate), 2, 0);
        grid.Add(Stage("RelRotateTo", "+360° every 2 s, linear", rotate), 3, 0);

        Content = new VerticalStackLayout
        {
            Spacing = 36,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        Theme.Eyebrow("Animations · CADisplayLink ticker", Theme.Amber),
                        new Label { Text = "MAUI animations on Apple TV", FontSize = 52, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                    },
                },
                grid,
                new Grid
                {
                    ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
                    ColumnSpacing = 60,
                    Children =
                    {
                        _ringView,
                    },
                },
            },
        };
        var bottom = (Grid)((VerticalStackLayout)Content).Children[2];
        bottom.Add(new VerticalStackLayout
        {
            Spacing = 12,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = "Custom Animation", FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                new Label
                {
                    Text = "A parent Animation with two children (sweep and hue) commits on the page and repeats; each tick sets the ring's progress and invalidates the GraphicsView.",
                    FontSize = 24, TextColor = Theme.TextSecondary, MaxLines = 3,
                },
                _readout,
            },
        }, 1, 0);

        Loaded += (_, _) =>
        {
            _running = true;
            _ = Loop(async () => { await fade.FadeToAsync(0.15, 900); await fade.FadeToAsync(1, 900); });
            _ = Loop(async () => { await scale.ScaleToAsync(1.3, 700, Easing.CubicInOut); await scale.ScaleToAsync(1, 700, Easing.CubicInOut); });
            _ = Loop(async () => { await translate.TranslateToAsync(90, 0, 800, Easing.SinInOut); await translate.TranslateToAsync(-90, 0, 800, Easing.SinInOut); });
            _ = Loop(() => rotate.RelRotateToAsync(360, 2000, Easing.Linear));
            StartRing();
        };
        Unloaded += (_, _) =>
        {
            _running = false;
            this.AbortAnimation("ring");
        };
    }

    async Task Loop(Func<Task> step)
    {
        while (_running)
            await step();
    }

    void StartRing()
    {
        var parent = new Animation
        {
            { 0, 1, new Animation(v => _ring.Progress = (float)v, 0, 1, Easing.CubicInOut) },
            { 0, 1, new Animation(v => _ring.Hue = (float)v, 0, 1) },
        };
        parent.Commit(this, "ring", rate: 16, length: 2400,
            finished: (_, _) => { },
            repeat: () => _running);

        // A separate callback-only animation measures the ticker.
        new Animation(_ => OnTick(), 0, 1).Commit(this, "stats", length: 1000, repeat: () => _running);
    }

    void OnTick()
    {
        _ticks++;
        _windowTicks++;
        if (!Foundation.NSThread.IsMain)
            _offMainTicks++;
        _ringView.Invalidate();

        var elapsed = DateTime.UtcNow - _windowStart;
        if (elapsed.TotalSeconds < 1)
            return;

        var fps = _windowTicks / elapsed.TotalSeconds;
        var thread = _offMainTicks == 0 ? "every tick on the main thread" : $"{_offMainTicks} ticks OFF the main thread";
        _readout.Text = $"{fps:0} ticks/s · {_ticks} ticks · {thread}";
        Console.WriteLine($"[graphics-animation] {fps:0.0} ticks/s, {_ticks} ticks, {_offMainTicks} off main thread");
        _windowTicks = 0;
        _windowStart = DateTime.UtcNow;
    }

    static Border Swatch(Brush brush) => new()
    {
        WidthRequest = 150,
        HeightRequest = 150,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 28 },
        Background = brush,
        HorizontalOptions = LayoutOptions.Center,
    };

    static View Stage(string title, string detail, View swatch) => new Border
    {
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 24 },
        Background = Theme.Surface,
        Padding = new Thickness(24, 28),
        Content = new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                new Grid { HeightRequest = 230, Children = { swatch } },
                new Label { Text = title, FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, HorizontalTextAlignment = TextAlignment.Center },
                new Label { Text = detail, FontSize = 22, TextColor = Theme.TextSecondary, HorizontalTextAlignment = TextAlignment.Center },
            },
        },
    };

    /// <summary>A progress ring whose sweep and colour the custom animation drives.</summary>
    sealed class RingDrawable : IDrawable
    {
        public float Progress { get; set; }
        public float Hue { get; set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var size = Math.Min(dirtyRect.Width, dirtyRect.Height) - 30;
            var x = dirtyRect.Center.X - size / 2;
            var y = dirtyRect.Center.Y - size / 2;

            canvas.StrokeSize = 22;
            canvas.StrokeColor = Color.FromArgb("#1F2333");
            canvas.DrawEllipse(x, y, size, size);

            // From twelve o'clock (90 degrees) clockwise.
            var color = Color.FromHsla(Hue, 0.85, 0.62);
            canvas.StrokeColor = color;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.SetShadow(new SizeF(0, 0), 18, color.WithAlpha(0.8f));
            var sweep = Math.Max(1, Progress * 359.9f);
            canvas.DrawArc(x, y, size, size, 90, 90 - sweep, true, false);
            canvas.SetShadow(SizeF.Zero, 0, null);

            canvas.FontColor = Colors.White;
            canvas.FontSize = 54;
            canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
            canvas.DrawString($"{Progress * 100:0}%", dirtyRect.X, dirtyRect.Y, dirtyRect.Width, dirtyRect.Height, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
