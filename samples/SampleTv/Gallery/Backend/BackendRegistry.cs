using Sample.Gallery.Backend;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddBackend(List<GalleryEntry> entries) =>
        entries.Add(new("backend-layouts", "Backend layouts", "FlexLayout wrapping inside a stack; BoxView gradients.", "tvOS backend", () => new BackendLayoutsPage()));
}
