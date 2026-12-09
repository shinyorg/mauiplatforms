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
| `src/Platform.Maui.Impeller.MacOS` (+ `.Essentials`) | The AppKit host: an `MTKView` per window whose drawables Impeller wraps, with input, IME, menus and accessibility, plus macOS Essentials. |
| `src/Platform.Maui.Impeller.Android` | The Android host: one process-wide EGL context (OpenGL ES 3) with Impeller's GLES context on it and an EGL window surface per activity. Fonts from the NDK's `AFontMatcher` (Android 10+, `fonts.xml` before), images through `BitmapFactory`, color emoji drawn by Android's text stack, and decoder/camera frames copied from their external OES texture into a 2D texture Impeller adopts. |
| `src/Platform.Maui.Impeller.Linux` (+ `.Essentials`) | The GTK 4 host: a `GtkGLArea` asked for an OpenGL ES context. Fonts through fontconfig, images through GdkPixbuf. Noto Color Emoji draws directly. |
| `src/Platform.Maui.Impeller.Windows` (+ `.Essentials`) | The Win32 host: Impeller's OpenGL ES backend on ANGLE over Direct3D 11 (`Avalonia.Angle.Windows.Natives`), as Flutter draws on Windows, so it also runs in VMs and RDP sessions without Vulkan. Fonts from the registry with Windows' font-link fallback chain, images through GDI+. |
| `src/Platform.Maui.Impeller.Web` (+ `.Essentials`) | The browser host: WebGL2, with libimpeller.a linked into `dotnet.native.wasm` (built with .NET's own Emscripten). |
| `src/Platform.Maui.Impeller.Native.*` | Impeller itself per platform (macOS, iOS, Android, Linux, Windows, Web), packed from `artifacts/impeller`. |
| `samples/SampleImpeller` | The MAUI gallery's backend-neutral pages (40), copied from SampleSkia with Skia's names ported, and heads for macOS, iOS, Android, Linux, Windows and web. `ImpellerSmoke.MacOS` is a bare AppKit window drawing with the raw binding. No web views and no Skia-specific controls. |
| `tools/ImpellerBindingGen` | Regenerates the binding from a header. |
| `eng/impeller` | `impeller.lock.json` pins one native build. `fetch-natives.sh [rid...]` downloads it into `artifacts/impeller/<rid>` and verifies its SHA-256 checksums and header hash. |

## Native library

Impeller's interop API has no ABI stability: a context is only created when the library's `ImpellerGetVersion()`
equals the binding's `ImpellerApi.Version`, and `ImpellerGraphics.EnsureCompatibleLibrary()` checks this at startup.
Everything is pinned to one build (`eng/impeller/impeller.lock.json`).

The build comes from [shinyorg/impeller-builder](https://github.com/shinyorg/impeller-builder), a fork of
AvaloniaUI/impeller-builder. It builds AvaloniaUI/flutter's `avalonia/3.50.0` branch, which adds positioned glyph runs
(our HarfBuzz text needs them) and iOS/tvOS/Mac Catalyst frameworks, plus its own `patches/`. Those patches move
`IMPELLER_VERSION` to 1.4.1000:

| Patch | For |
|---|---|
| `ImpellerTypefaceNewWithVariations` | Variable-font instances: San Francisco's real weights, optical sizes |
| `ImpellerSurfaceCreateOffscreenNew` / `GetTextureNew` / `ReadPixels` | `Snapshot()`, and the retained surface hosts repaint dirty regions into |
| `ImpellerTextureCreateWithMetalTextureNew` + BGRA8888 | Zero-copy video and camera frames on Apple |
| `InlinePassContext` honors `LoadAction::kLoad` on the root pass | Partial repaint of a preserved offscreen surface |

Builder releases are tagged `<flutter version>-<sha10>-p<patch hash>`.

```bash
eng/impeller/fetch-natives.sh osx-arm64          # or ios, linux-x64, android-arm64, ...: the pinned release
dotnet run tools/ImpellerBindingGen/ImpellerBindingGen.cs -- \
    artifacts/impeller/osx-arm64/include/impeller.h src/Platform.Maui.Impeller.Interop/ImpellerApi.g.cs
```

To build the natives locally instead (about 5 minutes per RID on an M-series Mac, after a ~10 GB checkout):

```bash
cd ../impeller-builder
python3 scripts/fetch-flutter.py --ref avalonia/3.50.0 --rid osx-arm64   # applies patches/
python3 scripts/build.py osx-arm64 --no-lto                               # release/impeller-local-osx-arm64.tar.gz
```

Then extract the archive into `artifacts/impeller/osx-arm64`.

**Packages.** `Platform.Maui.Impeller.Native.macOS` (osx-arm64, osx-x64) and `Platform.Maui.Impeller.Native.iOS`
(device and simulator frameworks) carry the natives in the `artifacts/impeller` layout under `native/`. Their props
set `ImpellerNativeRoot`, which the hosts' build targets read, and each host package depends on its native package.
In this repo the hosts use `artifacts/impeller` directly. `ImpellerNativeDirectory` overrides both.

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

All 40 gallery pages open and render with no backend errors on macOS, Android (emulator, API 37), Linux (Ubuntu 24.04
container, Mesa llvmpipe over EGL) and Windows 11 (Parallels, ANGLE on Direct3D 11); the gallery also runs on the iOS
simulator and in Chrome over WebGL2. Side by side with the Skia gallery they match on these
pages: controls, layouts, shapes, transforms, the Maui.Graphics canvas and charts, gradients, dashes, caps and joins,
images (URI, PNG, SVG), CollectionView, Shell and FlyoutPage, Arabic and emoji.

Known differences, with their causes:

1. **Lines holding emoji are a little shorter than in the Skia backend.** Fonts' vertical metrics come from CoreText
   (`IImpellerFontProvider.GetUnitMetrics`), like native text. CoreText's emoji font matches San Francisco's height,
   whereas the Skia backend used Apple Color Emoji's taller hhea metrics. Impeller matches native apps here.
2. **PingFang (CJK) can't be loaded by Impeller.** Its text falls back to the CoreText rasterizer, so it shows, but as
   images.

With the patched build:
- Variable fonts draw at their real instances.
- `Snapshot()` reads back an offscreen render, and the macOS tour uses it.
- macOS repaints only dirty regions into a retained surface: an animation repaints about 20% of the window at
  about 0.5 ms of host time per frame.
- Video frames are imported as Metal textures without a copy.

## Releases

Impeller has its own release process, separate from tvOS/web (`v*`) and Skia (`skia-v*`): pushing a tag
`impeller-vX.Y.Z` runs only the `impeller-release` job in `.github/workflows/build.yml`. It fetches every platform's
natives from the impeller-builder release pinned in `eng/impeller/impeller.lock.json`, builds `impeller-release.slnf`
with `ImpellerReleaseVersion=X.Y.Z`, checks that only `Platform.Maui.Impeller*` packages at that version came out,
publishes them to nuget.org and creates a GitHub Release. A successful Impeller release also deploys the web gallery
at `/impeller/` on GitHub Pages. Between releases, builds are `$(ImpellerNextVersion)-<preview label>`.

## Next

1. **Native release.** Push the builder's browser-wasm work and run its workflow for every RID (the last run lost its
   macOS jobs to runner capacity), then bump `impeller.lock.json` to that release. Until then the Android, Linux and
   Windows natives here come from that run's artifacts.
2. **Media on Android:** the OES copy is written but no gallery page plays video yet.
3. **Windows Essentials:** MediaPicker isn't implemented (also missing in the Skia Windows Essentials).
4. **Integrations for the fuller gallery** (Shiny Controls tabs), leaving out anything Skia-specific; never packed.
5. **Tests:** a copied subset of `tests/Platform.Maui.Skia.Tests` (layout, text, damage, paths) that needs no GPU.
