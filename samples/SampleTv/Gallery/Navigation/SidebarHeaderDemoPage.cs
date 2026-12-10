using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>
/// A TvSidebar under a row of buttons that sits outside it (the app's own top bar). The page's first focus goes to the
/// content; Up from the sidebar's top item reaches the buttons, and Down from a button over the sidebar's column comes
/// back into the sidebar and stays there (it doesn't bounce to the content).
/// </summary>
public class SidebarHeaderDemoPage : ContentPage
{
    readonly TvSidebar sidebar = new() { ContentUnderSidebar = true };
    readonly Label status = new() { FontSize = 24, TextColor = Colors.White.WithAlpha(0.6f), VerticalOptions = LayoutOptions.Center };

    public SidebarHeaderDemoPage()
    {
        BackgroundColor = Theme.Background;

        sidebar.Header = new TvSidebarItem { Title = "Shiny", Monogram = "SH", ContentTemplate = () => Page("Profile", "Your profile", Catalog.Shows.Skip(9)) };
        sidebar.Items.Add(new TvSidebarItem("Home", "house", () => Page("Home", "Up next", Catalog.TopPicks, Catalog.Featured)));
        sidebar.Items.Add(new TvSidebarItem("TV Shows", "tv", () => Page("TV Shows", "New episodes", Catalog.Shows.Where(s => s.Runtime.Contains("episodes")), Catalog.Shows[2])));
        sidebar.Items.Add(new TvSidebarItem("Movies", "film", () => Page("Movies", "Top movies", Catalog.Shows.Where(s => !s.Runtime.Contains("episodes")), Catalog.Shows[1])));
        sidebar.Items.Add(new TvSidebarItem("Library", "rectangle.stack", () => Page("Library", "Continue watching", Catalog.ContinueWatching, Catalog.Shows[3])));
        sidebar.FooterItems.Add(new TvSidebarItem("Settings", "gearshape", () => Page("Settings", "Recently changed", Catalog.Shows.Take(4))));
        sidebar.SelectionChanged += (_, e) => status.Text = $"Showing {e.NewItem?.Title}";

        var search = Theme.SecondaryButton("Search");
        var live = Theme.SecondaryButton("Live TV");
        var account = Theme.SecondaryButton("Account");
        foreach (var button in new[] { search, live, account })
        {
            var name = button.Text;
            button.Clicked += (_, _) => status.Text = $"{name} pressed";
        }

        // the first button sits over the sidebar's column, so Down from it heads straight into the sidebar
        var header = new HorizontalStackLayout
        {
            Spacing = 24,
            Padding = new Thickness(36, 40, TvTheme.Current.Gutter, 10),
            Children =
            {
                search,
                live,
                account,
                new Label { Text = "A top bar outside the sidebar", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Colors.White.WithAlpha(0.45f), VerticalOptions = LayoutOptions.Center, Margin = new Thickness(24, 0, 0, 0) },
                status,
            },
        };

        var layout = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        layout.Add(header, 0, 0);
        layout.Add(sidebar, 0, 1);
        Content = layout;
    }

    static View Page(string title, string shelf, IEnumerable<Show> shows, Show? hero = null) =>
        SidebarDemoPage.Destination(title, shelf, shows, hero, 470);
}
