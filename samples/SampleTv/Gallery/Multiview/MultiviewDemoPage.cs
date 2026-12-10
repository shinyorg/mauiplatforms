using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>
/// MultiviewGrid with live-channel artwork tiles. Play/Pause or Add channel adds a channel, Remove takes the last one
/// away; Select gives a tile the sound and brings it forward (Menu puts it back). The Sound button switches between
/// the sound moving on Select and the sound following the focus (AudioFollowsFocus).
/// SAMPLETV_FOCUS: a tile count ("1" to "9"), "expand" for four tiles with the second brought forward, or "follow"
/// to start with the sound following the focus.
/// </summary>
public class MultiviewDemoPage : ContentPage
{
    static readonly (string Name, int Number)[] Channels =
    [
        ("Orbit Sports", 101), ("Tidewater One", 214), ("Newsroom 24", 302), ("Night Market TV", 118),
        ("Cinema Plus", 410), ("Wild Ridge", 233), ("Kitchen Live", 156), ("Deep Field", 377), ("Room 404", 189),
    ];

    readonly MultiviewGrid grid = new()
    {
        ExpandOnSelect = true,
        Padding = new Thickness(TvTheme.Current.Gutter, 40, TvTheme.Current.Gutter, 40),
    };
    readonly Label count = new() { FontSize = 24, TextColor = Colors.White.WithAlpha(0.6f), VerticalOptions = LayoutOptions.Center };
    int added;

    public MultiviewDemoPage()
    {
        BackgroundColor = Colors.Black;

        var request = PlayerNavDemo.FocusRequest;
        var start = int.TryParse(request, out var n) ? Math.Clamp(n, 1, MultiviewGrid.MaxTiles) : 4;
        for (var i = 0; i < start; i++)
            AddChannel();
        if (request == "expand")
        {
            grid.FocusedIndex = 1;
            grid.ExpandedIndex = 1;
        }
        grid.AudioFollowsFocus = request == "follow";

        grid.TileAdded += (_, _) => UpdateCount();
        grid.TileRemoved += (_, _) => UpdateCount();
        UpdateCount();

        var add = Theme.SecondaryButton("Add channel");
        add.Clicked += (_, _) => AddChannel();
        var remove = Theme.SecondaryButton("Remove");
        remove.Clicked += async (_, _) =>
        {
            if (grid.Count > 1 && grid[grid.Count - 1] is View last)
                await grid.RemoveTileAsync(last);
        };

        var sound = Theme.SecondaryButton(SoundText);
        sound.Clicked += (_, _) =>
        {
            grid.AudioFollowsFocus = !grid.AudioFollowsFocus;
            sound.Text = SoundText;
        };

        var buttons = new HorizontalStackLayout
        {
            Spacing = 24,
            Children =
            {
                new Label { Text = "Multiview", FontSize = 40, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 16, 0) },
                add,
                remove,
                sound,
                count,
            },
        };
        // Up from a tile on the right finds nothing straight above it: the guide beside the buttons sends it to them
        var guide = new FocusGuide { Target = add };
        var bar = new Grid
        {
            Padding = new Thickness(TvTheme.Current.Gutter, TvTheme.Current.TopGutter, TvTheme.Current.Gutter, 0),
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
        };
        bar.Add(buttons, 0, 0);
        bar.Add(guide, 1, 0);

        var hint = PlayerNavDemo.Hint("Select: sound and bring forward   ·   Menu: put back   ·   Play/Pause: add a channel");
        hint.Margin = new Thickness(TvTheme.Current.Gutter, 0, 0, TvTheme.Current.TopGutter - 20);

        var layout = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        layout.Add(bar, 0, 0);
        layout.Add(grid, 0, 1);
        layout.Add(hint, 0, 2);
        Content = layout;
    }

    void AddChannel()
    {
        var channel = Channels[added % Channels.Length];
        var show = Catalog.Shows[added % Catalog.Shows.Count];
        added++;
        grid.AddTile(Tile(channel.Name, channel.Number, show));
    }

    string SoundText => grid.AudioFollowsFocus ? "Sound follows focus" : "Sound on Select";

    void UpdateCount() => count.Text = $"{grid.Count} of {MultiviewGrid.MaxTiles}";

    static View Tile(string name, int number, Show show)
    {
        var tile = new Grid
        {
            Background = show.Art,
            Children =
            {
                new Image { Source = show.BackdropUrl, Aspect = Aspect.AspectFill },
                new BoxView
                {
                    Background = new LinearGradientBrush(
                        [new GradientStop(Colors.Transparent, 0.5f), new GradientStop(Colors.Black.WithAlpha(0.75f), 1f)],
                        new Point(0, 0), new Point(0, 1)),
                    InputTransparent = true,
                },
                new Grid
                {
                    ColumnSpacing = 14,
                    Margin = new Thickness(24, 0, 24, 22),
                    VerticalOptions = LayoutOptions.End,
                    ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
                    Children =
                    {
                        new Border
                        {
                            StrokeThickness = 0,
                            StrokeShape = new RoundRectangle { CornerRadius = 6 },
                            BackgroundColor = TvTheme.Current.Live,
                            Padding = new Thickness(10, 2),
                            VerticalOptions = LayoutOptions.Center,
                            Content = new Label { Text = "LIVE", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                        },
                        Column(new Label { Text = $"{number}", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Colors.White.WithAlpha(0.65f), VerticalOptions = LayoutOptions.Center }, 1),
                        // a small tile (the row under a tile brought forward) cuts the name short with an ellipsis
                        Column(new Label { Text = name, FontSize = 26, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, VerticalOptions = LayoutOptions.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation }, 2),
                    },
                },
            },
        };
        SemanticProperties.SetDescription(tile, $"{number} {name}");
        return tile;
    }

    static View Column(View view, int column)
    {
        Grid.SetColumn(view, column);
        return view;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        TvRemote.Pressed += OnRemote;
        // the tile beside the one with the sound, so both looks show
        var focus = PlayerNavDemo.FocusRequest == "expand" ? 1 : Math.Min(1, grid.Count - 1);
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(400), () => grid.FocusTile(focus));

        // "churn": two channels join and one leaves after the page is up, through the animated paths
        if (PlayerNavDemo.FocusRequest == "churn")
        {
            Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.2), () =>
            {
                AddChannel();
                AddChannel();
            });
            Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2.4), async () => await grid.RemoveTileAsync((View)grid[0]));
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        TvRemote.Pressed -= OnRemote;
    }

    void OnRemote(object? sender, RemoteButtonEventArgs e)
    {
        if (e.Button != RemoteButton.PlayPause)
            return;
        e.Handled = true;
        if (e.IsDown)
            AddChannel();
    }
}
