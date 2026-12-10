using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's FrostedGlassView on Apple TV (a real backdrop blur, Liquid Glass on tvOS 26+) over full-bleed artwork, the
/// attached TvGlass on a plain Border, and titles that only scroll while their card has the focus (TvMarqueeLabel, and
/// TvMarquee.ScrollOnFocusOf on Shiny's own Marquee). SAMPLETV_FOCUS=blur shows the system blur instead of Liquid Glass.
/// </summary>
public class AdaptedGlassPage : ContentPage
{
    public AdaptedGlassPage()
    {
        BackgroundColor = Theme.Background;
        var featured = Catalog.Shows[3];
        var style = AdaptedDemo.Mode == "blur" ? TvGlassStyle.Dark : TvGlassStyle.Automatic;

        var backdrop = new Image { Source = featured.BackdropUrl, Aspect = Aspect.AspectFill };

        // ── the frosted info panel ───────────────────────────────────────
        var play = Theme.PrimaryButton("▶︎  Play");
        var panel = new FrostedGlassView
        {
            CornerRadius = 40,
            TintColor = Colors.Black,
            TintOpacity = 0.35,
            WidthRequest = 860,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Start,
            GlassContent = new VerticalStackLayout
            {
                Spacing = 18,
                Padding = new Thickness(48, 40),
                Children =
                {
                    Theme.Eyebrow("FrostedGlassView", Theme.Cyan),
                    new Label { Text = featured.Title, FontSize = 64, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = featured.Meta, FontSize = 26, TextColor = Colors.White.WithAlpha(0.85f) },
                    new Label { Text = featured.Synopsis, FontSize = 28, TextColor = Colors.White.WithAlpha(0.9f), MaxLines = 3 },
                    new HorizontalStackLayout { Spacing = 24, Margin = new Thickness(0, 12, 0, 0), Children = { play, Theme.SecondaryButton("+  Up Next") } },
                },
            },
        };
        TvGlass.SetStyle(panel, style);

        // ── attached glass on a plain Border ─────────────────────────────
        var chip = new Border
        {
            StrokeThickness = 0,
            BackgroundColor = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 28 },
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
            Padding = new Thickness(32, 18),
            Content = new HorizontalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    new Label { Text = "TvGlass", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Theme.Cyan, VerticalOptions = LayoutOptions.Center },
                    new Label { Text = "4K · Dolby Vision · Atmos", FontSize = 26, TextColor = Colors.White, VerticalOptions = LayoutOptions.Center },
                },
            },
        };
        TvGlass.SetStyle(chip, AdaptedDemo.Mode == "blur" ? TvGlassStyle.ExtraDark : TvGlassStyle.ClearGlass);
        TvGlass.SetCornerRadius(chip, 28);

        // ── cards whose titles scroll only while focused ─────────────────
        string[] titles =
        [
            "Orbital: The Complete First Season in 4K",
            "Night Market — Stories from the Stall That Never Closes",
            "Tidewater",
            "The Quiet Hour and the Lighthouse at the End of the World",
            "Big Little Kitchen: Holiday Special",
        ];
        // no side padding: a tvOS scroll view already insets its content by the title-safe margin (80)
        var row = new HorizontalStackLayout { Spacing = 40, Padding = new Thickness(0, 24) };
        View? focusCard = null;
        for (var i = 0; i < titles.Length; i++)
        {
            var card = MarqueeCard(Catalog.Shows[i], titles[i]);
            row.Add(card);
            if (i == 1)
                focusCard = card;
        }

        // Shiny's own Marquee, running only while the "Now playing" card has the focus
        var tickerCard = TickerCard(out var ticker);
        TvMarquee.SetScrollOnFocusOf(ticker, tickerCard);
        row.Add(tickerCard);

        var lower = new VerticalStackLayout
        {
            Spacing = 20,
            VerticalOptions = LayoutOptions.End,
            Padding = new Thickness(0, 0, 0, 32),
            Children =
            {
                new Label { Text = "Titles scroll only while their card has the focus", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, Margin = new Thickness(Theme.Gutter, 0, 0, 0) },
                // wider than the screen: the focus engine scrolls the row to the focused card
                new ScrollView
                {
                    Orientation = ScrollOrientation.Horizontal,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
                    Content = row,
                },
            },
        };

        Content = new Grid
        {
            Children =
            {
                backdrop,
                new BoxView { Background = new LinearGradientBrush([new GradientStop(Colors.Transparent, 0.35f), new GradientStop(Colors.Black.WithAlpha(0.85f), 1f)], new Point(0, 0), new Point(0, 1)) },
                new Grid { Padding = new Thickness(Theme.Gutter, 60), Children = { panel, chip } },
                lower,
            },
        };

        AdaptedDemo.FocusOnShown(this, focusCard!, 800);
    }

    static View MarqueeCard(Show show, string title)
    {
        var image = new Image { Source = show.BackdropUrl, Aspect = Aspect.AspectFill, HeightRequest = 168 };
        var label = new TvMarqueeLabel
        {
            Text = title,
            FontSize = 24,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            HeightRequest = 34,
        };
        var card = new VerticalStackLayout
        {
            Spacing = 12,
            WidthRequest = 300,
            Children =
            {
                new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 18 }, Content = image },
                label,
            },
        };
        card.GestureRecognizers.Add(new TapGestureRecognizer());
        SemanticProperties.SetDescription(card, title);
        return card;
    }

    static View TickerCard(out Marquee marquee)
    {
        marquee = new Marquee
        {
            ItemsSource = new[] { "Now playing: Orbital S1 E4 “Signal”", "Up next: E5 “Drift”", "New episodes every Friday" },
            ItemTemplate = new DataTemplate(() =>
            {
                var text = new Label { FontSize = 24, TextColor = Colors.White };
                text.SetBinding(Label.TextProperty, static (string s) => s);
                return text;
            }),
            Speed = 60,
            Gap = 64,
            HeightRequest = 34,
        };
        var card = new VerticalStackLayout
        {
            Spacing = 12,
            WidthRequest = 300,
            Children =
            {
                new Border
                {
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 18 },
                    HeightRequest = 168,
                    Background = Theme.Gradient(Theme.Violet, Theme.Indigo),
                    Content = new Label { Text = "📺", FontSize = 72, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
                },
                new Grid { IsClippedToBounds = true, Children = { marquee } },
            },
        };
        card.GestureRecognizers.Add(new TapGestureRecognizer());
        return card;
    }
}
