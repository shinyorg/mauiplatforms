using Sample.Gallery.Backend;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddBackend(List<GalleryEntry> entries)
    {
        entries.Add(new("backend-layouts", "Backend layouts", "FlexLayout wrapping inside a stack; BoxView gradients.", "tvOS backend", () => new BackendLayoutsPage()));
        entries.Add(new("backend-dynamic", "Backend growing content", "Rows added after layout inside a Border in a ScrollView.", "tvOS backend", () => new BackendDynamicPage()));
        entries.Add(new("backend-canvas", "Backend canvas", "Attributed text, shadows under rotation, EXIF orientation, Select as a touch.", "tvOS backend", () => new BackendCanvasPage()));
    }
}
