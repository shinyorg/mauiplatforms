using Sample.Gallery.SystemDemos;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddSystem(List<GalleryEntry> entries)
    {
        entries.Add(new GalleryEntry("top-shelf", "Top Shelf",
            "Publish a cinematic carousel or rows of artwork to the Home screen through the Top Shelf extension.",
            "System", () => new TopShelfDemoPage()));
        entries.Add(new GalleryEntry("now-playing", "Now Playing",
            "System Now Playing info, Control Center and Siri remote commands for a MAUI app.",
            "System", () => new NowPlayingDemoPage()));
        entries.Add(new GalleryEntry("gamepad", "Game Controllers",
            "Connected controllers, the buttons the focus engine leaves free, and page shortcuts (L1 / R1, Y).",
            "System", () => new GamepadDemoPage()));
    }
}
