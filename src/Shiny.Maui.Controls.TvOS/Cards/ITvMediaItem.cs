namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// What a card, a shelf or the hero shows for one title. Implement it on your own model, wrap your model in a
/// <see cref="TvMediaItem"/>, or give the shelf an <c>ItemMapper</c> that turns your items into one (no reflection
/// is used to read your items).
/// </summary>
public interface ITvMediaItem
{
    string? Title { get; }
    string? Subtitle { get; }

    /// <summary>The card artwork: an http(s) URL, a file path or a bundle image name (see <see cref="ITvImageLoader"/>).</summary>
    string? Image { get; }

    /// <summary>Wide artwork for the hero, when it differs from <see cref="Image"/>.</summary>
    string? BackdropImage { get; }

    /// <summary>A title-treatment (logo) image the hero shows instead of the title text.</summary>
    string? LogoImage { get; }

    /// <summary>How much has been watched, 0..1; above 0 the card shows a progress bar (continue watching).</summary>
    double Progress { get; }

    /// <summary>A short badge on the artwork, e.g. "4K", "NEW" or "LIVE".</summary>
    string? Badge { get; }

    /// <summary>The hero's small line above the title, e.g. "New Season".</summary>
    string? Eyebrow { get; }

    /// <summary>The hero's metadata line, e.g. "2025 · Sci-Fi · 8 episodes".</summary>
    string? Metadata { get; }

    /// <summary>The hero's description.</summary>
    string? Description { get; }
}

/// <summary>A ready-made <see cref="ITvMediaItem"/>; <see cref="Source"/> keeps the model it came from.</summary>
public record TvMediaItem(
    string? Title,
    string? Subtitle = null,
    string? Image = null,
    double Progress = 0,
    string? Badge = null) : ITvMediaItem
{
    public string? BackdropImage { get; init; }
    public string? LogoImage { get; init; }
    public string? Eyebrow { get; init; }
    public string? Metadata { get; init; }
    public string? Description { get; init; }

    /// <summary>Your own item this one stands for (handed back in selection and focus events).</summary>
    public object? Source { get; init; }
}

static class TvMediaItems
{
    /// <summary>The media item for <paramref name="item"/>: the mapper's answer, the item itself, or its text.</summary>
    public static ITvMediaItem? Map(object? item, Func<object, ITvMediaItem>? mapper) => item switch
    {
        null => null,
        _ when mapper != null => mapper(item),
        ITvMediaItem media => media,
        string text => new TvMediaItem(text),
        _ => new TvMediaItem(item.ToString()),
    };

    /// <summary>The model a media item stands for (what selection events hand back).</summary>
    public static object? Unwrap(object? item) => item is TvMediaItem { Source: { } source } ? source : item;

    public static string AccessibilityLabel(ITvMediaItem? item)
    {
        if (item == null)
            return string.Empty;
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.Title))
            parts.Add(item.Title!);
        if (!string.IsNullOrWhiteSpace(item.Subtitle))
            parts.Add(item.Subtitle!);
        if (!string.IsNullOrWhiteSpace(item.Badge))
            parts.Add(item.Badge!);
        if (item.Progress > 0)
            parts.Add($"{Math.Round(Math.Clamp(item.Progress, 0, 1) * 100)}% watched");
        return string.Join(", ", parts);
    }
}
