using System.Text.Json.Serialization;

namespace Shiny.Maui.Controls.TvOS.TopShelf;

/// <summary>What the Top Shelf shows.</summary>
public enum TopShelfContentKind
{
    /// <summary>Nothing: tvOS falls back to the app's static Top Shelf image.</summary>
    None,

    /// <summary>The cinematic full-screen carousel (<see cref="TopShelfCarousel"/>).</summary>
    Carousel,

    /// <summary>Rows of artwork (<see cref="TopShelfSection"/>).</summary>
    Sectioned,
}

/// <summary>How a carousel item presents itself when it is in front.</summary>
public enum TopShelfCarouselStyle
{
    /// <summary>Title and Play / More Info buttons.</summary>
    Actions,

    /// <summary>Title, summary, genre, duration and the named attributes (cast, director...).</summary>
    Details,
}

/// <summary>The artwork shape of a sectioned row.</summary>
public enum TopShelfImageShape
{
    /// <summary>2:3 movie poster (404 x 608 at 1x).</summary>
    Poster,

    /// <summary>1:1 (308 x 308 at 1x): albums, channels, podcasts.</summary>
    Square,

    /// <summary>16:9 (548 x 308 at 1x): episodes, clips, the HDTV shape.</summary>
    Landscape,
}

/// <summary>Badges a carousel item shows (4K, HDR, Dolby Atmos, CC...).</summary>
[Flags]
public enum TopShelfMediaOptions
{
    None = 0,
    HD = 1,
    UltraHD4K = 2,
    Hdr = 4,
    DolbyVision = 8,
    DolbyAtmos = 16,
    ClosedCaptions = 32,
    Sdh = 64,
    AudioDescription = 128,
}

/// <summary>
/// The whole Top Shelf: written by the app (<c>ITopShelfStore</c>) to the App Group container, read by the Top Shelf
/// extension (<see cref="ShinyTopShelfProvider"/>).
/// </summary>
public sealed record TopShelfDocument
{
    /// <summary>Bumped if the document's shape ever changes incompatibly.</summary>
    public int Version { get; init; } = 1;

    public TopShelfContentKind Kind { get; init; }

    /// <summary>Set when <see cref="Kind"/> is <see cref="TopShelfContentKind.Carousel"/>.</summary>
    public TopShelfCarousel? Carousel { get; init; }

    /// <summary>Set when <see cref="Kind"/> is <see cref="TopShelfContentKind.Sectioned"/>.</summary>
    public IReadOnlyList<TopShelfSection>? Sections { get; init; }

    /// <summary>When the app wrote it.</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>The cinematic carousel: up to about ten full-screen items, the one in front with its details.</summary>
public sealed record TopShelfCarousel
{
    public TopShelfCarouselStyle Style { get; init; } = TopShelfCarouselStyle.Actions;
    public IReadOnlyList<TopShelfCarouselItem> Items { get; init; } = [];
}

/// <summary>One full-screen carousel item.</summary>
public sealed record TopShelfCarouselItem
{
    /// <summary>Stable id: tvOS uses it to keep the same item in front when the content changes.</summary>
    public required string Id { get; init; }

    public string? Title { get; init; }

    /// <summary>The small line above the title, e.g. "Continue Watching" or "New Episode".</summary>
    public string? ContextTitle { get; init; }

    public string? Summary { get; init; }
    public string? Genre { get; init; }
    public TimeSpan? Duration { get; init; }
    public DateTimeOffset? CreationDate { get; init; }

    /// <summary>The full-screen background: 1920 x 1080 at 1x (3840 x 2160 for 2x).</summary>
    public string? ImageUrl { get; init; }

    /// <summary>A 2x (4K) version of <see cref="ImageUrl"/>; the 1x image is used when it's missing.</summary>
    public string? ImageUrl2x { get; init; }

    /// <summary>A short muted video tvOS plays behind the item after a moment in front (HLS or an mp4 URL).</summary>
    public string? PreviewVideoUrl { get; init; }

    /// <summary>Opened by the Play button or a Play/Pause press: usually <see cref="TopShelfLinks.Play"/>.</summary>
    public string? PlayUrl { get; init; }

    /// <summary>Opened by a click or the More Info button: usually <see cref="TopShelfLinks.Display"/>.</summary>
    public string? DisplayUrl { get; init; }

    public TopShelfMediaOptions MediaOptions { get; init; }

    /// <summary>Shown by the <see cref="TopShelfCarouselStyle.Details"/> style, e.g. "Starring" = ["A", "B"].</summary>
    public IReadOnlyList<TopShelfNamedAttribute>? Attributes { get; init; }
}

/// <summary>A labelled list of values on a carousel item ("Starring", "Director").</summary>
public sealed record TopShelfNamedAttribute(string Name, IReadOnlyList<string> Values);

/// <summary>A titled row of artwork.</summary>
public sealed record TopShelfSection
{
    public string? Title { get; init; }
    public TopShelfImageShape Shape { get; init; } = TopShelfImageShape.Poster;
    public IReadOnlyList<TopShelfItem> Items { get; init; } = [];
}

/// <summary>One piece of artwork in a sectioned row.</summary>
public sealed record TopShelfItem
{
    public required string Id { get; init; }
    public string? Title { get; init; }
    public string? ImageUrl { get; init; }
    public string? ImageUrl2x { get; init; }
    public string? PlayUrl { get; init; }
    public string? DisplayUrl { get; init; }

    /// <summary>0..1: draws a progress bar over the artwork (Continue Watching).</summary>
    public double? PlaybackProgress { get; init; }
}

/// <summary>Source-generated JSON for the Top Shelf document: no reflection, so it trims and AOT-compiles.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(TopShelfDocument))]
public sealed partial class TopShelfJsonContext : JsonSerializerContext;
