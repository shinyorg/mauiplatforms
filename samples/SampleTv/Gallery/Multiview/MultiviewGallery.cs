namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddMultiview(List<GalleryEntry> entries) =>
        entries.Add(new GalleryEntry("multiview", "Multiview", "Up to nine live channels in Apple's arrangements; Select gives a channel the sound and brings it forward.", "Multiview", () => new MultiviewDemoPage()));
}
