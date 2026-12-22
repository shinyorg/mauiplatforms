namespace Sample.Gallery;

/// <summary>One demo in the Shiny TV gallery.</summary>
/// <param name="Key">Stable id: SAMPLETV_PAGE=&lt;key&gt; opens it directly (for headless snapshots).</param>
public sealed record GalleryEntry(string Key, string Title, string Description, string Area, Func<Page> Create);

/// <summary>
/// Every feature area adds its demos in its own partial method (in its own Gallery/&lt;Area&gt; folder), so the
/// areas stay independent of each other.
/// </summary>
public static partial class GalleryRegistry
{
    public static IReadOnlyList<GalleryEntry> All { get; } = Build();

    static List<GalleryEntry> Build()
    {
        var entries = new List<GalleryEntry>();
        AddFocus(entries);
        AddCards(entries);
        AddShelves(entries);
        AddGuide(entries);
        AddPlayer(entries);
        AddMultiview(entries);
        AddNavigation(entries);
        AddAdapted(entries);
        AddGraphics(entries);
        AddSystem(entries);
        AddBackend(entries);
        AddPages(entries);
        return entries;
    }

    public static GalleryEntry? Find(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : All.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase));

    static partial void AddFocus(List<GalleryEntry> entries);
    static partial void AddCards(List<GalleryEntry> entries);
    static partial void AddShelves(List<GalleryEntry> entries);
    static partial void AddGuide(List<GalleryEntry> entries);
    static partial void AddPlayer(List<GalleryEntry> entries);
    static partial void AddMultiview(List<GalleryEntry> entries);
    static partial void AddNavigation(List<GalleryEntry> entries);
    static partial void AddAdapted(List<GalleryEntry> entries);
    static partial void AddGraphics(List<GalleryEntry> entries);
    static partial void AddSystem(List<GalleryEntry> entries);
    static partial void AddBackend(List<GalleryEntry> entries);
    static partial void AddPages(List<GalleryEntry> entries);
}
