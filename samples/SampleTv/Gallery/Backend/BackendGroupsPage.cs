using System.Collections.ObjectModel;
using Microsoft.Maui.Controls.Shapes;

namespace Sample.Gallery.Backend;

/// <summary>A grouped CollectionView in a three-column grid: group headers and footers, and the collection's own Header and Footer.</summary>
public class BackendGroupsPage : ContentPage
{
    public sealed class Show(string title, string year)
    {
        public string Title { get; } = title;
        public string Year { get; } = year;
    }

    public sealed class Genre : ObservableCollection<Show>
    {
        public Genre(string name, IEnumerable<Show> shows) : base(shows) => Name = name;

        public string Name { get; }

        public string Summary => $"{Count} titles";
    }

    public BackendGroupsPage()
    {
        Background = Theme.PageBackground;

        var genres = new ObservableCollection<Genre>
        {
            new("Science fiction", [new("Orbit", "2024"), new("Signal Lost", "2025"), new("The Long Night", "2023"), new("Parallax", "2026")]),
            new("Drama", [new("Harbour Lights", "2022"), new("Quiet Streets", "2025")]),
            new("Documentary", [new("Deep Blue", "2021"), new("Mountain Year", "2024"), new("City of Bees", "2026")]),
        };

        var list = new CollectionView
        {
            IsGrouped = true,
            ItemsSource = genres,
            SelectionMode = SelectionMode.Single,
            ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = 28, VerticalItemSpacing = 28 },
            Header = new VerticalStackLayout
            {
                Padding = new Thickness(0, 0, 0, 12),
                Children =
                {
                    Theme.Eyebrow("Platform.Maui.TvOS", Theme.Cyan),
                    Theme.Title("Grouped CollectionView"),
                    Theme.Body("Header, then each genre's header, titles and footer; the footer below.", 26),
                },
            },
            Footer = "End of the catalog",
            GroupHeaderTemplate = new DataTemplate(() =>
            {
                var label = new Label { FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, Padding = new Thickness(0, 18, 0, 0) };
                label.SetBinding(Label.TextProperty, nameof(Genre.Name));
                return label;
            }),
            GroupFooterTemplate = new DataTemplate(() =>
            {
                var label = new Label { FontSize = 22, TextColor = Theme.TextMuted, Padding = new Thickness(0, 0, 0, 12) };
                label.SetBinding(Label.TextProperty, nameof(Genre.Summary));
                return label;
            }),
            ItemTemplate = new DataTemplate(() =>
            {
                var title = new Label { FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
                title.SetBinding(Label.TextProperty, nameof(Show.Title));
                var year = new Label { FontSize = 22, TextColor = Theme.TextSecondary };
                year.SetBinding(Label.TextProperty, nameof(Show.Year));
                return new Border
                {
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 18 },
                    BackgroundColor = Theme.SurfaceRaised,
                    Padding = new Thickness(26, 20),
                    HeightRequest = 120,
                    Content = new VerticalStackLayout { Spacing = 6, Children = { title, year } },
                };
            }),
        };

        Content = new Grid { Padding = new Thickness(Theme.Gutter * 0.6, Theme.Gutter * 0.4), Children = { list } };
    }
}
