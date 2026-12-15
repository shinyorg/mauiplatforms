# Shiny.Maui.Controls.Drawn (beta)

[Shiny.Maui.Controls](https://shinylib.net/controls/) on every drawn .NET MAUI backend (Skia, Impeller and
Microsoft.Maui.Graphics), written once on [Platform.Maui.Drawn](https://shinylib.net/mauiplatforms/drawn/):

- `StaggeredGrid`, `VirtualizedGrid` and `CarouselGallery`, built from views the backends already draw
- `FrostedGlassView` with a real blur of what lies beneath it
- The key source for keyboard shortcuts
- Borderless text fields and the chat composer's editor, drawn without the field's own frame
- The Gantt chart's bar drags
- In a browser: window file drop (`IFileDropService` over the page's drag events)

## Getting started

Reference this package and your backend's drawn adapter (`Platform.Maui.Drawn.Skia`, `.Impeller` or `.Graphics`),
then call `UseShinyControlsDrawn()` after `UseShinyControls()` and the adapter:

```csharp
builder
    .UseMauiAppSkiaIos(_ => new App())
    .UseShinyControls()
    .UseDrawnSkia()            // or UseDrawnImpeller(), UseDrawnGraphics()
    .UseShinyControlsDrawn();
```

It is built against a specific Shiny.Maui.Controls version (see the package's dependencies): use that version.
