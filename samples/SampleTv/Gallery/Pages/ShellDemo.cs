namespace Sample.Gallery.Pages;

/// <summary>
/// Shell on tvOS: a flyout of items, an item with two sections (the tab bar), a section with two contents (the second
/// row of tabs), and a route with query parameters (GoToAsync("details?title=...")). Menu goes back.
/// </summary>
public class ShellDemo : Shell
{
    // routes are global: registered once, however many times the demo opens
    static ShellDemo() => Routing.RegisterRoute("details", new DetailsRoute());

    public ShellDemo(FlyoutBehavior behavior)
    {
        FlyoutBehavior = behavior;
        BackgroundColor = Theme.Background;
        FlyoutBackgroundColor = Color.FromArgb("#E0101320");

        FlyoutHeader = new VerticalStackLayout
        {
            Padding = new Thickness(40, 60, 40, 10),
            Children =
            {
                Theme.Eyebrow("Shell", Theme.Cyan),
                new Label { Text = "Streaming", FontSize = 44, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
            },
        };

        Items.Add(new FlyoutItem
        {
            Title = "Browse",
            Route = "browse",
            Items =
            {
                new Tab
                {
                    Title = "Movies",
                    Route = "movies",
                    Items =
                    {
                        Content("Popular", "popular", Theme.Violet),
                        Content("New", "new", Theme.Cyan),
                    },
                },
                new Tab
                {
                    Title = "Shows",
                    Route = "shows",
                    Items = { Content("Shows", "all", Theme.Pink) },
                },
            },
        });
        Items.Add(new FlyoutItem
        {
            Title = "Library",
            Route = "library",
            Items = { new Tab { Title = "Library", Items = { Content("Library", "saved", Theme.Emerald) } } },
        });

        var exit = new MenuItem { Text = "Back to the gallery" };
        exit.Clicked += (_, _) => Exit?.Invoke();
        Items.Add(exit);

        Navigated += (_, e) => Console.WriteLine($"[pages] shell navigated {e.Current?.Location} ({e.Source})");
    }

    /// <summary>Puts back what the window showed before (set when opened from the gallery).</summary>
    public Action? Exit { get; set; }

    static ShellContent Content(string title, string route, Color color) => new()
    {
        Title = title,
        Route = route,
        ContentTemplate = new DataTemplate(() => new ShellListPage(title, color)),
    };

    sealed class DetailsRoute : RouteFactory
    {
        public override Element GetOrCreate() => new ShellDetailsPage();

        public override Element GetOrCreate(IServiceProvider services) => new ShellDetailsPage();
    }
}

/// <summary>A content page with items that open the details route.</summary>
public class ShellListPage : ContentPage
{
    public ShellListPage(string title, Color color)
    {
        Title = title;
        Background = Theme.PageBackground;
        var row = new HorizontalStackLayout { Spacing = 30 };
        for (var i = 1; i <= 3; i++)
        {
            var name = $"{title} {i}";
            var open = Theme.SecondaryButton(name);
            open.Clicked += async (_, _) => await Shell.Current.GoToAsync($"details?title={Uri.EscapeDataString(name)}");
            row.Children.Add(open);
        }
        var library = Theme.SecondaryButton("Go to //library");
        library.Clicked += async (_, _) => await Shell.Current.GoToAsync("//library");
        row.Children.Add(library);

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, 30),
            Spacing = 28,
            Children =
            {
                Theme.Eyebrow("ShellContent", color),
                Theme.Title(title),
                Theme.Body("Select an item to open its details (a route with a query parameter). Move left past the first item, or press Menu, to open the flyout."),
                row,
            },
        };
    }
}

/// <summary>The "details" route: takes its title from the query and can go deeper or back.</summary>
public class ShellDetailsPage : ContentPage, IQueryAttributable
{
    readonly Label _title = Theme.Title("");

    public ShellDetailsPage()
    {
        Background = Theme.PageBackground;
        var deeper = Theme.PrimaryButton("Deeper");
        deeper.Clicked += async (_, _) => await Shell.Current.GoToAsync($"details?title={Uri.EscapeDataString(_title.Text + " / more")}");
        var back = Theme.SecondaryButton("Back (GoToAsync \"..\")");
        back.Clicked += async (_, _) => await Shell.Current.GoToAsync("..");

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, 30),
            Spacing = 28,
            Children =
            {
                Theme.Eyebrow("Route: details", Theme.Amber),
                _title,
                Theme.Body("Pushed on the section's stack. Menu goes back."),
                new HorizontalStackLayout { Spacing = 30, Children = { deeper, back } },
            },
        };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _title.Text = query.TryGetValue("title", out var title) ? Uri.UnescapeDataString(title?.ToString() ?? "") : "(no title)";
        Console.WriteLine($"[pages] details title={_title.Text}");
    }
}
