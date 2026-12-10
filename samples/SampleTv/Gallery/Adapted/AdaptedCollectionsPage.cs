using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;
using CarouselGallery = Shiny.Maui.Controls.CarouselGallery.CarouselGallery;
using StaggeredGrid = Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid;
using VirtualizedGrid = Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's native collection controls on Apple TV, through the tvOS ports of their iOS handlers: a CarouselGallery of
/// backdrops that centres the focused item, a StaggeredGrid of posters and a grouped VirtualizedGrid. Every item is a
/// focusable cell that lifts. SAMPLETV_FOCUS=staggered or grid starts the focus there.
/// </summary>
public class AdaptedCollectionsPage : ContentPage
{
    readonly Label status;

    public AdaptedCollectionsPage()
    {
        Background = Theme.PageBackground;
        status = new Label { FontSize = 24, TextColor = Theme.Cyan, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 6, 0, 0) };

        var carousel = new CarouselGallery
        {
            ItemsSource = Catalog.Shows,
            ItemWidth = 640,
            ItemHeight = 300,
            ItemSpacing = 40,
            FocusedItemScale = 1.0,
            UnfocusedItemScale = 0.82,
            CurrentPosition = 1,
            HeightRequest = 360,
            ItemTemplate = new DataTemplate(Backdrop),
            ItemSelectedCommand = new Command<Show>(s => status.Text = $"Selected {s.Title}"),
            PositionChangedCommand = new Command<int>(i => status.Text = $"Carousel at {Catalog.Shows[i].Title}"),
        };

        var staggered = new StaggeredGrid
        {
            ItemsSource = Catalog.Shows,
            ColumnCount = 3,
            ColumnSpacing = 28,
            RowSpacing = 28,
            ItemTemplate = new DataTemplate(StaggeredPoster),
            ItemSelectedCommand = new Command<Show>(s => status.Text = $"Selected {s.Title}"),
        };

        var grid = new VirtualizedGrid
        {
            ItemsSource = Catalog.Shows.GroupBy(s => s.Genre).OrderBy(g => g.Key).ToList(),
            IsGroupingEnabled = true,
            HasStickyHeaders = true,
            ColumnCount = 2,
            ItemSpacing = 24,
            ItemTemplate = new DataTemplate(Tile),
            ItemSelectedCommand = new Command<Show>(s => status.Text = $"Selected {s.Title}"),
        };

        var lower = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 56,
            RowSpacing = 8,
            Padding = new Thickness(Theme.Gutter - 24, 0),
        };
        lower.Add(Heading("StaggeredGrid"), 0, 0);
        lower.Add(Heading("VirtualizedGrid · grouped"), 1, 0);
        lower.Add(staggered, 0, 1);
        lower.Add(grid, 1, 1);

        var root = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 4,
            Padding = new Thickness(0, 48, 0, 0),
        };
        root.Add(new Grid
        {
            Padding = new Thickness(Theme.Gutter, 0),
            Children =
            {
                AdaptedDemo.Header("Adapted · Collections", "Carousel, staggered and virtualized grids",
                    "Shiny's native collection handlers ported to tvOS: UICollectionView cells that lift under the focus; the carousel centres the focused item."),
                status,
            },
        }, 0, 0);
        root.Add(carousel, 0, 1);
        root.Add(lower, 0, 2);
        Content = root;

        VisualElement start = AdaptedDemo.Mode switch
        {
            "staggered" => staggered,
            "grid" => grid,
            _ => carousel,
        };
        AdaptedDemo.FocusOnShown(this, start, 900);
    }

    static Label Heading(string text) => new()
    {
        Text = text,
        FontSize = 28,
        FontAttributes = FontAttributes.Bold,
        TextColor = Theme.TextPrimary,
        Margin = new Thickness(24, 0),
    };

    static View Backdrop()
    {
        var image = new Image { Aspect = Aspect.AspectFill };
        image.SetBinding(Image.SourceProperty, nameof(Show.BackdropUrl));
        var title = new Label { FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
        title.SetBinding(Label.TextProperty, nameof(Show.Title));
        var meta = new Label { FontSize = 22, TextColor = Colors.White.WithAlpha(0.8f) };
        meta.SetBinding(Label.TextProperty, nameof(Show.Meta));

        var art = new Border { StrokeThickness = 0 };
        art.SetBinding(Border.BackgroundProperty, nameof(Show.Art));
        return new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 24 },
            Content = new Grid
            {
                Children =
                {
                    art,
                    image,
                    new BoxView { Background = Theme.Scrim },
                    new VerticalStackLayout { Padding = new Thickness(28, 0, 28, 22), VerticalOptions = LayoutOptions.End, Children = { title, meta } },
                },
            },
        };
    }

    // a mix of portrait and square artwork, so the columns stagger
    static View StaggeredPoster()
    {
        var image = new Image { Aspect = Aspect.AspectFill };
        image.SetBinding(Image.SourceProperty, nameof(Show.PosterUrl));
        var title = new Label { FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, Margin = new Thickness(16, 0, 16, 14), VerticalOptions = LayoutOptions.End };
        title.SetBinding(Label.TextProperty, nameof(Show.Title));

        var card = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Content = new Grid { Children = { image, new BoxView { Background = Theme.Scrim }, title } },
        };
        card.SetBinding(Border.BackgroundProperty, nameof(Show.Art));
        card.SetBinding(VisualElement.HeightRequestProperty, new Binding(nameof(Show.Year), converter: new HeightFromYear()));
        return card;
    }

    static View Tile()
    {
        var image = new Image { Aspect = Aspect.AspectFill, HeightRequest = 150 };
        image.SetBinding(Image.SourceProperty, nameof(Show.BackdropUrl));
        var title = new Label { FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
        title.SetBinding(Label.TextProperty, nameof(Show.Title));
        var meta = new Label { FontSize = 20, TextColor = Theme.TextSecondary };
        meta.SetBinding(Label.TextProperty, nameof(Show.Runtime));
        return new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            BackgroundColor = Theme.Surface,
            Content = new VerticalStackLayout
            {
                Children = { image, new VerticalStackLayout { Padding = new Thickness(18, 12, 18, 16), Spacing = 2, Children = { title, meta } } },
            },
        };
    }

    sealed class HeightFromYear : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            value is int year ? (year % 3) switch { 0 => 300d, 1 => 220d, _ => 260d } : 260d;

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
