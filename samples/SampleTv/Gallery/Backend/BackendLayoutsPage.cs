using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace Sample.Gallery.Backend;

/// <summary>Layout checks for the tvOS backend: a wrapping FlexLayout inside a stack, and a BoxView gradient.</summary>
public class BackendLayoutsPage : ContentPage
{
    public BackendLayoutsPage()
    {
        Background = Theme.PageBackground;

        var flex = new FlexLayout { Wrap = FlexWrap.Wrap, JustifyContent = FlexJustify.Start, AlignItems = FlexAlignItems.Center };
        foreach (var genre in new[] { "Sci-Fi", "Drama", "Comedy", "Nature", "Mystery", "Documentary", "Kids", "Sports", "News", "Music", "Anime", "Horror", "Romance", "Reality" })
        {
            var chip = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 24 },
                BackgroundColor = Theme.SurfaceRaised,
                Padding = new Thickness(28, 12),
                Margin = new Thickness(0, 0, 18, 18),
                Content = new Label { Text = genre, FontSize = 26, TextColor = Theme.TextPrimary },
            };
            chip.GestureRecognizers.Add(new TapGestureRecognizer());
            flex.Children.Add(chip);
        }

        var carousel = new CarouselView
        {
            HeightRequest = 220,
            ItemsSource = new[] { "Page 1", "Page 2", "Page 3", "Page 4" },
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new Label { FontSize = 40, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
                label.SetBinding(Label.TextProperty, ".");
                var page = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 24 }, BackgroundColor = Theme.SurfaceRaised, Margin = new Thickness(60, 14), Content = label };
                page.GestureRecognizers.Add(new TapGestureRecognizer());
                return page;
            }),
        };
        carousel.Position = 2;

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.75),
            Spacing = 24,
            Children =
            {
                Theme.Eyebrow("Platform.Maui.TvOS", Theme.Cyan),
                Theme.Title("Layouts"),
                Theme.Body("A wrapping FlexLayout inside a VerticalStackLayout:"),
                flex,
                Theme.Body("Below the flex layout, and a BoxView gradient:"),
                new BoxView { HeightRequest = 80, Background = Theme.Gradient(Theme.Violet, Theme.Cyan, 0) },
                Theme.Body("A CarouselView at position 2, focused from code: the focus lands on page 3, not page 1."),
                carousel,
            },
        };
        Loaded += (_, _) => Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(600), () => Shiny.Maui.Controls.TvOS.TvFocus.Focus(carousel));
    }
}

