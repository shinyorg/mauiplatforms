using Shiny.Maui.Controls.TvOS.TopShelf;

namespace Sample.Gallery.SystemDemos;

/// <summary>Top Shelf content built from the sample catalog.</summary>
static class TopShelfSamples
{
    /// <summary>SampleTv's url scheme (CFBundleURLTypes in tvOS/Info.plist).</summary>
    public const string Scheme = "shinytv";

    // Apple's public HLS sample stream: tvOS plays it muted behind the carousel item after a moment
    const string PreviewVideo = "https://devstreaming-cdn.apple.com/videos/streaming/examples/img_bipbop_adv_example_fmp4/master.m3u8";

    public static TopShelfCarousel Carousel() => new()
    {
        Style = TopShelfCarouselStyle.Details,
        Items = Catalog.Shows.Take(6).Select((show, index) => new TopShelfCarouselItem
        {
            Id = show.Seed,
            Title = show.Title,
            ContextTitle = show.Progress > 0 ? "Continue Watching" : "New on Shiny TV",
            Summary = show.Synopsis,
            Genre = show.Genre,
            Duration = ParseRuntime(show.Runtime),
            CreationDate = new DateTimeOffset(show.Year, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ImageUrl = $"https://picsum.photos/seed/{show.Seed}-wide/1920/1080",
            PreviewVideoUrl = index == 0 ? PreviewVideo : null,
            PlayUrl = TopShelfLinks.Play(Scheme, show.Seed),
            DisplayUrl = TopShelfLinks.Display(Scheme, show.Seed),
            MediaOptions = index % 2 == 0
                ? TopShelfMediaOptions.UltraHD4K | TopShelfMediaOptions.DolbyVision | TopShelfMediaOptions.DolbyAtmos | TopShelfMediaOptions.ClosedCaptions
                : TopShelfMediaOptions.HD | TopShelfMediaOptions.ClosedCaptions,
            Attributes = [new TopShelfNamedAttribute("Rated", [show.Rating])],
        }).ToList(),
    };

    public static IReadOnlyList<TopShelfSection> Sections() =>
    [
        new()
        {
            Title = "Continue Watching",
            Shape = TopShelfImageShape.Landscape,
            Items = Catalog.ContinueWatching.Select(show => new TopShelfItem
            {
                Id = show.Seed,
                Title = show.Title,
                ImageUrl = $"https://picsum.photos/seed/{show.Seed}-wide/548/308",
                ImageUrl2x = $"https://picsum.photos/seed/{show.Seed}-wide/1096/616",
                PlaybackProgress = show.Progress,
                PlayUrl = TopShelfLinks.Play(Scheme, show.Seed),
                DisplayUrl = TopShelfLinks.Display(Scheme, show.Seed),
            }).ToList(),
        },
        new()
        {
            Title = "Top Picks",
            Shape = TopShelfImageShape.Poster,
            Items = Catalog.TopPicks.Select(show => new TopShelfItem
            {
                Id = show.Seed,
                Title = show.Title,
                ImageUrl = $"https://picsum.photos/seed/{show.Seed}/404/608",
                ImageUrl2x = $"https://picsum.photos/seed/{show.Seed}/808/1216",
                PlayUrl = TopShelfLinks.Play(Scheme, show.Seed),
                DisplayUrl = TopShelfLinks.Display(Scheme, show.Seed),
            }).ToList(),
        },
    ];

    /// <summary>"2h 4m" or "1h 52m" as a duration; series ("8 episodes") have none.</summary>
    static TimeSpan? ParseRuntime(string runtime)
    {
        var parts = runtime.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hours = parts.Where(p => p.EndsWith('h')).Select(p => int.TryParse(p.TrimEnd('h'), out var h) ? h : 0).Sum();
        var minutes = parts.Where(p => p.EndsWith('m')).Select(p => int.TryParse(p.TrimEnd('m'), out var m) ? m : 0).Sum();
        return hours == 0 && minutes == 0 ? null : new TimeSpan(hours, minutes, 0);
    }
}
