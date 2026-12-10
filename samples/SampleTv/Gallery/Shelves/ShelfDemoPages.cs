using System.Collections.ObjectModel;
using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>Three ShelfViews: posters that page in more, landscape continue-watching cards, and a custom item template.</summary>
public class ShelfDemoPage : ContentPage
{
    readonly ObservableCollection<object> picks = [];
    readonly Label status = new() { FontSize = 26, TextColor = Theme.TextSecondary, Margin = new Thickness(Theme.Gutter, 0) };
    int paged;

    public ShelfDemoPage()
    {
        Background = Theme.PageBackground;
        foreach (var show in Catalog.Shows.Take(8))
            picks.Add(show);

        var top = new ShelfView
        {
            Title = "Top Picks for You",
            ItemsSource = picks,
            ItemMapper = ShowMedia.Map,
            RemainingItemsThreshold = 3,
        };
        top.RemainingItemsThresholdReached += (_, _) => PageIn();
        top.ItemSelected += (_, e) => status.Text = $"Selected “{e.Media?.Title}”";
        top.ItemFocused += (_, e) => status.Text = $"Focused “{e.Media?.Title}” ({e.Index + 1} of {picks.Count})";

        var upNext = new ShelfView
        {
            Title = "Continue Watching",
            Shape = CardShape.Landscape,
            ItemsSource = Catalog.ContinueWatching.ToList(),
            ItemMapper = ShowMedia.MapWide,
        };
        upNext.ItemSelected += (_, e) => status.Text = $"Resume “{e.Media?.Title}”";

        var genres = new ShelfView
        {
            Title = "Browse by Genre",
            ItemsSource = Catalog.Genres.Skip(1).ToList(),
            ItemMapper = item => new TvMediaItem(((Genre)item).Name),
            ItemTemplate = GenreTemplate(),
        };
        genres.ItemSelected += (_, e) => status.Text = $"Genre: {((Genre)e.Item!).Name}";

        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(0, 50, 0, 60),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 6,
                    Padding = new Thickness(Theme.Gutter, 0, Theme.Gutter, 12),
                    Children =
                    {
                        Theme.Eyebrow("UICollectionView · TVPosterView", Theme.Violet),
                        Theme.Title("ShelfView"),
                        status,
                    },
                },
                top,
                upNext,
                genres,
            },
        });
        status.Margin = 0;
        status.Text = "Every card keeps Apple’s parallax and title reveal; the row remembers the card you left.";

        Loaded += async (_, _) =>
        {
            await Task.Delay(400);
            top.FocusItem(1);
        };
    }

    void PageIn()
    {
        // lazy paging: append another page of titles (the focus stays put)
        paged++;
        foreach (var show in Catalog.Shows.Skip(8).Concat(Catalog.Shows.Take(4)))
            picks.Add(ShowMedia.From(show) with { Subtitle = $"{show.Genre} · page {paged + 1}" });
    }

    static DataTemplate GenreTemplate() => new(() =>
    {
        var glyph = new Label { FontSize = 64, HorizontalOptions = LayoutOptions.Center };
        glyph.SetBinding(Label.TextProperty, nameof(Genre.Glyph));
        var name = new Label { FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center };
        name.SetBinding(Label.TextProperty, nameof(Genre.Name));
        var tile = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 20 },
            WidthRequest = 300,
            HeightRequest = 170,
            Content = new VerticalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center, Children = { glyph, name } },
        };
        tile.BindingContextChanged += (_, _) =>
        {
            if (tile.BindingContext is Genre genre)
                tile.Background = Theme.Gradient(genre.Color, genre.Color.WithLuminosity(0.18f));
        };
        return tile;
    });
}

/// <summary>A ShelfStack: four rows of different shapes in one compositional collection view.</summary>
public class ShelfStackDemoPage : ContentPage
{
    public ShelfStackDemoPage()
    {
        Background = Theme.PageBackground;
        var focused = new Label { FontSize = 28, TextColor = Theme.TextSecondary };

        var stack = new ShelfStack
        {
            ItemMapper = ShowMedia.Map,
            Header = new VerticalStackLayout
            {
                Spacing = 6,
                Padding = new Thickness(Theme.Gutter, 50, Theme.Gutter, 10),
                Children =
                {
                    Theme.Eyebrow("UICollectionViewCompositionalLayout", Theme.Violet),
                    Theme.Title("ShelfStack"),
                    focused,
                },
            },
            Shelves =
            {
                new Shelf("Continue Watching", Catalog.ContinueWatching.ToList(), CardShape.Landscape) { ItemMapper = ShowMedia.MapWide },
                new Shelf("Top Picks for You", Catalog.TopPicks.ToList()),
                new Shelf("New & Noteworthy", Catalog.Shows.Reverse().ToList()),
                new Shelf("Albums & Soundtracks", Catalog.Shows.Take(8).ToList(), CardShape.Square),
                new Shelf("Cast & Crew", ShowMedia.Cast.Select((name, i) => (object)new TvMediaItem(name, "Actor", $"https://picsum.photos/seed/person{i}/300/300")).ToList(), CardShape.Circle),
            },
        };
        stack.ItemFocused += (_, e) => focused.Text = $"{e.Shelf?.Title}  ›  {e.Media?.Title}";
        stack.ItemSelected += (_, e) => focused.Text = $"Selected “{e.Media?.Title}”";
        focused.Text = "Every row scrolls on its own and comes back to the card you left.";

        Content = stack;
        Loaded += async (_, _) =>
        {
            await Task.Delay(500);
            stack.FocusItem(0, 1);
        };
    }
}

/// <summary>A HeroBanner paging through featured titles, with an action row of caption buttons.</summary>
public class HeroDemoPage : ContentPage
{
    public HeroDemoPage()
    {
        BackgroundColor = Theme.Background;
        var play = new CaptionButton { Symbol = "play.fill", Title = "Play" };
        TvFocus.SetIsPreferred(play, true);
        var hero = new HeroBanner
        {
            Items = Catalog.Shows.Take(5).ToList(),
            ItemMapper = ShowMedia.Map,
            AutoAdvance = true,
            AdvanceInterval = TimeSpan.FromSeconds(7),
            Actions =
            {
                play,
                new CaptionButton { Symbol = "film", Title = "Trailer" },
                new CaptionButton { Symbol = "plus", Title = "Up Next" },
            },
            ContentPadding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 110),
        };
        play.Clicked += (_, _) => hero.Advance();
        Content = hero;
    }
}

/// <summary>
/// The Apple TV app's home: the hero fills the screen behind the shelves and follows the focus, cross-fading to
/// whatever card you land on; the action row above the shelves acts on it.
/// </summary>
public class TvHomePage : ContentPage
{
    public TvHomePage()
    {
        BackgroundColor = TvTheme.Current.Background;

        var stack = new ShelfStack
        {
            ItemMapper = ShowMedia.Map,
            ShelfSpacing = 8,
            Shelves =
            {
                new Shelf("Up Next", Catalog.ContinueWatching.ToList(), CardShape.Landscape) { ItemMapper = ShowMedia.MapWide },
                new Shelf("Top Picks for You", Catalog.TopPicks.ToList()),
                new Shelf("Because You Watched Orbital", Catalog.Shows.Where(s => s.Genre is "Sci-Fi" or "Mystery").ToList(), CardShape.Landscape)
                {
                    ItemMapper = ShowMedia.MapWide,
                },
                new Shelf("Nature & Wildlife", Catalog.Shows.Where(s => s.Genre is "Nature" or "Drama").ToList()),
                new Shelf("Comedy", Catalog.Shows.Where(s => s.Genre == "Comedy").ToList()),
            },
        };

        var nowPlaying = new Label { FontSize = 24, TextColor = TvTheme.Current.TextSecondary, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start };
        var play = new CaptionButton { Symbol = "play.fill", Title = "Play" };
        var trailer = new CaptionButton { Symbol = "film", Title = "Trailer" };
        var upNext = new CaptionButton { Symbol = "plus", Title = "Up Next" };
        play.Clicked += (_, _) => nowPlaying.Text = $"▶ Playing {stack.FocusedMediaItem?.Title}";
        trailer.Clicked += (_, _) => nowPlaying.Text = $"Trailer: {stack.FocusedMediaItem?.Title}";
        upNext.Clicked += (_, _) => nowPlaying.Text = $"Added {stack.FocusedMediaItem?.Title} to Up Next";

        // the artwork fills the screen behind everything and follows the focus; the hero's text and actions ride at
        // the top of the stack (its Header), so going down the shelves slides them away as in the TV app
        var theme = TvTheme.Current;
        var artwork = new ArtworkView { KenBurns = true, CrossFadeDuration = 0.8, Source = Catalog.Featured.BackdropUrl };
        var hero = new HeroBanner
        {
            ShowsArtwork = false,
            Items = new[] { Catalog.Featured },
            ItemMapper = ShowMedia.Map,
            ContentPadding = new Thickness(Theme.Gutter, 150, Theme.Gutter, 36),
            Actions = { play, trailer, upNext },
        };
        hero.SetBinding(HeroBanner.ItemProperty, new Binding(nameof(ShelfStack.FocusedMediaItem), source: stack));
        stack.Header = hero;
        stack.ItemFocused += (_, e) => artwork.Source = e.Media?.BackdropImage ?? e.Media?.Image;
        stack.ItemSelected += (_, e) => nowPlaying.Text = $"Open “{e.Media?.Title}”";

        var brand = new Label
        {
            Text = "Shiny+",
            FontSize = 34,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            Margin = new Thickness(Theme.Gutter, 44, Theme.Gutter, 0),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
        };
        nowPlaying.Margin = new Thickness(Theme.Gutter, 100, Theme.Gutter, 0);

        Content = new Grid
        {
            Children =
            {
                artwork,
                new Grid { Background = theme.LeadingScrim, InputTransparent = true },
                new Grid { Background = theme.BottomScrim, InputTransparent = true },
                stack,
                brand,
                nowPlaying,
            },
        };

        Loaded += async (_, _) =>
        {
            await Task.Delay(500);
            // the TV app opens on Play with the shelves peeking; SAMPLETV_FOCUS=shelf starts on a card (the hero follows it)
            if (Environment.GetEnvironmentVariable("SAMPLETV_FOCUS") == "shelf")
                stack.FocusItem(0, 1);
            else
                TvFocus.Focus(play);
        };
    }
}

public static partial class GalleryRegistry
{
    static partial void AddShelves(List<GalleryEntry> entries)
    {
        const string area = "Shelves & Hero";
        entries.Add(new("shelf", "ShelfView", "One native shelf: posters, paging, templates.", area, () => new ShelfDemoPage()));
        entries.Add(new("shelf-stack", "ShelfStack", "Many shelves in one compositional layout.", area, () => new ShelfStackDemoPage()));
        entries.Add(new("hero", "HeroBanner", "Full-bleed artwork, scrims, Ken Burns, auto-advance.", area, () => new HeroDemoPage()));
        entries.Add(new("tv-home", "TV Home", "Hero + shelves: the Apple TV app's home screen.", area, () => new TvHomePage()));
    }
}
