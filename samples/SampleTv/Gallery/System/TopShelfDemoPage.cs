using System.Text.Json;
using Foundation;
using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;
using Shiny.Maui.Controls.TvOS.TopShelf;
using TVServices;

namespace Sample.Gallery.SystemDemos;

/// <summary>
/// Publishes Top Shelf content through ITopShelfStore, then checks the whole path the Home screen takes: the JSON in
/// the App Group, the same ShinyTopShelfProvider the extension runs, and the extension embedded in the app.
/// SAMPLETV_FOCUS=sections opens it on the sectioned content.
/// </summary>
public class TopShelfDemoPage : ContentPage
{
    readonly ITopShelfStore store;
    readonly VerticalStackLayout checks = new() { Spacing = 16 };
    readonly ContentView preview = new();
    readonly Label json = new() { FontFamily = SystemUi.Mono, FontSize = 17, TextColor = Theme.TextSecondary, MaxLines = 12, LineBreakMode = LineBreakMode.TailTruncation };
    readonly Label updated = new() { FontSize = 22, TextColor = Theme.TextMuted };
    readonly Button carouselButton = Theme.PrimaryButton("Publish carousel");
    readonly Button sectionsButton = Theme.SecondaryButton("Publish rows");
    readonly Button clearButton = Theme.SecondaryButton("Clear");
    bool started;

    public TopShelfDemoPage()
    {
        store = IPlatformApplication.Current!.Services.GetRequiredService<ITopShelfStore>();
        Background = Theme.PageBackground;

        carouselButton.Clicked += async (_, _) => await RunAsync(TopShelfContentKind.Carousel);
        sectionsButton.Clicked += async (_, _) => await RunAsync(TopShelfContentKind.Sectioned);
        clearButton.Clicked += async (_, _) => await RunAsync(TopShelfContentKind.None);
        Shiny.Maui.Controls.TvOS.TvFocus.SetIsPreferred(carouselButton, true);

        var actions = new HorizontalStackLayout
        {
            Spacing = 20,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End,
            Children = { carouselButton, sectionsButton, clearButton },
        };

        var header = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 40,
            Children =
            {
                SystemUi.Header("System  ·  TVServices", "Top Shelf",
                    "A cinematic carousel or rows of artwork above the app on the Home screen, drawn by its Top Shelf extension.",
                    Theme.Cyan),
                actions,
            },
        };
        Grid.SetColumn(actions, 1);

        var left = new VerticalStackLayout
        {
            Spacing = 32,
            Children =
            {
                SystemUi.Panel("Checks", checks),
                SystemUi.Panel("topshelf.json, read back from the App Group", json, new SolidColorBrush(Color.FromArgb("#0F111B"))),
            },
        };

        var right = SystemUi.Panel("What the Top Shelf shows", new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                preview,
                updated,
                new Label
                {
                    Text = "It shows while SampleTv is in the top row of the Home screen. Its items open shinytv://play/… and shinytv://display/… back in the app.",
                    FontSize = 22,
                    TextColor = Theme.TextMuted,
                },
            },
        });

        var columns = new Grid
        {
            ColumnDefinitions = { new(new GridLength(720)), new(GridLength.Star) },
            ColumnSpacing = 48,
            Children = { left, right },
        };
        Grid.SetColumn(right, 1);

        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Spacing = 40,
            Padding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 80),
            Children = { header, columns },
        });
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        store.LinkOpened += OnLinkOpened;
        if (started)
            return;
        started = true;

        // opening the demo publishes and verifies the sample content, so the checks show at a glance
        var kind = string.Equals(Environment.GetEnvironmentVariable("SAMPLETV_FOCUS"), "sections", StringComparison.OrdinalIgnoreCase)
            ? TopShelfContentKind.Sectioned
            : TopShelfContentKind.Carousel;
        await RunAsync(kind);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        store.LinkOpened -= OnLinkOpened;
    }

    void OnLinkOpened(object? sender, TopShelfLink link) =>
        Dispatcher.Dispatch(async () => await RunAsync(null));

    async Task RunAsync(TopShelfContentKind? publish)
    {
        var rows = new List<View>();
        var group = store.AppGroup;
        rows.Add(SystemUi.StatusRow("App Group", group ?? "not set", group == null ? StatusKind.Error : StatusKind.Ok));
        rows.Add(SystemUi.StatusRow("Container", store.FilePath is { } path ? Shorten(path) : "not available (entitlement missing?)",
            store.IsAvailable ? StatusKind.Ok : StatusKind.Error));
        rows.Add(ExtensionRow());

        TopShelfDocument? document = null;
        try
        {
            switch (publish)
            {
                case TopShelfContentKind.Carousel:
                    await store.SetCarouselAsync(TopShelfSamples.Carousel());
                    break;
                case TopShelfContentKind.Sectioned:
                    await store.SetSectionsAsync(TopShelfSamples.Sections());
                    break;
                case TopShelfContentKind.None:
                    await store.ClearAsync();
                    break;
            }
            if (publish != null)
                rows.Add(SystemUi.StatusRow("Published", publish == TopShelfContentKind.None ? "cleared · DidChange sent" : $"{publish} · DidChange sent", StatusKind.Ok));

            document = await store.GetCurrentAsync();
            rows.Add(RoundTripRow(group, document));
            rows.Add(await ProviderRowAsync());
            rows.Add(LinksRow(document));
        }
        catch (Exception ex)
        {
            rows.Add(SystemUi.StatusRow("Failed", ex.Message, StatusKind.Error));
        }

        var link = store.LastLink;
        rows.Add(SystemUi.StatusRow("Last deep link", link == null ? "none yet" : $"{link.Action} · {link.Id}", link == null ? StatusKind.Neutral : StatusKind.Ok));

        checks.Children.Clear();
        foreach (var row in rows)
            checks.Children.Add(row);

        json.Text = group == null ? "" : TopShelfStorage.ReadJson(group) ?? "(no document: tvOS shows the app's static Top Shelf image)";
        updated.Text = document == null ? "" : $"Written {document.UpdatedAt.LocalDateTime:HH:mm:ss}  ·  {document.Kind}";
        preview.Content = document switch
        {
            { Kind: TopShelfContentKind.Carousel, Carousel: { } carousel } => CarouselPreview(carousel),
            { Kind: TopShelfContentKind.Sectioned, Sections: { } sections } => SectionsPreview(sections),
            _ => EmptyPreview(),
        };
    }

    // the file the extension reads, parsed again and written again: identical bytes means nothing was lost
    static View RoundTripRow(string? group, TopShelfDocument? document)
    {
        var fileJson = group == null ? null : TopShelfStorage.ReadJson(group);
        if (document == null || fileJson == null)
            return SystemUi.StatusRow("Read back", "no document", StatusKind.Neutral);

        var again = JsonSerializer.Serialize(document, TopShelfJsonContext.Default.TopShelfDocument);
        var count = document.Carousel?.Items.Count ?? document.Sections?.Sum(s => s.Items.Count) ?? 0;
        var same = again == fileJson;
        return SystemUi.StatusRow("Read back", $"{count} items · {fileJson.Length / 1024.0:0.0} KB · {(same ? "JSON round-trips" : "JSON differs")}",
            same ? StatusKind.Ok : StatusKind.Warning);
    }

    // the extension's own code path, run in the app: ShinyTopShelfProvider reads the App Group named in Info.plist
    static async Task<View> ProviderRowAsync()
    {
        using var provider = new ShinyTopShelfProvider();
        var source = new TaskCompletionSource<ITVTopShelfContent?>();
        provider.LoadTopShelfContent(content => source.TrySetResult(content));
        var result = await source.Task;
        var text = result switch
        {
            TVTopShelfCarouselContent carousel => $"TVTopShelfCarouselContent · {carousel.Items.Length} items · {carousel.Style}",
            TVTopShelfSectionedContent sectioned => $"TVTopShelfSectionedContent · {sectioned.Sections.Length} rows · {sectioned.Sections.Sum(s => s.Items.Length)} items",
            _ => "nil (static image)",
        };
        return SystemUi.StatusRow("Provider", text, result == null ? StatusKind.Neutral : StatusKind.Ok);
    }

    // the deep links in the document parse back to the item they came from
    static View LinksRow(TopShelfDocument? document)
    {
        var (id, play, display) = document switch
        {
            { Carousel.Items: [var first, ..] } => (first.Id, first.PlayUrl, first.DisplayUrl),
            { Sections: [{ Items: [var first, ..] }, ..] } => (first.Id, first.PlayUrl, first.DisplayUrl),
            _ => (null, null, null),
        };
        if (id == null)
            return SystemUi.StatusRow("Deep links", "no items", StatusKind.Neutral);

        var playLink = TopShelfLinks.Parse(play, TopShelfSamples.Scheme);
        var displayLink = TopShelfLinks.Parse(display, TopShelfSamples.Scheme);
        var ok = playLink is { Action: TopShelfLinkAction.Play } && playLink.Id == id
            && displayLink is { Action: TopShelfLinkAction.Display } && displayLink.Id == id;
        return SystemUi.StatusRow("Deep links", $"{play} → {playLink?.Action} · {playLink?.Id}", ok ? StatusKind.Ok : StatusKind.Error);
    }

    static View ExtensionRow()
    {
        var plugins = NSBundle.MainBundle.BuiltinPluginsPath;
        var path = plugins == null ? null : System.IO.Path.Combine(plugins, "SampleTv.TopShelf.appex");
        var bundle = path != null && Directory.Exists(path) ? NSBundle.FromPath(path) : null;
        var extension = bundle?.ObjectForInfoDictionary("NSExtension") as NSDictionary;
        var point = extension?["NSExtensionPointIdentifier"]?.ToString();
        return bundle == null
            ? SystemUi.StatusRow("Extension", "SampleTv.TopShelf.appex not embedded", StatusKind.Error)
            : SystemUi.StatusRow("Extension", $"PlugIns/SampleTv.TopShelf.appex · {point}", point == "com.apple.tv-top-shelf" ? StatusKind.Ok : StatusKind.Warning);
    }

    // …/AppGroup/D5C696DF-…/Library/Application Support/Shiny/topshelf.json → AppGroup/D5C696DF…/Shiny/topshelf.json
    static string Shorten(string path)
    {
        var marker = path.IndexOf("/AppGroup/", StringComparison.Ordinal);
        if (marker < 0)
            return path;
        var parts = path[(marker + 1)..].Split('/');
        var container = parts.Length > 1 && parts[1].Length > 8 ? parts[1][..8] + "…" : parts.ElementAtOrDefault(1);
        return $"AppGroup/{container}/Shiny/{TopShelfStorage.FileName}";
    }

    // ── previews: what the Home screen draws from the document ─────────────────────────

    static View CarouselPreview(TopShelfCarousel carousel)
    {
        var item = carousel.Items[0];
        var badges = new HorizontalStackLayout { Spacing = 10 };
        foreach (var text in Badges(item))
            badges.Children.Add(Theme.Pill(text, Colors.White.WithAlpha(0.2f)));

        var copy = new VerticalStackLayout
        {
            Spacing = 12,
            Padding = new Thickness(44, 0, 0, 40),
            MaximumWidthRequest = 620,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.End,
            Children =
            {
                Theme.Eyebrow(item.ContextTitle ?? "", Theme.Cyan),
                new Label { Text = item.Title, FontSize = 52, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                badges,
                new Label { Text = item.Summary, FontSize = 22, TextColor = Colors.White.WithAlpha(0.85f), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation },
            },
        };

        var dots = new HorizontalStackLayout { Spacing = 10, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 36, 44) };
        for (var i = 0; i < carousel.Items.Count; i++)
            dots.Children.Add(SystemUi.Dot(i == 0 ? Colors.White : Colors.White.WithAlpha(0.35f), 10));

        var hero = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 22 },
            HeightRequest = 460,
            Content = new Grid
            {
                Children =
                {
                    new Image { Source = item.ImageUrl, Aspect = Aspect.AspectFill },
                    new Grid
                    {
                        Background = new LinearGradientBrush(
                            [
                                new GradientStop(Colors.Black.WithAlpha(0.85f), 0f),
                                new GradientStop(Colors.Black.WithAlpha(0.35f), 0.55f),
                                new GradientStop(Colors.Transparent, 1f),
                            ],
                            new Point(0, 0.8), new Point(1, 0.2)),
                    },
                    copy,
                    dots,
                },
            },
        };

        var strip = new HorizontalStackLayout { Spacing = 16 };
        foreach (var other in carousel.Items)
            strip.Children.Add(Thumb(other.ImageUrl, 150, 84, other.Title));

        return new VerticalStackLayout { Spacing = 18, Children = { hero, strip } };
    }

    static IEnumerable<string> Badges(TopShelfCarouselItem item)
    {
        if (item.Genre != null)
            yield return item.Genre;
        if (item.Duration is { } duration)
            yield return duration.Hours > 0 ? $"{duration.Hours} hr {duration.Minutes} min" : $"{duration.Minutes} min";
        if (item.MediaOptions.HasFlag(TopShelfMediaOptions.UltraHD4K))
            yield return "4K";
        if (item.MediaOptions.HasFlag(TopShelfMediaOptions.DolbyVision))
            yield return "Dolby Vision";
        if (item.MediaOptions.HasFlag(TopShelfMediaOptions.DolbyAtmos))
            yield return "Atmos";
        if (item.MediaOptions.HasFlag(TopShelfMediaOptions.ClosedCaptions))
            yield return "CC";
    }

    static View SectionsPreview(IReadOnlyList<TopShelfSection> sections)
    {
        var stack = new VerticalStackLayout { Spacing = 22 };
        foreach (var section in sections)
        {
            var (width, height) = section.Shape switch
            {
                TopShelfImageShape.Landscape => (274.0, 154.0),
                TopShelfImageShape.Square => (154.0, 154.0),
                _ => (148.0, 222.0),
            };
            var row = new HorizontalStackLayout { Spacing = 18 };
            foreach (var item in section.Items.Take(section.Shape == TopShelfImageShape.Landscape ? 3 : 5))
                row.Children.Add(ItemPreview(item, width, height));
            stack.Children.Add(new Label { Text = section.Title, FontSize = 26, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary });
            stack.Children.Add(row);
        }
        return stack;
    }

    static View ItemPreview(TopShelfItem item, double width, double height)
    {
        var grid = new Grid { WidthRequest = width, HeightRequest = height };
        grid.Children.Add(new Image { Source = item.ImageUrl, Aspect = Aspect.AspectFill });
        if (item.PlaybackProgress is { } progress)
        {
            var track = new Grid
            {
                HeightRequest = 6,
                VerticalOptions = LayoutOptions.End,
                Margin = new Thickness(14, 0, 14, 14),
                BackgroundColor = Colors.White.WithAlpha(0.3f),
            };
            track.Children.Add(new BoxView { Color = Colors.White, WidthRequest = (width - 28) * progress, HorizontalOptions = LayoutOptions.Start });
            grid.Children.Add(track);
        }
        return new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Content = grid,
        };
    }

    static View Thumb(string? image, double width, double height, string? title) => new VerticalStackLayout
    {
        Spacing = 6,
        Children =
        {
            new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                WidthRequest = width,
                HeightRequest = height,
                Content = new Image { Source = image, Aspect = Aspect.AspectFill },
            },
            new Label { Text = title, FontSize = 18, TextColor = Theme.TextSecondary, WidthRequest = width, LineBreakMode = LineBreakMode.TailTruncation },
        },
    };

    static View EmptyPreview() => new Border
    {
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 22 },
        HeightRequest = 300,
        Background = Theme.Gradient(Color.FromArgb("#1F2333"), Color.FromArgb("#0F111B")),
        Content = new Label
        {
            Text = "No dynamic content: the Home screen shows the app's static Top Shelf image.",
            FontSize = 26,
            TextColor = Theme.TextMuted,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        },
    };
}
