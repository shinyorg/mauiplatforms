# Platform.Maui.Impeller: a MAUI backend drawn by Impeller

A standalone .NET MAUI backend whose windows are drawn by Flutter's Impeller renderer through its C interop API
(`impeller.h`). It began as a copy of the Skia backend (`src/Platform.Maui.Skia*`): the same scene tree, layout, input,
focus, accessibility, text engine and handlers. It has its own drawing layer and depends on no part of
Platform.Maui.Skia, which is unchanged. An Impeller app ships no libSkiaSharp.

| Project | What it is |
|---|---|
| `src/Platform.Maui.Impeller.Interop` | The generated binding: typed blittable handles, enums, structs and `LibraryImport` entry points for all 192 functions of the pinned `impeller.h`. No reflection, AOT and trim clean. |
| `src/Platform.Maui.Impeller` (`net11.0`) | The core. `Rendering/` holds the backend's own drawing types: `RenderRect`/`RenderMatrix`/`RenderColor`..., `RenderPaint` (gradients, color filters, blur and drop-shadow filters, dashes), a managed `RenderPath` (SVG path data, arcs, flattening, hit testing, dashing, measuring, Clipper2 unions), `RenderImage`/`RenderBitmap`, `RenderPicture` (an Impeller display list) and `ImpellerCanvas`, an immediate-mode canvas over Impeller's display-list builder. `Text/Typeface.cs` reads fonts with HarfBuzz (tables, coverage, metrics, variation axes) and makes Impeller typefaces from the same bytes. |
| `src/Platform.Maui.Impeller.Apple` | Shared by the Apple hosts: the Metal context, CoreText font matching and fallback, the ImageIO codec, the CoreText emoji rasterizer and AVFoundation media. |
| `src/Platform.Maui.Impeller.iOS` | The UIKit host: a `UIWindowScene` per window with an `MTKView`, touch and the keyboard, MAUI's iOS Essentials. It bundles `impeller.framework`, and the interop's iOS build imports `@rpath/impeller.framework/impeller`. |
| `src/Platform.Maui.Impeller.MacOS` (+ `.Essentials`) | The AppKit host: an `MTKView` per window whose drawables Impeller wraps, with input, IME, menus, web views and accessibility, plus macOS Essentials. |
| `samples/SampleImpeller` | The MAUI gallery's backend-neutral pages, copied from SampleSkia with Skia's names ported, and a macOS head. `ImpellerSmoke.MacOS` is a bare AppKit window drawing with the raw binding. |
| `tools/ImpellerBindingGen` | Regenerates the binding from a header. |
| `eng/impeller` | `impeller.lock.json` pins one native build. `fetch-natives.sh [rid...]` downloads it into `artifacts/impeller/<rid>` and verifies its SHA-256 checksums and header hash. |

## Native library

Impeller's interop API has no ABI stability: a context is only created when the library's `ImpellerGetVersion()`
equals the binding's `ImpellerApi.Version`, and `ImpellerGraphics.EnsureCompatibleLibrary()` checks this at startup.
Everything is pinned to one build.

For now the build comes from AvaloniaUI/impeller-builder releases of their Flutter fork (`avalonia/3.50.0`). The fork
adds positioned glyph runs, which our HarfBuzz text needs, and iOS/tvOS/Mac Catalyst frameworks. Our own builder fork,
with the patches below, replaces it.

```bash
eng/impeller/fetch-natives.sh osx-arm64          # or linux-x64, android-arm64, ios, ...
dotnet run tools/ImpellerBindingGen/ImpellerBindingGen.cs -- \
    artifacts/impeller/osx-arm64/include/impeller.h src/Platform.Maui.Impeller.Interop/ImpellerApi.g.cs
```

The macOS host's build targets bundle `artifacts/impeller/<rid>/lib/libimpeller.dylib` into the app. Set
`ImpellerNativeDirectory` to use another build.

## Running

```bash
eng/impeller/fetch-natives.sh
dotnet build samples/SampleImpeller/SampleImpeller.MacOS
open "samples/SampleImpeller/SampleImpeller.MacOS/bin/Debug/net11.0-macos/osx-arm64/MAUI Impeller.app"
```

iOS simulator:

```bash
eng/impeller/fetch-natives.sh ios
dotnet build samples/SampleImpeller/SampleImpeller.iOS -r iossimulator-arm64
xcrun simctl install booted samples/SampleImpeller/SampleImpeller.iOS/bin/Debug/net11.0-ios/iossimulator-arm64/SampleImpeller.iOS.app
xcrun simctl launch booted org.shiny.impeller.sample      # SIMCTL_CHILD_IMPELLER_PAGE="Controls" opens a page
```

Environment variables on the macOS executable:
- `IMPELLER_PAGE="Page title"`: open a gallery page at launch.
- `IMPELLER_WINDOW_SHOT=/tmp/w.png`: capture the window after 4 seconds (add `IMPELLER_QUIT=1` to quit afterwards).
- `IMPELLER_TOUR=/tmp/tour`: open every page, capture each window to a PNG and log backend errors after `[tour] <page>`.

Captures are of the window, not offscreen snapshots: the interop API can't read pixels back yet.

## How drawing works

Each frame the host wraps the view's `CAMetalDrawable` as an Impeller surface. It records the whole scene into a
display list with `ImpellerCanvas`, then draws and presents it. Native objects are cached on the managed ones they
come from:
- paths on their `RenderPath`, by version
- textures on their `RenderImage`
- glyph runs on the laid-out `GlyphRun`
- typefaces on their `Typeface`

Where Impeller lacks a Skia feature, the canvas builds it from parts:
- **Drop shadows** (MAUI `Shadow`, menus, dialogs): a shadowed layer records into its own display list. On restore it's
  drawn twice: offset, tinted (blend color filter) and blurred, then as it is.
- **Dashed strokes** use `RenderPath.Dash` (Impeller dashes straight lines only).
- **Conics** (arcs, ovals, rounded corners) become cubics.
- **Layers without bounds** get a large rectangle (Impeller requires one).
- **SVG and font-glyph images** are pictures drawn as vectors at any size (`RenderImage.FromPicture`). They aren't
  rasterized, because nothing rasterizes on the CPU.
- **Font collections** (`.ttc`) are split into the one face as a standalone font, since Impeller reads only single
  fonts.
- **Color emoji**: Impeller can't load Apple Color Emoji's sbix bitmaps, so CoreText draws emoji as images through the
  core's glyph-rasterizer path. Faces Impeller declines are skipped in fallback, and their text goes the same way.

## Status

On macOS all 42 gallery pages open and render with no errors. The gallery also runs on the iOS simulator. Side by side with the Skia gallery they match on these
pages: controls, layouts, shapes, transforms, the Maui.Graphics canvas and charts, gradients, dashes, caps and joins,
images (URI, PNG, SVG), CollectionView, Shell and FlyoutPage, Arabic, emoji and web views.

Known differences, with their causes:

1. **Variable fonts draw at their default instance.** Impeller's interop typefaces take no variation coordinates, so
   `Typeface.RendererSupportsVariations` is off. Shaping and drawing both use the default instance, which keeps them
   consistent, and bold is synthesized. San Francisco's bold is therefore synthetic, and the gallery's display font
   draws as its 96pt optical-size cut at every size. **Fix:** native patch (c) below.
2. **Lines holding emoji are a little shorter than in the Skia backend.** Fonts' vertical metrics come from CoreText
   (`IImpellerFontProvider.GetUnitMetrics`), like native text. CoreText's emoji font matches San Francisco's height,
   whereas the Skia backend used Apple Color Emoji's taller hhea metrics. Impeller matches native apps here.
3. **PingFang (CJK) can't be loaded by Impeller.** Its text falls back to the CoreText rasterizer, so it shows, but as
   images.
4. **Every frame redraws the whole window, and there's no `Snapshot()`.** Partial repaint and readback need an
   offscreen target: native patch (a).
5. **Video and camera frames are uploaded from the CPU**: BGRA buffers are swizzled to RGBA. **Fix:** zero-copy Metal
   import, native patch (b).

## Next

1. **Our own native build.** Fork AvaloniaUI/impeller-builder, add CI for every RID, and patch:
   - (a) a surface over a caller-owned texture, plus readback (offscreen frames, `Snapshot`, retained repaint)
   - (b) Metal texture import
   - (c) variation coordinates on `ImpellerTypefaceNew`

   Then publish `Shiny.Impeller.Native.<rid>` packages. Creating the repo and publishing need sign-off first.
2. **Hosts:**
   - Android: GLES on EGL, not Vulkan, whose swapchain is stuck at 1×1. Fonts from `fonts.xml`, images through `BitmapFactory`.
   - Linux: GtkGLArea FBO, fontconfig, gdk-pixbuf.
   - Windows: a Vulkan swapchain over the HWND, DirectWrite, WIC; build-only.
3. **Integrations the full gallery needs:**
   - Shiny Controls (Skia handlers, Office, MediaElement, Camera)
   - Maps
   - SkiaSharp's `SKCanvasView`, drawn on the CPU and uploaded
4. **Tests:** a copied subset of `tests/Platform.Maui.Skia.Tests` (layout, text, damage, paths) that needs no GPU.
