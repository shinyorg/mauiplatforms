using ParallaxList = Shiny.Maui.Controls.ParallaxCollectionView.ParallaxCollectionView;

namespace Sample.Gallery.Adapted;

/// <summary>Shiny's ParallaxCollectionView on Apple TV: the header shrinks with a parallax as the focus moves down the list.</summary>
public class AdaptedParallaxPage : ContentPage
{
    public AdaptedParallaxPage()
    {
        BackgroundColor = Theme.Background;
        Content = Home();
        AdaptedDemo.TraceFocus();
    }

    static View Home()
    {
        var list = new ParallaxList
        {
            ItemsSource = Catalog.Shows,
            HeaderHeight = 360,
            MinHeaderHeight = 120,
            ParallaxFactor = 0.5,
            SelectionMode = SelectionMode.Single,
            HeaderTemplate = new DataTemplate(() =>
            {
                var image = new Image { Aspect = Aspect.AspectFill, Source = Catalog.Featured.BackdropUrl };
                return new Grid
                {
                    Children =
                    {
                        image,
                        new BoxView { Background = Theme.Scrim },
                        new Label { Text = Catalog.Featured.Title, FontSize = 64, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, Margin = new Thickness(Theme.Gutter, 0, 0, 40), VerticalOptions = LayoutOptions.End },
                    },
                };
            }),
            ItemTemplate = new DataTemplate(() =>
            {
                var title = new Label { FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary };
                title.SetBinding(Label.TextProperty, static (Show s) => s.Title);
                var meta = new Label { FontSize = 22, TextColor = Theme.TextSecondary };
                meta.SetBinding(Label.TextProperty, static (Show s) => s.Meta);
                return new Border
                {
                    Margin = new Thickness(Theme.Gutter, 10),
                    Padding = new Thickness(28, 18),
                    BackgroundColor = Theme.Surface,
                    StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
                    Content = new VerticalStackLayout { Spacing = 4, Children = { title, meta } },
                };
            }),
        };
        return list;
    }
}
