using Microsoft.Maui.Controls.Shapes;

namespace Sample.Gallery;

/// <summary>The Shiny TV tab: every Shiny.Maui.Controls.TvOS demo, grouped by area.</summary>
public class GalleryPage : ContentPage
{
    public GalleryPage()
    {
        Title = "Shiny TV";
        Background = Theme.PageBackground;

        var stack = new VerticalStackLayout
        {
            Spacing = 28,
            Padding = new Thickness(0, 8, 0, 80),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 6,
                    Padding = new Thickness(Theme.Gutter, 0),
                    Children =
                    {
                        Theme.Eyebrow("Shiny.Maui.Controls.TvOS", Theme.Violet),
                        Theme.Title("Shiny TV controls"),
                        Theme.Body("TVUIKit cards and shelves, the program guide, player overlays and the rest, built for the Siri Remote."),
                    },
                },
            },
        };

        foreach (var area in GalleryRegistry.All.GroupBy(e => e.Area))
        {
            stack.Children.Add(Theme.SectionTitle(area.Key));
            var grid = new Grid
            {
                ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
                ColumnSpacing = 36,
                RowSpacing = 36,
                Padding = new Thickness(Theme.Gutter, 0),
            };
            var items = area.ToList();
            for (var i = 0; i < items.Count; i++)
            {
                if (i % 3 == 0)
                    grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                grid.Add(Tile(items[i]), i % 3, i / 3);
            }
            stack.Children.Add(grid);
        }

        Content = Theme.PageScroll(stack);
    }

    View Tile(GalleryEntry entry)
    {
        var tile = Theme.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = entry.Title, FontSize = 32, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                new Label { Text = entry.Description, FontSize = 22, TextColor = Theme.TextSecondary, MaxLines = 3, LineBreakMode = LineBreakMode.TailTruncation },
            },
        });
        tile.MinimumHeightRequest = 170;
        tile.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(async () => await Navigation.PushModalAsync(entry.Create())),
        });
        return tile;
    }
}
