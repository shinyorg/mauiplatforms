using Sample.Gallery.Guide;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddGuide(List<GalleryEntry> entries)
    {
        entries.Add(new("guide", "Program Guide", "The EPG: Left/Right step half an hour, Up/Down keep the time, pinned channels, ruler and now-line.", "Guide", () => new GuidePage()));
        entries.Add(new("mini-guide", "Mini Guide", "Now and next for every channel in one row over video.", "Guide", () => new MiniGuidePage()));
    }
}
