# Platform.Maui.Impeller: a MAUI backend drawn by Impeller

A standalone .NET MAUI backend whose windows are drawn by Flutter's Impeller renderer through its C interop API
(`impeller.h`). It began as a copy of the Skia backend (`src/Platform.Maui.Skia*`): the same scene tree, layout, input,
focus, accessibility, text engine and handlers. It has its own drawing layer and depends on no part of
Platform.Maui.Skia, which is unchanged. An Impeller app ships no libSkiaSharp.

`Platform.Maui.Impeller` is one multitargeted package: the core is its `net11.0` build, and each host is the build for
that platform's target framework, from `src/Platform.Maui.Impeller/Platforms/<Host>` (its build files are in
`src/Platform.Maui.Impeller/buildTransitive`). Linux, which has no target framework of its own, keeps a separate
`net11.0` package. Before the next release each platform had its own host package (`Platform.Maui.Impeller.MacOS`,
`.iOS`, `.Android`, `.Windows`, `.Web`); apps now reference `Platform.Maui.Impeller` instead. The Essentials for
macOS, Windows and Linux are no longer Impeller packages: every drawn backend shares `Platform.Maui.Drawn.Essentials`
and `Platform.Maui.Drawn.Linux.Essentials` (`UseDrawnEssentials()`).

| Project | What it is |
|---|---|
| `src/Platform.Maui.Impeller.Interop` | The generated binding: typed blittable handles, enums, structs and `LibraryImport` entry points for all 192 functions of the pinned `impeller.h`. No reflection, AOT and trim clean. |
| `src/Platform.Maui.Impeller` (`net11.0`) | The core. `Rendering/` holds the backend's own drawing types: `RenderRect`/`RenderMatrix`/`RenderColor`..., `RenderPaint` (gradients, color filters, blur and drop-shadow filters, dashes), a managed `RenderPath` (SVG path data, arcs, flattening, hit testing, dashing, measuring, Clipper2 unions), `RenderImage`/`RenderBitmap`, `RenderPicture` (an Impeller display list) and `ImpellerCanvas`, an immediate-mode canvas over Impeller's display-list builder. `Text/Typeface.cs` reads fonts with HarfBuzz (tables, coverage, metrics, variation axes) and makes Impeller typefaces from the same bytes. |
| `src/Platform.Maui.Impeller/Platforms/Apple` | Shared by the Apple hosts: the Metal context, CoreText font matching and fallback, the ImageIO codec, the CoreText emoji rasterizer and AVFoundation media. |
| `src/Platform.Maui.Impeller/Platforms/iOS` (`net11.0-ios`) | The UIKit host: a `UIWindowScene` per window with an `MTKView`, touch and the keyboard (a full `UITextInput`, see [Text input on iOS](#text-input-on-ios)), MAUI's iOS Essentials. It bundles `impeller.framework`, and the interop's iOS build imports `@rpath/impeller.framework/impeller`. |
| `src/Platform.Maui.Impeller/Platforms/MacOS` (`net11.0-macos`) | The AppKit host: an `MTKView` per window whose drawables Impeller wraps, with input, IME, menus and accessibility. |
| `src/Platform.Maui.Impeller/Platforms/Android` (`net11.0-android`) | The Android host: one process-wide EGL context (OpenGL ES 3) with Impeller's GLES context on it and an EGL window surface per activity. The EGL side is made on a background thread while MAUI builds the first page; Impeller's context is made on the UI thread at the first window surface (its GLES reactor only works on the thread that made it). Fonts from the NDK's `AFontMatcher` (Android 10+, `fonts.xml` before), images through `BitmapFactory`, color emoji drawn by Android's text stack, and decoder/camera frames copied from their external OES texture into a 2D texture Impeller adopts. |
| `src/Platform.Maui.Impeller.Linux` | The GTK 4 host, on Wayland and X11: a `GtkGLArea` asked for an OpenGL ES context (EGL on both). Fonts through fontconfig, images through GdkPixbuf. Noto Color Emoji draws directly. WebKitGTK 6 web views over the canvas, GStreamer video and camera frames, multi-touch and touchpad pinch, from source shared with the Skia Linux host (`src/Shared/Linux`). |
| `src/Platform.Maui.Impeller/Platforms/Windows` (`net11.0-windows`) | The Win32 host (no Windows App SDK), ported from the Skia Windows host: an HWND per window with an EGL window surface on Google's ANGLE (Direct3D 11, WARP when there is no GPU), Impeller's OpenGL ES backend drawing through a retained surface. Fonts through DirectWrite, images through WIC. |
| `src/Platform.Maui.Impeller/Platforms/Browser` (`net11.0-browser`) | The browser host: WebGL2, with libimpeller.a linked into `dotnet.native.wasm` (built with .NET's own Emscripten). Static assets are served from `_content/Platform.Maui.Impeller/`. |
| `src/Platform.Maui.Drawn.Essentials` (`net11.0-macos`, `net11.0-windows`), `src/Platform.Maui.Drawn.Linux.Essentials` (`net11.0`) | MAUI Essentials for the macOS, Windows and Linux hosts, shared by every drawn backend (`UseDrawnEssentials()`). The browser uses the shared `Platform.Maui.Web.Essentials`. |
| `src/Platform.Maui.Impeller.Maps` (`net11.0`) | .NET MAUI's `Map` (Microsoft.Maui.Controls.Maps) drawn by Impeller: see [Maps](#maps). Packed and released with the other Impeller packages. |
| `src/Platform.Maui.Impeller.Native.*` | Impeller itself per platform (macOS, iOS, Android, Linux, Windows with ANGLE, Web), packed from `artifacts/impeller`. `Platform.Maui.Impeller` depends on the right one for each target framework. |
| `samples/SampleImpeller` | The MAUI gallery's backend-neutral pages (40), copied from SampleSkia with Skia's names ported, in one project with a target framework per host (macOS, iOS, Android, Linux as plain `net11.0`, Windows and web; pick one with `-f`), plus Maps, WebView and HybridWebView pages. `ImpellerSmoke.MacOS` is a bare AppKit window drawing with the raw binding. No Skia-specific controls. |
| `tools/ImpellerBindingGen` | Regenerates the binding from a header. |
| `eng/impeller` | `impeller.lock.json` pins one native build. `fetch-natives.sh [rid...]` downloads it into `artifacts/impeller/<rid>` and verifies its SHA-256 checksums and header hash. |

## Native library

Impeller's interop API has no ABI stability: a context is only created when the library's `ImpellerGetVersion()`
equals the binding's `ImpellerApi.Version`, and `ImpellerGraphics.EnsureCompatibleLibrary()` checks this at startup.
Everything is pinned to one build (`eng/impeller/impeller.lock.json`).

The build comes from [shinyorg/impeller-natives](https://github.com/shinyorg/impeller-natives): **upstream
[flutter/flutter](https://github.com/flutter/flutter)** (3.50.2 stable, pinned by commit) plus our own patches, which
move `IMPELLER_VERSION` to 1.4.2000:

| Addition | For |
|---|---|
| `ImpellerFontFace*` (font bytes, face index, variation instances) and `ImpellerGlyphBlob*` + `ImpellerDisplayListBuilderDrawGlyphBlob` | Drawing the core's HarfBuzz-shaped text as positioned glyphs, variable fonts at their real instances |
| `ImpellerSurfaceCreateOffscreenNew` / `GetTextureNew` / `ReadPixels` | `Snapshot()`, and the retained surface hosts repaint dirty regions into |
| `ImpellerTextureCreateWithMetalTextureNew` + BGRA8888 | Zero-copy video and camera frames on Apple |
| `InlinePassContext` honors `LoadAction::kLoad` on the root pass | Partial repaint of a preserved offscreen surface |
| A single-threaded wasm toolchain for a static interop library, GLES3 shaders | The web host (libimpeller.a in `dotnet.native.wasm`) |
| `ImpellerContextGLESAdoptCurrentThread` | Making the Android GLES context (and compiling its pipelines) on a background thread while MAUI starts, then handing it to the UI thread |

Releases are tagged `<flutter version>-<sha10>-p<patches hash8>`.

**Clear color on a loaded pass.** Impeller turns the draws a pass starts with that cover the whole target with one
color into the render target's clear color instead of drawing them. With the root pass loaded (the patch above) that
color is never applied, so on a retained surface the window's background, or a page whose BackgroundColor covers the
whole window, came out black. `ImpellerRoot.DrawDamage` starts every frame and damaged rectangle with a one-pixel
draw that the frame paints over (`StartPass`), so nothing after it qualifies. A native fix would skip that
optimization when the pass loads; the managed guard can go then. `IMPELLER_START_PAGE=page-background` and `=plain`
on SampleImpeller open a window whose only page covers it (with a BackgroundColor, and with none).

```bash
eng/impeller/fetch-natives.sh osx-arm64          # or ios, linux-x64, win-x64, android-arm64, browser-wasm: the pinned release
dotnet run tools/ImpellerBindingGen/ImpellerBindingGen.cs -- \
    artifacts/impeller/osx-arm64/include/impeller.h src/Platform.Maui.Impeller.Interop/ImpellerApi.g.cs
```

To build the natives locally instead (a few minutes per target on an M-series Mac, after an ~18 GB checkout; Linux
targets build in a Linux container, `docker/linux.Dockerfile` in impeller-natives, and Windows targets on Windows):

```bash
cd ../impeller-natives
python3 scripts/checkout.py --target desktop     # android / ios / web for those targets
python3 scripts/build.py osx-arm64               # release/impeller-local-osx-arm64.tar.gz
```

Then extract the archive into `artifacts/impeller/osx-arm64`.

**Packages.** `Platform.Maui.Impeller.Native.macOS` (osx-arm64, osx-x64) and `Platform.Maui.Impeller.Native.iOS`
(device and simulator frameworks) carry the natives in the `artifacts/impeller` layout under `native/`. Their props
set `ImpellerNativeRoot`, which the hosts' build targets read, and `Platform.Maui.Impeller` depends on the native
package for each target framework.
In this repo the hosts use `artifacts/impeller` directly. `ImpellerNativeDirectory` overrides both.
`Platform.Maui.Impeller.Native.Web` does the same for the web host (`native/browser-wasm/lib/libimpeller.a`).

## Running

The backend's target frameworks come from `DrawnTargetFrameworks` in `Directory.Build.props`: all six on macOS, and
`net11.0`, `net11.0-windows` and `net11.0-browser` elsewhere (restoring the Android, iOS and macOS targets needs their
workloads). Override it with `-p:DrawnTargetFrameworks=...`.

```bash
eng/impeller/fetch-natives.sh
dotnet build samples/SampleImpeller/SampleImpeller -f net11.0-macos
open "samples/SampleImpeller/SampleImpeller/bin/Debug/net11.0-macos/osx-arm64/MAUI Impeller.app"
```

iOS simulator:

```bash
eng/impeller/fetch-natives.sh ios
dotnet build samples/SampleImpeller/SampleImpeller -f net11.0-ios -r iossimulator-arm64
xcrun simctl install booted samples/SampleImpeller/SampleImpeller/bin/Debug/net11.0-ios/iossimulator-arm64/SampleImpeller.app
xcrun simctl launch booted org.shiny.impeller.sample      # SIMCTL_CHILD_IMPELLER_PAGE="Controls" opens a page
```

Web (needs the wasm-tools workload; libimpeller.a is linked into `dotnet.native.wasm`, so every build links natively):

```bash
eng/impeller/fetch-natives.sh browser-wasm
dotnet publish samples/SampleImpeller/SampleImpeller -f net11.0-browser -c Release -o artifacts/SampleImpeller   # AOT; add -p:RunAOTCompilation=false for a quicker interpreted build
# serve artifacts/SampleImpeller/wwwroot with any static server
```

In a git worktree, `artifacts/` is empty: fetch the natives there, symlink the main checkout's
(`ln -s <main checkout>/artifacts/impeller artifacts/impeller`), or pass `-p:ImpellerArtifacts=<main checkout>/artifacts/impeller`,
which both the native package project and the web host's targets read (`ImpellerNativeRoot` alone isn't enough
here: it sets the host's, but the referenced `Platform.Maui.Impeller.Native.Web` project reads `ImpellerArtifacts`).
A build without libimpeller.a fails (`libimpeller.a wasn't found`). It used to warn and succeed, and because the
host's targets allow undefined symbols (`WasmAllowUndefinedSymbols`, for a few functions it never calls), the app then exited at startup with
`missing function: hb_blob_create`, HarfBuzzSharp's first call: the web host has no HarfBuzz of its own.
HarfBuzzSharp's P/Invokes bind to the HarfBuzz inside libimpeller.a (`native/libHarfBuzzSharp.c` only names the
`libHarfBuzzSharp` module for .NET's P/Invoke table), so HarfBuzzSharp.NativeAssets.WebAssembly isn't referenced:
its archive would duplicate every `hb_*` symbol.

Environment variables on the macOS executable:
- `IMPELLER_PAGE="Page title"`: open a gallery page at launch.
- `IMPELLER_MODAL=popup` (with `IMPELLER_PAGE="Modal Pages"`): push one of that page's modals when it opens: `popup`
  (transparent page), `translucent` (50% black page), `dialog`, `full` or `stacked` (SKIA_MODAL and MG_MODAL on the
  other drawn samples, `?maui-gallery-modal=` on the web heads).
- `IMPELLER_WINDOW_SHOT=/tmp/w.png`: capture the window after 4 seconds (add `IMPELLER_QUIT=1` to quit afterwards).
- `IMPELLER_SNAPSHOT=/tmp/s.png`: write the first window to a PNG, rendered off screen (`ImpellerRoot.Snapshot()`).
- `IMPELLER_TOUR=/tmp/tour`: open every page, write each one to a PNG with `Snapshot()` and log backend errors after
  `[tour] <page>`.

`Snapshot()` renders the scene into an offscreen surface and reads its pixels back (`ReadPixels`, from our patch to the
interop API); `IMPELLER_WINDOW_SHOT` captures the window itself, as the system draws it.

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
- **Antialiasing**: Impeller antialiases paths only with MSAA. Circles and text are smooth anyway, but rotated
  rectangles, polygons, paths and strokes stair-step on a single-sampled target. The root pass draws straight into the
  surface it's given, and every host draws into a single-sampled retained surface (and snapshots into a single-sampled
  offscreen one). So `ImpellerRoot` draws the scene inside a save layer bounded by the damage (`BeginAntialiasedLayer`),
  composited with `Src` so it replaces what was there. Impeller renders save layers into 4x MSAA targets of their own,
  memoryless on Metal and multisampled renderbuffers resolved with `glBlitFramebuffer` on OpenGL ES 3 and WebGL2, and
  resolves them before compositing. A node that reads its backdrop (a blur) is repainted with a 24-unit margin, so
  its edges sample the same pixels on a partial frame as on a whole one. `IMPELLER_LAYER_AA=0` (web:
  `?maui-impeller-layer-aa=0`, Android: an intent extra) turns the layer off, to compare.

## Accessibility

The accessibility core and the host bridges are the Skia backend's, ported one to one (`Skia` reads as `Impeller`
throughout [../skia/accessibility.md](../skia/accessibility.md)): VoiceOver on macOS and iOS, TalkBack on Android,
AT-SPI (Orca) on Linux, UI Automation (Narrator, NVDA) on Windows, and an ARIA mirror (`#maui-impeller-semantics`) on
the web; every host also feeds the system's accessibility settings (reduce motion, contrast, text size) to
`ImpellerAccessibilitySettings`. The audit against Skia, what was added and what is left are in
[plans/accessibility.md](plans/accessibility.md).

- `IMPELLER_START_PAGE=conformance` opens the conformance page (`samples/SampleGallery/Pages/AccessibilityConformancePage.cs`,
  `conf-*` ids) alone. On Android it's an intent extra (`-e IMPELLER_START_PAGE conformance`), on iOS
  `SIMCTL_CHILD_IMPELLER_START_PAGE`, on the web `?maui-impeller-start-page=conformance`.
- `IMPELLER_A11Y_DUMP=path` writes the window's normalized tree on every change (Android: an intent extra, relative to
  the app's files folder). It must equal `tests/a11y/conformance.expected.json`, the golden shared with Skia.
- `tests/Platform.Maui.Impeller.Tests` runs the core without a GPU: golden tree, monitor, keyboard, text navigation, the
  editing document an input method sees (`Text/TextEditingClientTests.cs`),
  preferences, and focus-ring damage (`UPDATE_A11Y_GOLDEN=1` rewrites the golden).
- `tests/impeller-ios-uitests`: XCUITests against the installed iOS gallery (`xcodegen generate`, then `xcodebuild test
  -scheme A11yUITests`). `tests/skia-macos-ax/axtool.swift` walks and drives the macOS head's AX tree by pid.

## Text input on iOS

The on-screen keyboard types into `ImpellerKeyInputView` (`src/Platform.Maui.Impeller/Platforms/iOS/IosTextInput.cs`), a full
`UITextInput` ported from the Skia host: UIKit reads the text around the caret and edits it directly, so autocorrection,
predictive text, automatic capitalization, dictation, the space bar's caret trackpad and the input methods that compose
text (marked text for Japanese, Chinese and Korean keyboards) work. The field's document comes from the focused view's
`IImpellerTextEditingClient` (implemented by `ImpellerTextBoxView`), read live; a composition is drawn underlined in
place of the selection and becomes text when it's confirmed, the selection moves out of it, or the user touches the
canvas. Changes that don't come from UIKit (a tap, a hardware key, the app setting `Text`) are reported to the keyboard.
Entry's `IsTextPredictionEnabled` and `IsSpellCheckEnabled` reach the keyboard; corrections are off for password, email,
URL, number and phone keyboards. The system selection handles and loupe (`UITextInteraction`) aren't used: the field
keeps its own caret, selection and edit menu.

`tests/impeller-ios-uitests/UITests/TextInputTests.swift` drives the system keyboard: capitalization ("h", "i" give
"Hi"), autocorrection ("theyre" + space becomes "They’re "), typing over a Select All selection, and, with
`TEST_RUNNER_IMPELLER_KEYBOARD=ja` on a simulator whose only keyboard is Japanese Romaji (`AppleKeyboards`
`ja_JP-Romaji@sw=QWERTY-Japanese;hw=Automatic`, `AppleLanguages` `(ja, en)`, then rewrite `AppleKeyboards`, which the
language change resets to the kana keyboard, and reboot), n-i-h-o-n-n composing にほん as marked text, the confirm key
committing it and 日本 picked from the candidate bar. A fresh simulator first shows a slide-to-type card over the
keyboard: write `DidShowContinuousPathIntroduction` true in `com.apple.keyboard.preferences` before the run.

## Platform views over the canvas (WebView, HybridWebView)

Web content can't be drawn by Impeller, so MAUI's `WebView` and `HybridWebView` (not BlazorWebView) are real platform
web views floated over the canvas: a `WKWebView` on macOS and iOS, an Android `WebView`, a WebKitGTK 6 `WebKitWebView`
on Linux, an `<iframe>` in the browser, WebView2 on Windows (in a clipping child window, [plans/windows.md](plans/windows.md)).
Linux without `libwebkitgtk-6.0-4` installed, and Windows without the WebView2 runtime, show a placeholder.

- **Core** (`Platform/ImpellerNativeViews.cs`): `IImpellerNativeView` (`Place(bounds, clip, visible)`),
  `IImpellerWebView`, `IImpellerHybridWebView`, and `IImpellerNativeViews`, implemented by window hosts that can show
  platform views. `ImpellerNativeViews.From(mauiContext)` finds the window's host. `ImpellerNativeViewHost` is the node
  such a view follows: after every frame (`ImpellerRoot.FrameRendered`, raised on retained frames too, even when the
  damage is empty) it places the view at its window bounds, clipped by clipping ancestors (scroll views), and hides it
  when the node is detached, invisible, or covered by a modal page or an overlay. Without a native view (a host that
  has none) it draws a placeholder.
- **Reusable for any platform view:** `IImpellerNativeViews.CreatePlatformView(object)` shows a view of the host's own
  toolkit (an `NSView`, a `UIView`, an `Android.Views.View`, a `Gtk.Widget`, or an HTML element as a `JSObject`) in the same slot web
  views use: a clip container in the host's overlay layer, moved only when its placement changes. Give the result to an
  `ImpellerNativeViewHost`; disposing it takes the view off the overlay (the caller still owns the view).
- **Handlers** (`Handlers/WebViewHandlers.cs`): WebView: `UrlWebViewSource` (an app package path like
  `web/index.html` loads from the bundle on Apple), `HtmlWebViewSource` with a base URL, `Navigated`, `GoBack`,
  `GoForward`, `Reload`, `Eval`, `EvaluateJavaScriptAsync`. HybridWebView: the page at `HybridRoot/DefaultFile` from the
  app package (bundle Resources on Apple, Android assets served at `https://0.0.0.1/`, the site root on the web) with
  .NET MAUI's `window.HybridWebView` bridge injected, raw messages both ways, `InvokeJavaScriptAsync`,
  `EvaluateJavaScriptAsync` and `InvokeDotNet`. Cookies aren't mapped (nor are they in the Skia backend).
- **Hosts**: `MacWebViews.cs` / `MacPlatformViewSlot` (in a mouse-transparent flipped overlay view),
  `IosWebViews.cs` / `IosPlatformViewSlot` (a touch-transparent overlay inset by the safe area),
  `AndroidWebViews.cs` / `AndroidPlatformViewSlot` (the overlay's children move to the new activity when Android
  recreates it), on Linux `src/Shared/Linux/LinuxWebViews.cs` / `LinuxNativeLayer.cs` (a pass-through layer on the
  window's GtkOverlay, with a clip box per view; shared with the Skia Linux host; see
  [../skia/linux.md](../skia/linux.md)), and on the web `WebPlatformViews.cs` with `wwwroot/maui-impeller-webviews.js`, loaded on first use
  like the media module, plus `maui-hybridwebview.js`, the bridge the HybridWebView page's
  `_framework/hybridwebview.js` reference is pointed at.

In the browser a cross-origin page keeps its history and its URL to itself: `GoBack`/`GoForward` do nothing there,
`Reload` loads the frame's address again, `Navigated` reports the address the frame was given, and sites that refuse
framing (`X-Frame-Options`, CSP `frame-ancestors`) don't show. Same-origin pages, `HtmlWebViewSource` and the
HybridWebView behave as on the native hosts.

The gallery's **WebView** page (HTML content with `EvaluateJavaScriptAsync`, and a URL with back, forward, reload and
the `Navigated` events) and **HybridWebView** page (the shared `SampleGallery/Resources/Raw/hybrid` page) exercise them.

## Drops from outside the app

As on the Skia backend ([../skia/readme.md](../skia/readme.md#drops-from-outside-the-app)), a view with a
`DropGestureRecognizer` takes files, text and links dragged in from outside the app. Text is in
`e.Data.GetTextAsync()`; files are in `e.Data.Properties["Files"]` (`ImpellerDroppedFile.PropertyKey`) as a list of `ImpellerDroppedFile`
(`FileName`, `ContentType`, `Size`, `FullPath`, `OpenReadAsync()`, the members of MAUI Web's `WebDroppedFile`). Window
hosts drive the drag with `ImpellerExternalDrag` (`Over`, `Leave`, `Drop`, in window coordinates). The macOS and iOS hosts share
the Skia hosts' code (`src/Shared/Apple`): on macOS the content view is an `NSDraggingDestination` (Finder's files with
their paths, file promises from Mail and Photos written to a temporary folder on release, text, links); on iOS and
iPadOS a `UIDropInteraction` loads each item on release (files copied to a temporary folder, text and links as text).

```csharp
var drop = new DropGestureRecognizer { AllowDrop = true };
drop.DragOver += (_, e) => e.AcceptedOperation = DataPackageOperation.Copy;
drop.Drop += async (_, e) =>
{
    if (e.Data.Properties.TryGetValue(ImpellerDroppedFile.PropertyKey, out var value) && value is IReadOnlyList<ImpellerDroppedFile> files)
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

## Status

All 40 gallery pages open and render with no backend errors on macOS and Android (emulator, API 37), on the
upstream-based natives; the gallery also runs on the iOS simulator and in Chrome over WebGL2.

**Linux runs on Wayland and X11** with natives built from upstream (`linux-arm64` and `linux-x64`, built locally in
Ubuntu 24.04 containers; CI builds them on Ubuntu runners). The gallery tour (149 pages across the MAUI,
Shiny Controls and Shiny Shell tabs) passes with no backend errors on headless weston (`GDK_BACKEND=wayland`) and on
Xvfb (`GDK_BACKEND=x11`), Mesa llvmpipe over EGL; it also draws under headless mutter and sway, at output scale 2 and
at sway's fractional 1.5. See [plans/linux-wayland.md](plans/linux-wayland.md) for what was checked and what's left.
Linux is in the release (`impeller-release.slnf`, and the release job fetches `linux-x64` and `linux-arm64`).
WebView, HybridWebView (the bridge both ways), MediaElement (a network MP4) and CameraView (GStreamer's test pattern)
were checked in an Xvfb container; they need the optional `libwebkitgtk-6.0-4` and GStreamer (base, good, libav)
packages.

**Windows** (`src/Platform.Maui.Impeller/Platforms/Windows`, `samples/SampleImpeller/SampleImpeller`, `net11.0-windows`): Impeller's
OpenGL ES backend on ANGLE (Direct3D 11). The gallery tour (149 pages) passes with no backend errors in a Windows 11
ARM64 VM with `win-arm64` natives built from upstream; input and the rest of the desktop behaviour aren't verified
yet. WebView and HybridWebView on WebView2, MediaElement, VideoText and CameraView on Media Foundation (the Win32 code
the Skia Windows host shares, `src/Shared/Windows`), written and cross-built, not yet run on Windows. In the release
(`win-x64` and `win-arm64` natives); see [plans/windows.md](plans/windows.md).

Side by side with the Skia gallery they match on these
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
publishes them to nuget.org and creates a GitHub Release. The web gallery at `/impeller/` on GitHub Pages is deployed
separately, by running the Web Samples workflow (`.github/workflows/web-samples.yml`, by hand) from main. Between releases, builds are `$(ImpellerNextVersion)-<preview label>`.

## Maps

`Platform.Maui.Impeller.Maps` draws MAUI's `Map` and `Pin` as a slippy map from raster tiles, ported from
`Platform.Maui.Skia.Maps` onto the core's drawing types (no SkiaSharp, no API key). Register it after the host's
`UseMauiAppImpeller...()`, instead of `UseMauiMaps()`:

```csharp
builder.UseMauiMapsImpeller(o => o.StreetTiles = ImpellerMapTileLayer.OpenStreetMap);
```

- **Tiles**: OpenStreetMap for `MapType.Street`, Esri World Imagery for `Satellite`, plus Esri's labels for `Hybrid`
  (`ImpellerMapOptions` swaps any layer for another `{z}/{x}/{y}` template). They're fetched with `HttpClient`, decoded
  by the host's codec (`ImpellerImaging.DecodeAsync`: ImageIO, BitmapFactory, the browser's `createImageBitmap`),
  uploaded as textures on first draw and kept in a cache shared by every map (`TileCacheSize`, 400 by default; evicted
  tiles release their textures). A tile that arrives invalidates only the maps on screen, so the retained surface
  repaints their rects and nothing else.
- **Drawn**: pins (the teardrop marker, or the pin's `ImageSource`), clustering (`IsClusteringEnabled`, by
  `ClusteringIdentifier`), info windows (`Label` and `Address`), polylines, polygons and circles with their strokes and
  fills, and the provider's credit.
- **Input**: drag to pan; pinch (two touches, panning as they zoom), the wheel or a double click / double tap to zoom; a
  right click or a touch held for half a second is `MapLongClicked`. Clicks go to the info window, then pins and
  clusters (`MarkerClicked` / `InfoWindowClicked` / `ClusterClicked`, honoring their "handled" results), then shapes
  (`PolygonClicked`...), then `MapClicked`. `MoveToRegion` flies there (600 ms) unless `animated` is false, and
  `VisibleRegion` follows every move. A map that pans keeps its drag inside a `ScrollView` (`ImpellerView.KeepsDrag`).
- **Accessibility**: the map reads as a group named after its center and credit, with "Zoom in" / "Zoom out" custom
  actions; each pin or cluster on screen and the open info window are buttons of their own (activating one taps it).
  The Skia map has no semantics of its own, so this goes further than the port.
- Not drawn yet (as in the Skia map): `IsShowingUser` (the user's location) and traffic.

## Shiny Controls and Shiny Shell

The gallery's Shiny Controls and Shiny Shell tabs are copied from the Skia gallery and run on integration libraries
in this repo: `Shiny.Maui.Controls.Drawn` (`UseDrawnImpeller().UseShinyControlsDrawn()`, written once for every drawn
backend: StaggeredGrid, VirtualizedGrid, CarouselGallery, FrostedGlassView's backdrop blur, keyboard shortcut keys,
borderless fields, the chat editor, Gantt drags, and browser file drop; see [../drawn/readme.md](../drawn/readme.md)),
`Shiny.Maui.Controls.Camera.Drawn` and `Shiny.Maui.Controls.MediaElement.Drawn` (`UseShinyCameraDrawn()`,
`UseShinyMediaElementDrawn()`, also written once for every drawn backend). The SkiaSharp-drawn controls (Office, FloorPlan) are left out.
Other third-party libraries: see the plan in [../plans/third-party-libraries.md](../plans/third-party-libraries.md).

## Next

1. **Linux and Windows verification:** Linux pointer, typing, clipboard, wheel, the AT-SPI tree and the system
   accessibility settings are checked on X11 and headless Wayland (`tests/impeller-linux-input`); left are IME
   (IBus/Fcitx over text-input-v3), multi-touch and touchpad pinch, webcams, Orca by ear and real desktops (GNOME, KDE).
   Windows input, IME, web views and media, the UI Automation bridge (Narrator, NVDA, Inspect) and DPI changes need a
   Windows machine (see the two plans).
2. **Media on Android:** the OES copy is written; the Shiny Controls tab's MediaElement, VideoText and CameraView pages
   play video there now, untested on a device so far.
3. **Third-party libraries without their handlers:** parked; see [../plans/third-party-libraries.md](../plans/third-party-libraries.md).
4. **Tests:** `tests/Platform.Maui.Impeller.Tests` (accessibility, controls, layout, text, shell; run in CI) has
   Skia's GPU-free tests; Skia's pixel tests draw with SkiaSharp and would need an Impeller rasterizer without a GPU.
