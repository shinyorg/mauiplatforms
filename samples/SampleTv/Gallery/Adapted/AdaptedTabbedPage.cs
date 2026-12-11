using Shiny.Maui.Controls;
using ParallaxList = Shiny.Maui.Controls.ParallaxCollectionView.ParallaxCollectionView;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's own tabbed page on Apple TV: its tab bar is a row of focus stops, Select switches tabs, and Down moves
/// into the tab's content. The Home tab is a ParallaxCollectionView.
/// </summary>
public class AdaptedTabbedPage : ShinyTabbedPage
{
    public AdaptedTabbedPage()
    {
        BackgroundColor = Theme.Background;
        Tabs.Add(new ShinyTabItem { Title = "Home", Icon = "home", Content = Home() });
        Tabs.Add(new ShinyTabItem { Title = "Movies", Icon = "video", Content = Placeholder("🎬", "Movies") });
        Tabs.Add(new ShinyTabItem { Title = "Search", Icon = "search", Content = Placeholder("🔍", "Search") });
        Tabs.Add(new ShinyTabItem { Title = "Settings", Icon = "settings", Badge = "1", Content = Placeholder("⚙︎", "Settings") });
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

    static View Placeholder(string glyph, string title) => new VerticalStackLayout
    {
        VerticalOptions = LayoutOptions.Center,
        HorizontalOptions = LayoutOptions.Center,
        Spacing = 20,
        Children =
        {
            new Label { Text = glyph, FontSize = 96, HorizontalTextAlignment = TextAlignment.Center },
            Theme.Title(title),
            Theme.SecondaryButton($"Browse {title}"),
        },
    };
}
