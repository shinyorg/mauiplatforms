---
name: shiny-maui-platform-controls
description: Use Shiny.Maui.Controls (and its Camera, MediaElement and Office add-ons) on the MAUI Platforms backends - the browser (Platform.Maui.Web), the drawn backends (Skia, Impeller, Maui.Graphics through Platform.Maui.Drawn) and Apple TV - with the ten Shiny.Maui.Controls.* backend packages from shinyorg/mauiplatforms (Web, Camera.Web, MediaElement.Web, Office.Web, Drawn, Camera.Drawn, MediaElement.Drawn, Office.Skia, TvOS, TvOS.TopShelf), which registration replaces which, call order, and what each backend still lacks
auto_invoke: true
triggers:
  - shiny controls web
  - shiny controls browser
  - shiny controls skia
  - shiny controls impeller
  - shiny controls drawn
  - shiny controls tvos
  - shiny controls apple tv
  - Shiny.Maui.Controls.Web
  - Shiny.Maui.Controls.Camera.Web
  - Shiny.Maui.Controls.MediaElement.Web
  - Shiny.Maui.Controls.Office.Web
  - Shiny.Maui.Controls.Drawn
  - Shiny.Maui.Controls.Camera.Drawn
  - Shiny.Maui.Controls.MediaElement.Drawn
  - Shiny.Maui.Controls.Office.Skia
  - Shiny.Maui.Controls.TvOS
  - Shiny.Maui.Controls.TvOS.TopShelf
  - UseShinyControlsWeb
  - UseShinyCameraWeb
  - UseShinyMediaElementWeb
  - UseShinyOfficeWeb
  - UseShinyControlsDrawn
  - UseShinyCameraDrawn
  - UseShinyMediaElementDrawn
  - UseShinyOfficeSkia
  - UseShinyTvControls
  - CameraView web
  - MediaElement web
  - VideoText web
  - FrostedGlassView skia
  - StaggeredGrid web
  - OfficeFontRegistry
---

# Shiny controls on MAUI Platforms backends

You are an expert in running [Shiny.Maui.Controls](https://shinylib.net/controls/) on the custom backends of
shinyorg/mauiplatforms. The controls themselves (TableView, FloatingPanel, Toast, ChatView, schedulers, Office, Camera,
MediaElement, ...) are documented by the **`shiny-controls`** skill: use it for the controls' APIs and XAML. This
skill only covers the extra backend package and registration each backend needs.

## When to Use This Skill

- An app on `Platform.Maui.Web`, a drawn backend or `Platform.Maui.TvOS` uses Shiny.Maui.Controls or its add-ons
- A Shiny control renders blank, throws "no handler", or misses keyboard/file drop on one of these backends

## The rule

Reference the Shiny package as usual, add the backend package, and call the backend registration **after** the Shiny
one (or **instead of** it where marked). All registrations are in the `Shiny` namespace.

| Package | Backend | Registration | Replaces |
|---|---|---|---|
| `Shiny.Maui.Controls.Web` | DOM web | `UseShinyControlsWeb(Action<FileDropOptions>? = null)` after `UseShinyControls()` | adds StaggeredGrid, VirtualizedGrid, CarouselGallery, keyboard shortcut keys, window file drop |
| `Shiny.Maui.Controls.Camera.Web` | DOM web | `UseShinyCameraWeb(Action<MediaServiceOptions>? = null)` | **instead of** `UseShinyCamera()` |
| `Shiny.Maui.Controls.MediaElement.Web` | DOM web | `UseShinyMediaElementWeb()` | **instead of** `UseShinyMediaElement()` (MediaElement + VideoText) |
| `Shiny.Maui.Controls.Office.Web` | DOM web | `UseShinyOfficeWeb()` | **instead of** `UseShinyOffice()` + `UseSkiaSharpWeb()` (needs `Platform.Maui.Web.SkiaSharp`) |
| `Shiny.Maui.Controls.Drawn` | Skia, Impeller, Maui.Graphics (incl. web heads) | `UseShinyControlsDrawn()` after `UseShinyControls()` and the drawn adapter | adds StaggeredGrid, VirtualizedGrid, CarouselGallery, FrostedGlassView blur, shortcut keys, borderless fields, chat editor, Gantt drags, browser file drop |
| `Shiny.Maui.Controls.Camera.Drawn` | drawn backends | `UseShinyCameraDrawn()` after the host and adapter | **instead of** `UseShinyCamera()` |
| `Shiny.Maui.Controls.MediaElement.Drawn` | drawn backends | `UseShinyMediaElementDrawn()` after the host and adapter | **instead of** `UseShinyMediaElement()` |
| `Shiny.Maui.Controls.Office.Skia` | **Skia only** (native and web heads) | `UseShinyOfficeSkia()` | **instead of** `UseShinyOffice()` + `UseSkiaSharpSkia()` (needs `Platform.Maui.Skia.SkiaSharp`) |
| `Shiny.Maui.Controls.TvOS` | Apple TV | `UseShinyTvControls(configureShiny, configure)` | calls `UseShinyControls()` itself |
| `Shiny.Maui.Controls.TvOS.TopShelf` | tvOS Top Shelf extension | none (model + `ShinyTopShelfProvider`) | |

**Release status:** these ten packages have their own version (`controls-vX.Y.Z` tags); the first release,
**1.0.0-beta.1, is pending**. Until it's on nuget.org, reference the projects under `src/Shiny.Maui.Controls.*` from a
clone. They are built against a specific `Shiny.Maui.Controls` version (3.1.1 at the time of writing; see each
package's dependencies) and some reach internals with `UnsafeAccessor`: **use exactly that Shiny.Maui.Controls
version**.

## Setup

### Browser (DOM)

```csharp
builder
    .UseMauiAppWeb<App>()
    .UseWebEssentials()
    .UseShinyControls()
    .UseShinyControlsWeb()          // before UseShinyDesktop(cfg => cfg.UseFileDrop()) if used
    .UseShinyCameraWeb()
    .UseShinyMediaElementWeb()
    .UseShinyOfficeWeb();           // don't call UseSkiaSharpWeb() again afterwards
```

### Drawn backends (any host)

```csharp
builder
    .UseMauiAppSkiaIos(_ => new App())   // or UseMauiAppImpeller..., UseMauiAppMg...
    .UseShinyControls()
    .UseDrawnSkia()                      // or UseDrawnImpeller(), UseDrawnGraphics()
    .UseShinyControlsDrawn()
    .UseShinyCameraDrawn()
    .UseShinyMediaElementDrawn();
    // Skia only, instead of UseShinyOffice() + UseSkiaSharpSkia():
    // .UseShinyOfficeSkia();
```

Shiny.Maui.Controls and its add-ons have native-handler builds for iOS/Android/macOS; the drawn hosts swap them for
their portable `net11.0` builds automatically (they are in the hosts' default `SkiaPortablePackage` /
`ImpellerPortablePackage` / `MgPortablePackage` lists).

### Apple TV

```csharp
builder.UseTvOSMauiApp<App>();
builder.UseShinyTvControls();
```

See the `shiny-maui-tvos` skill for the tvOS controls and Top Shelf.

## Code Generation Rules

1. Keep the order: host registration → Essentials → `UseShinyControls()` → drawn adapter (drawn only) → backend
   packages.
2. Never call both `UseShinyCamera()` and `UseShinyCameraWeb()`/`UseShinyCameraDrawn()` (same for MediaElement and
   Office): the backend call replaces the stock one.
3. Office on the DOM web backend: register fonts with `OfficeFontRegistry.Default` (Skia on the web has no system
   fonts) or text draws in a monospace fallback; it needs `wasm-tools` (SkiaSharp and HarfBuzz link into the wasm).
4. Office, FloorPlan and other SkiaSharp-drawn controls **don't run on Impeller or Maui.Graphics** (no SkiaSharp);
   gate them with `OperatingSystem.IsSkia()` or leave them out of those heads.
5. Camera/MediaElement on drawn heads need the usual permissions: `NSCameraUsageDescription` /
   `NSMicrophoneUsageDescription` in an `Info.plist` on Apple hosts, `CAMERA` / `RECORD_AUDIO` on Android. Browsers
   allow the camera only over HTTPS or localhost.

## Known gaps

- Camera on the web and drawn backends: no modal `IMediaService` capture flow (drawn: it registers by type, which the
  no-reflection rule forbids); web also lacks frame analyzers, flash, focus and drawn effects.
- Web: SignaturePad PNG export is empty, ImageEditor can't show images (MAUI `net11.0` `PlatformImage`), indeterminate
  ProgressBar doesn't animate, DataGrid inline editing doesn't appear. Dropped files have no `FullPath`
  (use `OpenReadAsync`). Keyboard shortcut `Primary` is Ctrl in the browser, also on a Mac.
- `CarouselGallery.IsInfinite` isn't supported on the web.
- Maui.Graphics: FrostedGlassView shows no blur (ICanvas has none).
