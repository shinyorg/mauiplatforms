using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Focus;

/// <summary>TvFocus.Effect on tap cards: lift, scale, glow, lift + glow, and none (a Focused visual state instead).</summary>
public class FocusEffectsPage : ContentPage
{
    readonly Label status = Theme.Body("Move along the row; press Select on a card.");

    public FocusEffectsPage()
    {
        Background = Theme.PageBackground;

        var row = new HorizontalStackLayout { Spacing = 48, HorizontalOptions = LayoutOptions.Center };
        View? preferred = null;
        foreach (var (effect, color) in new[]
        {
            (TvFocusEffect.Lift, Theme.Violet), (TvFocusEffect.Scale, Theme.Cyan), (TvFocusEffect.Glow, Theme.Pink),
            (TvFocusEffect.LiftGlow, Theme.Amber), (TvFocusEffect.None, Theme.Emerald),
        })
        {
            var card = Card(effect, color, () => status.Text = $"Selected {effect}");
            row.Children.Add(card);
            if (effect == TvFocusEffect.Glow)
                preferred = card;
        }
        if (preferred != null)
            TvFocus.SetIsPreferred(preferred, true);

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter),
            Spacing = 60,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        Theme.Eyebrow("TvFocus.Effect", Theme.Violet),
                        Theme.Title("Focus effects"),
                        Theme.Body("Any view with a TapGestureRecognizer takes focus. Pick how it shows it."),
                    },
                },
                row,
                status,
            },
        };
    }

    static View Card(TvFocusEffect effect, Color color, Action selected)
    {
        var label = new Label { Text = effect.ToString(), FontSize = 32, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center };
        var card = new Border
        {
            WidthRequest = 280,
            HeightRequest = 340,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 28 },
            Background = Theme.Gradient(color, color.WithLuminosity(0.25f)),
            Content = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                Spacing = 12,
                Children =
                {
                    new Label { Text = "◆", FontSize = 80, TextColor = Colors.White.WithAlpha(0.85f), HorizontalOptions = LayoutOptions.Center },
                    label,
                },
            },
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => selected();

        if (effect != TvFocusEffect.None)
        {
            // a Border clips to its shape, shadows and glows included: the focus takes a plain view around it, whose
            // shadow follows the rounded card
            var host = new ContentView { Content = card };
            host.GestureRecognizers.Add(tap);
            TvFocus.SetEffect(host, effect);
            TvFocus.SetGlowColor(host, color);
            return host;
        }

        // no built-in effect: the Focused visual state draws a white outline instead
        card.GestureRecognizers.Add(tap);
        TvFocus.SetEffect(card, effect);
        VisualStateManager.SetVisualStateGroups(card,
            [
                new VisualStateGroup
                {
                    Name = "CommonStates",
                    States =
                    {
                        new VisualState { Name = "Normal", Setters = { new Setter { Property = Border.StrokeThicknessProperty, Value = 0d } } },
                        new VisualState
                        {
                            Name = "Focused",
                            Setters =
                            {
                                new Setter { Property = Border.StrokeProperty, Value = new SolidColorBrush(Colors.White) },
                                new Setter { Property = Border.StrokeThicknessProperty, Value = 6d },
                            },
                        },
                    },
                },
            ]);
        return card;
    }
}
