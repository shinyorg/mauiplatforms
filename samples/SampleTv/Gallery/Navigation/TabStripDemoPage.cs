using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>
/// TvTabStrip three ways: the top tabs of a page (focus selects, the shelf below swaps), season segments with
/// symbols, and an option row where Select picks (a checkmark marks it).
/// </summary>
public class TabStripDemoPage : ContentPage
{
    static readonly string[] Sections = ["For You", "Movies", "TV Shows", "Sports", "Kids"];

    readonly ContentView shelf = new();
    readonly Label picked = new() { FontSize = 24, TextColor = Colors.White.WithAlpha(0.6f), VerticalOptions = LayoutOptions.Center };

    public TabStripDemoPage()
    {
        Background = Theme.PageBackground;

        var top = new TvTabStrip { Items = Sections, Alignment = TvTabAlignment.Center, FontSize = 31 };
        TvFocus.SetIsPreferred(top, true);
        top.SelectionChanged += (_, e) => ShowSection(e.NewIndex);
        ShowSection(0);

        var seasons = new TvTabStrip
        {
            Items = new[] { new TvTab("Season 1", "1.circle"), new TvTab("Season 2", "2.circle"), new TvTab("Season 3", "3.circle"), new TvTab("Extras", "sparkles") },
            FontSize = 26,
            SelectedIndex = 1,
        };

        var quality = new TvTabStrip
        {
            Items = new[] { "Automatic", "4K HDR", "1080p", "720p", "Data Saver" },
            SelectionFollowsFocus = false,
            FontSize = 26,
        };
        quality.SelectionChanged += (_, e) => picked.Text = $"Streaming quality: {quality.SelectedItem}";

        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Padding = new Thickness(TvTheme.Current.Gutter, TvTheme.Current.TopGutter, 0, 60),
            Spacing = 0,
            Children =
            {
                top,
                new ContentView { Margin = new Thickness(0, 30, 0, 0), Content = shelf },
                Caption("Segments with symbols"),
                seasons,
                Caption("Options · Select picks"),
                new HorizontalStackLayout { Spacing = 30, Children = { quality, picked } },
            },
        });
    }

    static Label Caption(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontSize = 20,
        FontAttributes = FontAttributes.Bold,
        CharacterSpacing = 2,
        TextColor = Colors.White.WithAlpha(0.5f),
        Margin = new Thickness(0, 34, 0, 14),
    };

    void ShowSection(int index)
    {
        var shows = index switch
        {
            1 => Catalog.Shows.Where(s => !s.Runtime.Contains("episodes")),
            2 => Catalog.Shows.Where(s => s.Runtime.Contains("episodes")),
            3 => Catalog.Shows.Skip(5),
            4 => Catalog.Shows.Where(s => s.Rating is "TV-G" or "TV-PG"),
            _ => Catalog.TopPicks,
        };
        shelf.Content = new VerticalStackLayout
        {
            Spacing = 0,
            Children =
            {
                new Label { Text = index == 0 ? "Top picks for you" : $"Popular in {Sections[index]}", FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                PlayerNavDemo.PosterRow(shows, 190),
            },
        };
    }
}
