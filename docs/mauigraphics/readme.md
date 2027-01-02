# Platform.Maui.Graphics: a MAUI backend drawn by Microsoft.Maui.Graphics

A standalone .NET MAUI backend whose windows are drawn through Microsoft.Maui.Graphics' `ICanvas` on each
platform's own 2D API, with no native graphics library (HarfBuzz is the only native dependency, for text shaping):

| Platform | Canvas | Host |
|---|---|---|
| Web (WebAssembly) | `WebCanvas2D`: commands encoded per frame, replayed by JS onto an HTML Canvas 2D context, which browsers draw on the GPU | one `<canvas>` |
| macOS, iOS | Maui.Graphics' CoreGraphics `PlatformCanvas` | `NSView` / `UIView` drawn in drawRect |
| Android | Maui.Graphics' Android `PlatformCanvas` over `Surface.lockHardwareCanvas` (GPU) | `SurfaceView`, Choreographer frames |
| Linux | `CairoCanvas` (Maui.Graphics ships no Linux canvas) | GTK 4 `DrawingArea` (GirCore) |
| Windows | `GdiCanvas` over GDI+ (Maui.Graphics' Win2D canvas needs the Windows App SDK, which this plain Win32 host avoids) | HWND, blitted with SetDIBitsToDevice |

It began as a copy of the Impeller backend, whose drawing layer (`RenderPaint`, `RenderPath`, `RenderImage`...) was
already free of SkiaSharp. The hosts are ports of the Skia backend's. It has the same scene tree, layout, input,
focus, accessibility, HarfBuzz text and handlers as both. Skia and Impeller are untouched.

## Releases

The backend is versioned and released apart from tvOS, web and Skia, the same way Skia is. Pushing a tag
`mg-vX.Y.Z` (for example `mg-v0.1.0-beta.1`) runs only the `mg-release` job in `.github/workflows/build.yml`:
1. It builds and packs `graphics.slnf` (the five `Platform.Maui.Graphics*` libraries) at exactly X.Y.Z
   (`MgReleaseVersion`).
2. It checks that every package is a Graphics package at that version.
3. It publishes them to nuget.org and creates a GitHub Release with the packages attached.

Other builds are `$(MgNextVersion)-$(PreviewLabel)` (`Directory.Build.props`). No `vX.Y.Z` or `skia-vX.Y.Z` tag
publishes them. The Shiny bridges (`Shiny.Maui.Controls.*Graphics*`), the sample and the runner are never packed.

## Projects

`Platform.Maui.Graphics` is one multitargeted package: the core is its `net11.0` build, and each host is the build for
that platform's target framework, from `src/Platform.Maui.Graphics/Platforms/<Host>` (its build files are in
`src/Platform.Maui.Graphics/buildTransitive`). Linux, which has no target framework of its own, keeps a separate
`net11.0` package. Before the next release each platform had its own host package (`Platform.Maui.Graphics.MacOS`,
`.iOS`, `.Android`, `.Windows`, `.Web`); apps now reference `Platform.Maui.Graphics` instead. A browser app's static
assets are served from `_content/Platform.Maui.Graphics/`. The Essentials for macOS, Windows and Linux are no longer
Maui.Graphics packages: every drawn backend shares `Platform.Maui.Drawn.Essentials` and
`Platform.Maui.Drawn.Linux.Essentials` (`UseDrawnEssentials()`).

The target frameworks come from `DrawnTargetFrameworks` in `Directory.Build.props`: all six on macOS, and `net11.0`,
`net11.0-windows` and `net11.0-browser` elsewhere (restoring the Android, iOS and macOS targets needs their workloads).
Override it with `-p:DrawnTargetFrameworks=...`.

| Project | What it is |
|---|---|
| `src/Platform.Maui.Graphics` (`net11.0`) | The core. `Rendering/MgCanvas` records a frame into a managed display list (`RenderPicture`). `Rendering/MgCanvasPlayer` replays it onto any `ICanvas`. `IMgPlatformCanvas` (in `MgResources.cs`) is the hook for what `ICanvas` lacks: glyph runs, layers, bitmaps, shadow space, local transforms. `Text/GlyphOutlines` reads outlines through HarfBuzz's draw API, the glyph fallback everywhere. |
| `src/Platform.Maui.Graphics/Platforms/Browser` (`net11.0-browser`) | The browser host: `WebCanvas2D`, `WebPlatformCanvas` (glyph runs as cached Path2Ds, layers as offscreen canvases), the browser image codec (createImageBitmap), and an offscreen rasterizer for snapshots. |
| `src/Platform.Maui.Graphics/Platforms/Apple`, `Platforms/MacOS`, `Platforms/iOS` | `AppleCanvas`: CoreText glyph runs from the shaped glyphs at their variation coordinates, transparency layers, CGImages and the CGBitmapContext rasterizer. `AppleFontProvider` (CoreText's fonts and fallback) remembers each system face's PostScript name, so a face CoreGraphics can't read from its bytes (PingFang) is drawn with the system font of that name. |
| `src/Platform.Maui.Graphics/Platforms/Android` | `AndroidCanvas`: `Canvas.drawGlyphs` (Android 12+, colour emoji included), `saveLayer`, hardware bitmaps for images (GPU memory, not the Java heap), mutable bitmaps for video, and a Picture-based rasterizer. Also `AndroidFontProvider` (the system's fonts.xml), `AndroidImageCodec`, and video through an ImageReader. |
| `src/Platform.Maui.Graphics.Linux` | `CairoCanvas`, `LinuxCanvas` (Cairo groups for layers), `CairoGlyphRuns` (hinted glyph runs: FreeType faces through cairo-ft), `LinuxFontProvider` (fontconfig), `LinuxImageCodec` (GdkPixbuf), and `LinuxGlyphRasterizer` (colour emoji through Pango). |
| `src/Platform.Maui.Graphics/Platforms/Windows` | `GdiCanvas`, `GdiRenderer` (a retained bitmap, so frames repaint only their damage), `DirectWriteGlyphRuns` (hinted glyph runs rasterized by DirectWrite), `WindowsFontProvider` (the registry's font list), and `WindowsImageCodec` (GDI+). |
| `src/Platform.Maui.Drawn.Essentials`, `src/Platform.Maui.Drawn.Linux.Essentials` | MAUI Essentials for the macOS and Windows hosts (`Platforms/MacOS`, `Platforms/Windows`, `net11.0-macos` and `net11.0-windows`) and the Linux host (`net11.0`), shared by every drawn backend (`UseDrawnEssentials()`). |
| `src/Platform.Maui.Graphics.Maps` | MAUI's Map drawn from OpenStreetMap tiles. |
| Shiny controls | Not in this backend: they come from `Shiny.Maui.Controls.Drawn` (`UseDrawnGraphics().UseShinyControlsDrawn()`, browser file drop included), `Shiny.Maui.Controls.Camera.Drawn` and `Shiny.Maui.Controls.MediaElement.Drawn`, written once for every drawn backend (see [../drawn/readme.md](../drawn/readme.md)). |
| `graphics.slnf` | The released packages (what an `mg-v` tag packs). Build the sample for one host with `-f`. |
| `tests/Platform.Maui.Graphics.Tests` | Headless tests of the core (no GPU, no platform canvas): layout and safe areas, text (shaping, bidi, line breaking, editing, platform metrics) copied from the Skia tests, and paths (SVG data, hit testing, measuring, dashes, boolean operations, what `MgCanvas` records). The build job runs them; they're in neither `build.slnf` nor `graphics.slnf`, whose builds are packed. |
| `samples/SampleGraphics` | The full gallery: 149 pages over the MAUI, Shiny Controls and Shiny Shell tabs, in one project with a target framework per host (`-f net11.0-macos`, ..., plain `net11.0` for Linux). It leaves out the SkiaSharp-drawn Shiny controls (Office, FloorPlan) and the web view pages. |

Type names use the `Mg` prefix (`MgRoot`, `MgView`...). The namespace is `Microsoft.Maui.Platform.MauiGraphics`,
because `...Platform.Graphics` would shadow `Microsoft.Maui.Graphics` inside MAUI code.

## Running and checking

Every head has the same verification hooks (`samples/SampleGraphics/SampleGraphics/MgVerification.cs`, plus
the macOS, Linux and Windows hosts' own `Platforms/<host>/Program.cs`):

- `MG_PAGE="Page title"`: opens a page.
- `MG_SNAPSHOT=/path.png`: renders the window off screen (each platform's rasterizer).
- `MG_TOUR=folder`: opens every page, snapshots each one, and logs backend errors after `[tour] <page>`.
- `MG_FRAME_STATS=1`: logs frame counts (partial, full, empty), render and host times and how much of the window was
  repainted, every 2 seconds. `MG_DAMAGE=0` repaints whole frames instead (to compare), `MG_DEBUG_DAMAGE=1` tints
  what each frame repaints. On Android they are intent extras (`-e MG_FRAME_STATS 1`).
- macOS only, `MG_NO_ACTIVATE=1`: the app isn't activated and its window opens behind the others, so a run doesn't
  take the keyboard or the front of the screen.

On the web they are `?maui-mg-page=...` and `?maui-mg-tour=1` (errors go to the console).

```bash
# web: publish, then serve wwwroot statically (Release = trimmed + AOT; -p:RunAOTCompilation=false is far smaller uncompressed)
dotnet publish samples/SampleGraphics/SampleGraphics -f net11.0-browser -c Release -o out/web

# macOS
dotnet build samples/SampleGraphics/SampleGraphics -f net11.0-macos
MG_TOUR=/tmp/tour "samples/SampleGraphics/SampleGraphics/bin/Debug/net11.0-macos/osx-arm64/MAUI Graphics.app/Contents/MacOS/SampleGraphics"

# iOS simulator
dotnet build samples/SampleGraphics/SampleGraphics -f net11.0-ios -r iossimulator-arm64
xcrun simctl install booted samples/SampleGraphics/SampleGraphics/bin/Debug/net11.0-ios/iossimulator-arm64/SampleGraphics.app
SIMCTL_CHILD_MG_TOUR=tour xcrun simctl launch --console-pty booted org.shiny.mauigraphics.sample

# Android (emulator or device)
dotnet build samples/SampleGraphics/SampleGraphics -f net11.0-android -t:Install
adb shell am start -n org.shiny.mauigraphics.sample/samplegraphics.MainActivity -e MG_TOUR tour

# Linux, in Docker (Ubuntu 24.04 with libgtk-4-1, xvfb, fontconfig and Noto fonts)
dotnet publish samples/SampleGraphics/SampleGraphics -f net11.0 -r linux-arm64 --self-contained -o out/linux
docker run --rm -v $PWD/out/linux:/app -v /tmp/out:/out -e GSK_RENDERER=cairo -e MG_TOUR=/out/tour <image> \
  bash -c 'cd /app && xvfb-run -a dbus-launch ./SampleGraphics'
```

## How drawing works

Each frame the scene records into an `MgCanvas`, in device pixels. The host then plays the picture with
`MgCanvasPlayer` onto its `ICanvas`, scaled to its own units where needed.

The player sends shapes, paths, solid colours, linear and radial gradients, strokes, clips, transforms, blend modes
and drop shadows through `ICanvas`. Through `IMgPlatformCanvas` it asks the platform for:
- **Glyph runs.** `ICanvas` only draws strings, and the text is shaped by HarfBuzz. CoreText (Apple) and
  `Canvas.drawGlyphs` (Android 12+) draw the glyph ids from a font made from the same bytes, at the same variations.
  The web caches each glyph's outline as a Path2D. Linux draws them hinted with `cairo_show_glyphs` on a FreeType face
  (slight hinting, grayscale antialiasing, the instance's variations through cairo's font options), and Windows
  composites DirectWrite's grid-fitted grayscale coverage of the run (`IDWriteGlyphRunAnalysis` under the canvas
  transform, on an in-memory face at the instance's axis values; `MG_DIRECTWRITE=0` turns it off). Where a platform
  can't draw a run, the player fills HarfBuzz's outlines. Colour emoji that no outline can draw are rasterized by the
  platform's text stack (CoreText, the browser, Pango) and drawn as images.
- **Layers** (group opacity, a view's `Shadow`): transparency layers (CoreGraphics), `saveLayer` (Android), offscreen
  canvases (web), Cairo groups (Linux). GDI+ has none, so the opacity and shadow apply to each draw.
- **Bitmaps**, made on first draw and kept on the `RenderImage`. A video source reuses one image and updates its
  pixels (`RenderImage.PixelsChanged`).
- **Shadow space and transforms.** Shadows are mapped to device pixels, then into each canvas's base space
  (CoreGraphics: points, with y up on macOS). Android pre-concatenates on the native canvas, because Maui.Graphics'
  Android canvas post-concatenates.

Done on the CPU, because Maui.Graphics has no equivalent: colour filters, dashes (cut into the outline), difference
clips (an even-odd path around the shape), and shadow-only and elevation shadows (the shape clipped away).

### Repainting only what changed

The scene tracks damage (`MgRoot.RenderFrameRetained`): a frame repaints the rectangles that changed (at most four;
past 60% of the window it is whole), and a frame where nothing visible changed draws nothing. Each host keeps the
last frame's pixels so it only needs those rectangles:

- **Web and Windows:** a retained canvas (an offscreen canvas, `GdiRenderer`'s bitmap) clipped to the damage.
- **iOS and macOS:** the window is a grid of 256-point tile views (`AppleTiles`), because UIKit and AppKit redraw a
  view's whole layer even for `setNeedsDisplayInRect`. The damage is snapped to the grid (`MgRoot.DamageGrid`), a
  frame marks the tiles it touches, and each marked tile plays the frame clipped to itself, skipping the cached
  subtrees outside it (`MgCanvasPlayer.Cull`). Frames are paced by a display link (`CADisplayLink`; on macOS the
  view's own).
- **Android (10+):** `lockHardwareCanvas` keeps no buffer, so the host keeps RenderNodes instead: one for the last
  whole frame and a patch node for each later frame's damage (patches a newer one covers are dropped; after 8 the
  next frame is whole). Posting draws those nodes, whose display lists are already recorded. Cached pictures' nodes
  and image bitmaps they refer to are released after the next whole frame (`AndroidFrameRetention`), not when the
  scene drops them. Android 9 draws whole frames.

Approximated: blur and backdrop filters draw nothing extra. Sweep gradients become a solid colour, conical gradients
become radial, and gradient strokes use one colour. Cairo and GDI+ shadows are unblurred, half-transparent copies.

## Drops from outside the app

As on the Skia backend ([../skia/readme.md](../skia/readme.md#drops-from-outside-the-app)), a view with a
`DropGestureRecognizer` takes files, text and links dragged in from outside the app. Text is in
`e.Data.GetTextAsync()`; files are in `e.Data.Properties["Files"]` (`MgDroppedFile.PropertyKey`) as a list of `MgDroppedFile`
(`FileName`, `ContentType`, `Size`, `FullPath`, `OpenReadAsync()`, the members of MAUI Web's `WebDroppedFile`). Window
hosts drive the drag with `MgExternalDrag` (`Over`, `Leave`, `Drop`, in window coordinates). The macOS and iOS hosts share
the Skia hosts' code (`src/Shared/Apple`): on macOS the content view is an `NSDraggingDestination` (Finder's files with
their paths, file promises from Mail and Photos written to a temporary folder on release, text, links); on iOS and
iPadOS a `UIDropInteraction` loads each item on release (files copied to a temporary folder, text and links as text).

```csharp
var drop = new DropGestureRecognizer { AllowDrop = true };
drop.DragOver += (_, e) => e.AcceptedOperation = DataPackageOperation.Copy;
drop.Drop += async (_, e) =>
{
    if (e.Data.Properties.TryGetValue(MgDroppedFile.PropertyKey, out var value) && value is IReadOnlyList<MgDroppedFile> files)
    {
        foreach (var file in files)
        {
            await using var stream = await file.OpenReadAsync();
            // file.FileName, file.ContentType, file.Size, file.FullPath
        }
    }
    else
        Console.WriteLine(await e.Data.GetTextAsync());
};
dropTarget.GestureRecognizers.Add(drop);
```

## Status (2026-12-09)

| Platform | Checked | Result |
|---|---|---|
| Web | Chrome, Debug and Release (AOT) | 149-page tour, no backend errors |
| macOS | M-series Mac | 149-page tour, no backend errors |
| iOS | simulator (iOS 27.2) | 149-page tour, no backend errors |
| Android | emulator (API 37) | 149-page tour, no backend errors |
| Linux | Ubuntu 24.04 in Docker (GTK 4, Xvfb) | 149-page tour, no backend errors |
| Windows | builds only | can't run on macOS: never run, like the Skia Windows host |

Since then (2026-12-22):
- Linux text is hinted (FreeType through cairo-ft): the 152-page tour passes with no backend errors in Ubuntu 24.04
  under Xvfb, and the Text shaping page lays out identically to the outline fill, with stems and baselines on the
  pixel grid.
- Windows text goes through DirectWrite: cross-built only, not yet run on Windows (`MG_DIRECTWRITE=0` falls back to
  the outlines).
- PingFang (Chinese and Japanese on Apple): CoreGraphics can't read the face copied out of the system's `.ttc`, so
  `AppleCanvas` draws it with the system font of the same PostScript name (the same face, so the same glyph IDs).
  Before this, the outline fallback left it out altogether in a headless CoreGraphics render.
- `tests/Platform.Maui.Graphics.Tests`: 89 tests. Porting the Skia safe-area tests found a gap: a scroll view's
  Default edges along the axis it doesn't scroll now come out as None, as on Skia.

Notes:
- The AOT web build's `dotnet.native.wasm` is 57 MB uncompressed (10.6 MB as Brotli). Serve the precompressed `.br`
  files, or publish without AOT (26 MB in all) when the server can't.
- 2026-12-22: the macOS, iOS and Android tours were re-run on the partial-repaint hosts (152 pages, no backend
  errors; macOS with `MG_NO_ACTIVATE=1`).
- Every platform repaints only what changed (see "Repainting only what changed"). Measured 2026-12-22 with
  `MG_FRAME_STATS`, app CPU time over 10 s, against `MG_DAMAGE=0` in the same build:

  | Platform | Home (animated wave, ~22–41% of the window) | Themes (spinner below the fold) |
  |---|---|---|
  | macOS | 2.9 s → 2.2 s, host 1.95 → 0.85 ms a frame | 3.7 s → 0.4 s (no frames drawn) |
  | iOS simulator | 2.7 s → 2.4 s, host 2.2 → 1.9 ms, at 60 fps (the old drawRect host managed 30 fps here, 1.65 s) | 2.4 s (old host) → 0.6 s |
  | Android emulator | about the same (4.4 s vs 4.3 s) | 3.7 s → 0.3 s |

## Next

1. Run the Windows host on Windows.
2. Run DirectWrite text on Windows, and cache its coverage per run if GDI+ compositing shows up in frame times.
3. Third-party MAUI libraries: shared integration plan with Skia and Impeller in [../plans/third-party-libraries.md](../plans/third-party-libraries.md).

## Compilation symbols

Apps that reference a Platform.Maui.Graphics package get two compilation symbols: `MAUIGRAPHICS` for code specific to this backend, and
`DRAWN` for code shared by the drawn backends (Skia, Impeller and Microsoft.Maui.Graphics each define it):

```csharp
#if MAUIGRAPHICS
    // only on the Platform.Maui.Graphics backend
#elif DRAWN
    // on another drawn backend
#endif
```
