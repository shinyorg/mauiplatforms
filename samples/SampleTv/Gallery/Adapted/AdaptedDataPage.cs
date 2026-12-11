using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Tree;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's TreeView on Apple TV: a library browsed row by row with the remote. (Shiny's DataGrid isn't for TV: see
/// docs/tvos-controls/adapted.md.)
/// </summary>
public class AdaptedDataPage : ContentPage
{
    public AdaptedDataPage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Caption("Select a folder");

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
                AdaptedDemo.Header("SHINY ON APPLE TV", "Tree view", "Every row is a focus stop; Select selects, Right opens a folder, Left closes it."),
                tree,
                status,
            },
        };

        AdaptedDemo.FocusOnShown(this, tree);
    }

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
