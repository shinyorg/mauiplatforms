using Sample.Gallery.Graphics;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddGraphics(List<GalleryEntry> entries)
    {
        const string area = "Graphics & animation";
        entries.Add(new GalleryEntry("graphics-canvas", "Canvas test sheet",
            "GraphicsView on CoreGraphics: strokes, arcs, gradients, text, clipping, shadows, images and transforms.",
            area, () => new CanvasTestPage()));
        entries.Add(new GalleryEntry("graphics-animation", "MAUI animations",
            "FadeTo, ScaleTo, TranslateTo, RotateTo and a custom Animation, ticked by CADisplayLink on the main thread.",
            area, () => new AnimationDemoPage()));
        entries.Add(new GalleryEntry("shiny-drawn", "Shiny drawn controls",
            "Shiny's GraphicsView controls on Apple TV: animated backgrounds, gauge, border beam, confetti, skeleton, progress line.",
            area, () => new ShinyDrawnPage()));
    }
}
