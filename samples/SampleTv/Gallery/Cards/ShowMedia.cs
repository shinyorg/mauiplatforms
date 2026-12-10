using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>The sample catalog's shows as the media items the TV cards, shelves and hero take.</summary>
public static class ShowMedia
{
    public static readonly string[] Cast =
    [
        "Maya Okafor", "Theo Lindqvist", "Priya Raman", "Jonah Reyes", "Ines Duarte", "Kenji Watanabe", "Lena Novak", "Sam Achebe",
    ];

    /// <summary>A show as a <see cref="TvMediaItem"/> (its <c>Source</c> is the show).</summary>
    public static TvMediaItem From(Show show) => new(show.Title, show.Genre, show.PosterUrl, show.Progress, BadgeFor(show))
    {
        BackdropImage = show.BackdropUrl,
        Eyebrow = EyebrowFor(show),
        Metadata = $"{show.Rating}  ·  {show.Year}  ·  {show.Genre}  ·  {show.Runtime}",
        Description = show.Synopsis,
        Source = show,
    };

    /// <summary>The same show with its wide artwork on the card (landscape shelves).</summary>
    public static TvMediaItem Wide(Show show) => From(show) with
    {
        Image = show.BackdropUrl,
        Subtitle = show.Progress > 0 ? $"{Math.Round((1 - show.Progress) * 100)}% left" : show.Runtime,
    };

    /// <summary>For an <c>ItemMapper</c>: shows map with <see cref="From"/>.</summary>
    public static ITvMediaItem Map(object item) => item switch { Show show => From(show), ITvMediaItem media => media, _ => new TvMediaItem(item.ToString()) };

    public static ITvMediaItem MapWide(object item) => item switch { Show show => Wide(show), ITvMediaItem media => media, _ => new TvMediaItem(item.ToString()) };

    static string? BadgeFor(Show show) => show.Year >= 2025 ? "New" : show.Genre == "Nature" ? "4K" : null;

    static string EyebrowFor(Show show) => show.Year >= 2025 ? "New Season" : show.Progress > 0 ? "Continue Watching" : "Shiny+ Original";
}
