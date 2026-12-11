using Shiny.Maui.Controls;
using Shiny.Maui.Controls.DataGrid;
using Shiny.Maui.Controls.Tree;
using DataGridView = Shiny.Maui.Controls.DataGrid.DataGrid;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's data views on Apple TV: a DataGrid of the catalog (sortable headers and selectable rows) and a TreeView of
/// a library, both driven row by row with the remote.
/// </summary>
public class AdaptedDataPage : ContentPage
{
    public AdaptedDataPage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Caption("Select a row or a folder");

        var grid = new DataGridView
        {
            ItemsSource = Catalog.Shows.Select(s => new ShowRow(s.Title, s.Genre, s.Year, s.Rating, Math.Round(s.Progress * 100))).ToList(),
            SelectionMode = DataGridSelectionMode.Single,
            Striped = true,
            RowHeight = 64,
            HeightRequest = 560,
            WidthRequest = 980,
            HorizontalOptions = LayoutOptions.Start,
            Columns =
            {
                new DataGridColumn { Title = "Title", PropertyName = nameof(ShowRow.Title), Width = GridLength.Star },
                new DataGridColumn { Title = "Genre", PropertyName = nameof(ShowRow.Genre), Width = new GridLength(180) },
                new DataGridColumn { Title = "Year", PropertyName = nameof(ShowRow.Year), Width = new GridLength(120) },
                new DataGridColumn { Title = "Rating", PropertyName = nameof(ShowRow.Rating), Width = new GridLength(140) },
                new DataGridColumn { Title = "Watched", PropertyName = nameof(ShowRow.Watched), Width = new GridLength(160), Suffix = "%" },
            },
        };
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.SelectedItem is ShowRow row)
                status.Text = $"Row: {row.Title}";
        };

        var tree = new TreeView
        {
            ItemsSource = Library,
            ChildrenSelector = item => (item as Folder)?.Children,
            HasChildrenSelector = item => item is Folder { Children.Count: > 0 },
            SelectionMode = TreeSelectionMode.Single,
            RowHeight = 60,
            IndentSize = 36,
            ShowGuideLines = true,
            HeightRequest = 560,
            WidthRequest = 620,
            HorizontalOptions = LayoutOptions.Start,
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new Label { FontSize = 28, TextColor = Theme.TextPrimary, VerticalTextAlignment = TextAlignment.Center };
                label.SetBinding(Label.TextProperty, static (Folder f) => f.Display);
                return label;
            }),
        };
        tree.ItemSelected += (_, e) => status.Text = $"Folder: {(e.Item as Folder)?.Name}";

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, 60),
            Spacing = 28,
            Children =
            {
                AdaptedDemo.Header("SHINY ON APPLE TV", "Data grid & tree", "Every row is a focus stop; Select sorts a header, selects a row or opens a folder."),
                new HorizontalStackLayout
                {
                    Spacing = 60,
                    Children =
                    {
                        new VerticalStackLayout { Spacing = 16, Children = { AdaptedDemo.Section("DataGrid"), grid } },
                        new VerticalStackLayout { Spacing = 16, Children = { AdaptedDemo.Section("TreeView"), tree } },
                    },
                },
                status,
            },
        };

        AdaptedDemo.FocusOnShown(this, grid);
    }

    public record ShowRow(string Title, string Genre, int Year, string Rating, double Watched);

    public class Folder(string glyph, string name, params Folder[] children)
    {
        public string Name { get; } = name;
        public string Display { get; } = $"{glyph}  {name}";
        public List<Folder> Children { get; } = children.ToList();
    }

    static readonly List<Folder> Library =
    [
        new Folder("📺", "TV Shows",
            new Folder("📁", "Orbital", new Folder("🎞️", "Season 1"), new Folder("🎞️", "Season 2")),
            new Folder("📁", "Northern Lights", new Folder("🎞️", "Season 1"))),
        new Folder("🎬", "Movies",
            new Folder("📁", "Sci-Fi", new Folder("🎞️", "Starfall"), new Folder("🎞️", "Deep Field")),
            new Folder("📁", "Comedy", new Folder("🎞️", "Weekend Plans"))),
        new Folder("🎵", "Music", new Folder("📁", "Soundtracks")),
        new Folder("📷", "Photos"),
    ];
}
