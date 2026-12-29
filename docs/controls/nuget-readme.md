# Shiny.Maui.Controls for MAUI Platforms (beta)

[Shiny.Maui.Controls](https://shinylib.net/controls/) on the .NET MAUI backends of
[MAUI Platforms](https://github.com/shinyorg/mauiplatforms): the browser (Platform.Maui.Web), Apple TV
(Platform.Maui.TvOS) and the drawn backends (Skia, Impeller and Microsoft.Maui.Graphics, through Platform.Maui.Drawn).
Each package adds one backend's handlers to a Shiny package: reference the Shiny package as usual, add the backend
package below, and call its registration after the Shiny one.

| Package | For | Registration |
|---|---|---|
| Shiny.Maui.Controls.Web | Shiny.Maui.Controls in the browser: StaggeredGrid, VirtualizedGrid, CarouselGallery, window file drop, keyboard shortcut keys | `UseShinyControlsWeb()` |
| Shiny.Maui.Controls.Camera.Web | CameraView in the browser (getUserMedia, MediaRecorder) | `UseShinyCameraWeb()` |
| Shiny.Maui.Controls.MediaElement.Web | MediaElement and VideoText in the browser (the HTML video element) | `UseShinyMediaElementWeb()` |
| Shiny.Maui.Controls.Office.Web | The Office editors and Spreadsheet in the browser: keyboard, file open and save | `UseShinyOfficeWeb()` |
| Shiny.Maui.Controls.Drawn | Shiny.Maui.Controls on every drawn backend | `UseShinyControlsDrawn()` |
| Shiny.Maui.Controls.Camera.Drawn | CameraView on every drawn backend, the preview drawn in the scene | `UseShinyCameraDrawn()` |
| Shiny.Maui.Controls.MediaElement.Drawn | MediaElement and VideoText on every drawn backend, the video drawn in the scene | `UseShinyMediaElementDrawn()` |
| Shiny.Maui.Controls.Office.Skia | The Office editors and Spreadsheet on the Skia backend (and its browser File menu) | `UseShinyOfficeSkia()` |
| Shiny.Maui.Controls.TvOS | Controls for Apple TV: cards and shelves, the program guide, player overlays, focus and remote helpers, Top Shelf and Now Playing | `UseShinyTvControls()` |
| Shiny.Maui.Controls.TvOS.TopShelf | The Top Shelf model shared by a tvOS app and its Top Shelf extension (no MAUI dependency) | — |

## Getting started

```csharp
// The browser
builder
    .UseMauiAppWeb(_ => new App())
    .UseShinyControls()
    .UseShinyControlsWeb();

// A drawn backend: its adapter first (UseDrawnSkia(), UseDrawnImpeller() or UseDrawnGraphics())
builder
    .UseMauiAppSkiaIos(_ => new App())
    .UseShinyControls()
    .UseDrawnSkia()
    .UseShinyControlsDrawn()
    .UseShinyCameraDrawn()
    .UseShinyMediaElementDrawn();
```

These packages are built against a specific Shiny.Maui.Controls version (see each package's dependencies): use that
version. Documentation: [shinylib.net/mauiplatforms](https://shinylib.net/mauiplatforms/).
