# MAUI Web Runner

Runs the .NET MAUI app inside an **Android APK** or **iOS IPA** in the browser, with no emulator. The app's own
assemblies run on .NET for WebAssembly with the platform layer swapped for one of this repo's browser backends, or HTML and
Skia side by side.

**▶ Try it: [shinyorg.github.io/mauiplatforms/runner](https://shinyorg.github.io/mauiplatforms/runner/)** (also the
*Runner* link on the web gallery). It's deployed with the gallery on each release.


| Renderer | Backend | Draws with |
|---|---|---|
| **HTML** (`dom/`) | Platform.Maui.Web | Real HTML elements: browser text, selection and accessibility |
| **Skia** (`skia/`) | Platform.Maui.Skia.Web | Skia, into one canvas: WebGPU, falling back to WebGL2, then the CPU |
| **Graphics** (`graphics/`) | Platform.Maui.Graphics.Web | Microsoft.Maui.Graphics, into one canvas on Canvas 2D (no SkiaSharp views) |
| **Impeller** (`impeller/`) | Platform.Maui.Impeller.Web | Flutter's Impeller, into one canvas on WebGL2 (no SkiaSharp views, maps, Shiny controls or web views) |
| **Both** (`both.html`) | HTML and Skia, one iframe and one .NET runtime each | Side by side, to compare |

Everything happens in the tab: the page is static files, and nothing is uploaded.

> **Best effort.** It *tries* to create a web version of the app. It can't always account for custom handlers,
> platform code (`#if ANDROID` / `#if IOS`), native libraries or third-party packages with platform builds.

## Run your own project: the `mauiwebrunner` CLI

Download the executable for your machine from the site's `cli/` folder (`mauiwebrunner-osx-arm64`, `-osx-x64`,
`-win-x64.exe`, `-linux-x64`), or from the links on the start page. It needs .NET 10 or later.

```bash
curl -fLo mauiwebrunner https://shinyorg.github.io/mauiplatforms/runner/cli/mauiwebrunner-osx-arm64 && chmod +x mauiwebrunner
./mauiwebrunner src/MyApp                  # build the Android head, run it as HTML
./mauiwebrunner src/MyApp -p ios -r both   # build the iOS head (Mac + Xcode), both renderers side by side
./mauiwebrunner MyApp-Signed.apk -r skia   # an .apk, .ipa or .app you already have
```

1. **Package.** An `.apk` / `.ipa` is used as is, and an `.app` is zipped as an `.ipa`. A project (`.csproj`, or a
   folder with one) is built with `dotnet build`, Android by default (`-p ios` for the iOS head), with the flags the
   runner needs: `EmbedAssembliesIntoApk=true` for Android, and `EnableCodeSigning=false` plus
   `PublishReadyToRunStripILBodies=false` for iOS, so the IL is kept. Anything after `--` goes to `dotnet build`.
2. **Serve.** Shiny.Net.HttpServer serves the package at `/__app/` and the runner beside it on `localhost` (port
   5733, or a free one). The runner comes from GitHub Pages and is cached in `~/.mauiwebrunner/site/<build>` per
   deployed build (`version.txt`), so it works offline once cached. `--site dist` serves a local build instead.
3. **Open.** The default browser opens on `?apk=__app/<package>&renderer=dom|skia|graphics|impeller|both`.

`./build-site.sh` builds the four executables (framework-dependent single files, about 2 MB each) into `dist/cli/`.

## Build and run

It builds against this repo's backends by project reference (`MauiPlatformsRoot`, the repo root by default), and is never
packed (`Directory.Build.props`). It needs the .NET 11 SDK and the `wasm-tools` workload (SkiaSharp is linked into
`dotnet.native.wasm`). CI builds it on every branch build, and a release deploys `dist/` to Pages under `runner/`.

```bash
./build-site.sh                  # the three renderers and the CLI into dist/
cd dist && python3 -m http.server 8000
# open http://localhost:8000/, pick a renderer, drop an .apk or .ipa (or click a sample)
```

`dotnet run --project Runner.Web` (or `Runner.Skia`, `Runner.Graphics`, `Runner.Impeller`) serves one renderer on its own; open it with `?apk=<url>` or drop a file on it.

Links can choose for you: `?apk=<url>&renderer=dom|skia|graphics|impeller|both` on the start page.

### The sample app

`TestApp/` is the stock `dotnet new maui` app the samples in `site/samples/` were built from:

```bash
# APK
dotnet build TestApp -f net11.0-android -c Release -p:RuntimeIdentifier=android-arm64
# IPA (keep the IL: Release iOS strips it by default), then zip Payload/TestApp.app
dotnet build TestApp -f net11.0-ios -c Release -p:RuntimeIdentifier=ios-arm64 \
  -p:EnableCodeSigning=false -p:PublishReadyToRunStripILBodies=false
```

## Layout

| Folder | What |
|---|---|
| `site/` | The start page (renderer choice, file drop, samples) and `both.html`. No .NET. |
| `shared/wwwroot/` | The runner page, its script and service worker, linked into every renderer. |
| `Runner.Core/` | What the renderers share: reading the package, retargeting the app with Cecil, loading it, the run flow. |
| `Runner.Web/` | The HTML renderer: its application class and shim. |
| `Runner.Skia/` | The Skia renderer: its application class and shim. |
| `Runner.Graphics/` | The Microsoft.Maui.Graphics renderer: its application class and shim. |
| `Runner.Impeller/` | The Impeller renderer: its application class and shim (needs `eng/impeller/fetch-natives.sh browser-wasm` first). |
| `Cli/` | The `mauiwebrunner` CLI. |
| `TestApp/` | The stock MAUI app the samples were built from. |

The renderers are separate builds, not a switch, because they link different SkiaSharp builds into `dotnet.native.wasm`
(4.151 for the HTML renderer's SKCanvasView, 4.159 with Graphite and Dawn for the Skia renderer).

## How it works

1. **Hand over.** The start page puts the file in the Cache API (shared by the origin) and opens the renderer page(s).
2. **Unpack** (`Runner.Core/Apk/AppPackage.cs`).
   - APK: the assembly store (`lib/<abi>/libassembly-store.so` on .NET 11, `libassemblies.<abi>.blob.so` on .NET 9/10), with `XAZS` (zstd) and `XALZ` (LZ4) entries decompressed. Assets come from `assets/`, and the densest `res/drawable-*/` PNG of each image is used.
   - IPA: loose DLLs from `Payload/X.app/`. The densest `@Nx` image is used, with Apple's CgBI PNGs converted back to standard PNGs (`CgbiPng.cs`).
3. **Serve assets.** Each renderer's service worker serves the fonts, images and raw assets, from a cache of its own, at the URLs its backend requests.
4. **Retarget the app assembly with Cecil** (`AppLoader.cs`). It's the assembly with a static `CreateMauiApp()`.
   - `UseMauiApp<App>()` goes to the renderer's shim: `UseMauiAppWeb<App>().UseWebEssentials()` or `UseMauiAppSkiaWeb(...).UseWebEssentials()` (every renderer shares `Platform.Maui.Essentials.Web`).
   - `MauiAppBuilder.Build()` goes through the shim's `Build()`, which adds the renderer's companions (below) first.
   - Platform types (`MainActivity`, `MainApplication`, `Resource`, `AppDelegate`, `SceneDelegate`) are removed. Methods that still reference them become `throw new PlatformNotSupportedException()`.
   - The image is written back IL-only, without the ReadyToRun header.
5. **Load.** The runner's own assemblies (the BCL, MAUI and the bundled libraries) always win. Anything else the app needs loads from the package on demand, with its R2R header cleared.

A Shell with a single flyout entry (the template's) runs without its side menu; apps with several keep theirs.
"Try another app" goes back to the start page: one .NET runtime hosts one MAUI app.

## Companions

Each renderer bundles browser builds of these, and adds their registration when the app references the library (or
configuring the app loaded it):

| Library | HTML renderer | Skia renderer |
|---|---|---|
| Shiny.Maui.Controls | `UseShinyControlsWeb()` | `UseShinyControlsSkia().UseShinyControlsSkiaHandlers().UseShinyControlsSkiaWeb()` |
| Shiny.Maui.Controls.Camera | `UseShinyCameraWeb()` | `UseShinyCameraSkia()` |
| Shiny.Maui.Controls.MediaElement | `UseShinyMediaElementWeb()` | `UseShinyMediaElementSkia()` |
| SkiaSharp.Views.Maui.Controls | `UseSkiaSharpWeb()` | `UseSkiaSharpSkia()` |
| Microsoft.Maui.Controls.Maps | `UseMauiMapsWeb()` | `UseMauiMapsSkia()` |

Shiny.Maui.Shell, Shiny.Core and Shiny.Hosting.Maui are bundled as their `net11.0` builds. Nothing is trimmed or
AOT-compiled (the app arrives at runtime), so reflection works.

## Known gaps

- IPAs need their IL: Release iOS builds strip it by default (detected, with the rebuild flags shown).
- Pre-.NET 9 APK store format (v1) isn't read; `.aab` and split APKs aren't supported.
- APKs with shortened resource paths (`res/AB.png`, via `resources.arsc`) won't map image names.
- Library version skew: the bundled version stands in for whatever version the app was built against.
- The companion path is untested against a real app that uses Shiny; only the stock template has been run.
