using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>
/// TvSidebar with a profile, seven destinations and Settings; each destination is a hero and a row of posters.
/// It opens with the focus in the sidebar (widened); SAMPLETV_FOCUS=content starts on the content (folded).
/// </summary>
public class SidebarDemoPage : ContentPage
{
    readonly TvSidebar sidebar = new() { ContentUnderSidebar = true };

    public SidebarDemoPage()
    {
        BackgroundColor = Theme.Background;

        sidebar.Header = new TvSidebarItem { Title = "Shiny", Monogram = "SH", ContentTemplate = () => Destination("Profile", "Your profile", Catalog.Shows.Skip(9)) };
        sidebar.Items.Add(new TvSidebarItem("Home", "house", () => Destination("Home", "Up next", Catalog.TopPicks, Catalog.Featured)));
        sidebar.Items.Add(new TvSidebarItem("Search", "magnifyingglass", () => Destination("Search", "Trending searches", Catalog.Shows.Reverse())));
        sidebar.Items.Add(new TvSidebarItem("TV Shows", "tv", () => Destination("TV Shows", "New episodes", Catalog.Shows.Where(s => s.Runtime.Contains("episodes")), Catalog.Shows[2])));
        sidebar.Items.Add(new TvSidebarItem("Movies", "film", () => Destination("Movies", "Top movies", Catalog.Shows.Where(s => !s.Runtime.Contains("episodes")), Catalog.Shows[1])));
        sidebar.Items.Add(new TvSidebarItem("Sports", "sportscourt", () => Destination("Sports", "Live now", Catalog.Shows.Skip(4), Catalog.Shows[6])));
        sidebar.Items.Add(new TvSidebarItem("Kids", "figure.and.child.holdinghands", () => Destination("Kids", "For the family", Catalog.Shows.Where(s => s.Rating is "TV-G" or "TV-PG"), Catalog.Shows[4])));
        sidebar.Items.Add(new TvSidebarItem("Library", "rectangle.stack", () => Destination("Library", "Continue watching", Catalog.ContinueWatching, Catalog.Shows[3])));
        sidebar.FooterItems.Add(new TvSidebarItem("Settings", "gearshape", () => Destination("Settings", "Recently changed", Catalog.Shows.Take(4))));

        Content = sidebar;
    }

    internal static View Destination(string title, string shelf, IEnumerable<Show> shows, Show? hero = null, double heroHeight = 600)
    {
        var featured = hero ?? shows.FirstOrDefault() ?? Catalog.Featured;
        var heroView = new Grid
        {
            HeightRequest = heroHeight,
            Children =
            {
                PlayerNavDemo.Backdrop(featured),
                new BoxView { Background = TvTheme.Current.LeadingScrim, InputTransparent = true },
                new BoxView { Background = TvTheme.Current.BottomScrim, InputTransparent = true },
                new VerticalStackLayout
                {
                    Spacing = 10,
                    Padding = new Thickness(Inset, 0, 0, 30),
                    VerticalOptions = LayoutOptions.End,
                    MaximumWidthRequest = 900,
                    HorizontalOptions = LayoutOptions.Start,
                    Children =
                    {
                        Theme.Eyebrow(title, Theme.Cyan),
                        Theme.Display(featured.Title),
                        Theme.Body(featured.Meta),
                        new Label { Text = featured.Synopsis, FontSize = 27, TextColor = Colors.White.WithAlpha(0.8f), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation },
                    },
                },
            },
        };

        return new Grid
        {
            BackgroundColor = Theme.Background,
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
            Children =
            {
                heroView,
                WithRow(new Label { Text = shelf, FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, Margin = new Thickness(Inset, 10, 0, 0) }, 1),
                WithRow(new ContentView { Padding = new Thickness(Inset, 0, 0, 0), Content = PlayerNavDemo.PosterRow(shows, 200) }, 2),
            },
        };
    }

    // the folded sidebar's width, and a gutter beside it
    const double Inset = 150 + 50;

    static View WithRow(View view, int row)
    {
        Grid.SetRow(view, row);
        return view;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // "none" leaves the first focus to the sidebar itself (the content, folded)
        if (PlayerNavDemo.FocusRequest == "none")
            return;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(500), () =>
        {
            if (PlayerNavDemo.FocusRequest != "content")
            {
                sidebar.FocusSidebar();
                return;
            }
            if (sidebar.SelectedItem?.Content is { } content)
                TvFocus.Focus(content);
        });
    }
}
