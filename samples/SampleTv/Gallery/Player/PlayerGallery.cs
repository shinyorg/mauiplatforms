namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddPlayer(List<GalleryEntry> entries)
    {
        entries.Add(new GalleryEntry("transport-bar", "Transport bar", "The player's scrub bar: chapters, buffer, thumbnails while scrubbing, and live with a rewind window.", "Player", () => new TransportBarDemoPage()));
        entries.Add(new GalleryEntry("player-overlay", "Player info overlay", "The glass info panel that slides up over video: title, pills, scrub bar, and Info / Subtitles / Audio tabs.", "Player", () => new PlayerOverlayDemoPage()));
    }
}
