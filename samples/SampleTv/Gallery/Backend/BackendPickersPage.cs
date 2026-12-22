using Microsoft.Maui.Controls.Shapes;

namespace Sample.Gallery.Backend;

/// <summary>DatePicker and TimePicker (a focus-driven wheel sheet), ImageButton, and an IndicatorView following a CarouselView.</summary>
public class BackendPickersPage : ContentPage
{
    public BackendPickersPage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Body("Select a picker: Up and Down change a column, Select sets it, Menu cancels.", 26);

        var date = new DatePicker
        {
            Date = new DateTime(2026, 12, 24),
            MinimumDate = new DateTime(2026, 1, 1),
            MaximumDate = new DateTime(2027, 12, 31),
            Format = "D",
        };
        date.DateSelected += (_, e) => status.Text = $"Recording on {e.NewDate:D}";

        var time = new TimePicker { Time = new TimeSpan(20, 30, 0) };
        time.TimeSelected += (_, e) => status.Text = $"Starts at {DateTime.Today.Add(e.NewTime ?? TimeSpan.Zero):t}";

        var buttons = new HorizontalStackLayout { Spacing = 28 };
        foreach (var (symbol, name) in new[] { ("play.fill", "Play"), ("plus", "Add to Up Next"), ("hand.thumbsup", "Like"), ("ellipsis", "More") })
        {
            var button = new ImageButton { Source = symbol, WidthRequest = 96, HeightRequest = 96, CornerRadius = 48 };
            SemanticProperties.SetDescription(button, name);
            button.Clicked += (_, _) => status.Text = $"{name} clicked";
            buttons.Children.Add(button);
        }

        var carousel = new CarouselView
        {
            HeightRequest = 200,
            ItemsSource = new[] { "Featured", "New this week", "Top picks", "Because you watched", "Live now" },
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new Label { FontSize = 36, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
                label.SetBinding(Label.TextProperty, ".");
                var page = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 24 }, Background = Theme.Gradient(Theme.Indigo, Theme.Violet), Margin = new Thickness(80, 12), Content = label };
                page.GestureRecognizers.Add(new TapGestureRecognizer());
                return page;
            }),
        };
        var indicator = new IndicatorView { IndicatorColor = Theme.TextMuted, SelectedIndicatorColor = Theme.Cyan, IndicatorSize = 16, HorizontalOptions = LayoutOptions.Center };
        carousel.IndicatorView = indicator;

        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 26,
            Children =
            {
                Theme.Eyebrow("Platform.Maui.TvOS", Theme.Cyan),
                Theme.Title("Pickers and buttons"),
                status,
                new HorizontalStackLayout { Spacing = 32, Children = { Caption("Record on"), date, Caption("at"), time } },
                Theme.SectionTitle("ImageButton"),
                buttons,
                Theme.SectionTitle("IndicatorView"),
                carousel,
                indicator,
            },
        });
    }

    static Label Caption(string text) => new() { Text = text, FontSize = 28, TextColor = Theme.TextSecondary, VerticalOptions = LayoutOptions.Center };
}
