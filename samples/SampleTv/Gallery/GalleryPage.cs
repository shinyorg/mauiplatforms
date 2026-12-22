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
                        Theme.Caption("Select a demo to open it full screen. Press Menu to come back here."),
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

    // a demo fills the screen; a hint at the bottom says how to get back
    async Task Open(GalleryEntry entry)
    {
        var page = entry.Create();
        // a Shell can't be pushed modally: it takes the window, and its exit item puts the gallery back
        if (WindowDemo.TryOpen(page, Window))
            return;
        await Navigation.PushModalAsync(page);
        var toaster = IPlatformApplication.Current?.Services.GetService(typeof(Shiny.Maui.Controls.Toast.IToaster)) as Shiny.Maui.Controls.Toast.IToaster;
        if (toaster != null)
            _ = toaster.ShowAsync("Menu ‹  Back to the gallery", c => c.Duration = TimeSpan.FromSeconds(3));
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
            Command = new Command(async () => await Open(entry)),
        });
        // SAMPLETV_FOCUS=tile:<key> starts on that tile (for remote-driven tests of opening a demo from the gallery)
        var focusTile = string.Equals(Environment.GetEnvironmentVariable("SAMPLETV_FOCUS"), "tile:" + entry.Key, StringComparison.OrdinalIgnoreCase);
        if (focusTile)
            tile.Loaded += (_, _) => tile.Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => tile.Focus());
        return tile;
    }
}
