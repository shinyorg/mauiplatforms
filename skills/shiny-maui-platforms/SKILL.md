---
name: shiny-maui-platforms
description: Overview and router for MAUI Platforms (shinyorg/mauiplatforms) - custom .NET MAUI backends for platforms MAUI doesn't support - the browser as real DOM elements (Platform.Maui.Web), Apple TV (Platform.Maui.TvOS), and three drawn backends that paint the whole UI themselves on macOS, iOS, Android, the web, Linux and Windows (Platform.Maui.Skia, Platform.Maui.Impeller, Platform.Maui.Graphics); how to choose one, which package and TFM each head needs, compilation symbols, release families and versions, and which skill covers the rest
auto_invoke: true
triggers:
  - mauiplatforms
  - maui platforms
  - shinyorg/mauiplatforms
  - maui backend
  - custom maui backend
  - maui on the web
  - maui in the browser
  - maui webassembly
  - maui wasm
  - maui apple tv
  - maui tvos
  - maui linux
  - maui gtk
  - maui windows win32
  - drawn backend
  - drawn maui
  - skia backend
  - impeller backend
  - maui graphics backend
  - Platform.Maui.Web
  - Platform.Maui.TvOS
  - Platform.Maui.Skia
  - Platform.Maui.Impeller
  - Platform.Maui.Graphics
  - Platform.Maui.Drawn
  - Platform.Maui.Web.Essentials
  - Platform.Maui.Essentials.TvOS
  - net11.0-browser
  - net11.0-tvos
  - UseMauiAppWeb
  - UseTvOSMauiApp
  - UseMauiAppSkia
  - UseMauiAppImpeller
  - UseMauiAppMg
  - OperatingSystem.IsSkia
  - Platform.Maui.Themes
  - MauiThemes
  - ThemeOptions
  - maui theme
  - custom maui theme
  - OperatingSystem.IsImpeller
  - OperatingSystem.IsMg
  - "#if SKIA"
  - "#if DRAWN"
  - "#if IMPELLER"
  - "#if MAUIGRAPHICS"
  - "#if WEB"
  - PackageInfo
  - skia-v
  - impeller-v
  - mg-v
  - drawn-v
  - controls-v
---

# Shiny MAUI Platforms (overview and router)

You are an expert in MAUI Platforms, the set of custom .NET MAUI backends in
[shinyorg/mauiplatforms](https://github.com/shinyorg/mauiplatforms). Use this skill to pick a backend and host, get
package ids, target frameworks and compilation symbols right, and then hand off to the backend's own skill.

## When to Use This Skill

- The user wants a MAUI app in the browser, on Apple TV, on Linux, on plain Win32, or drawn identically everywhere
- The user asks which backend (DOM web, Skia, Impeller, Maui.Graphics, tvOS) to choose
- The user needs a package id, TFM, compilation symbol or release tag for one of these backends
- The project references any `Platform.Maui.*` package from this repository

## Every backend works the same way

- It uses MAUI's platform-agnostic `net11.0` assemblies and registers its own handler for every control, page and
  layout. MAUI's own layout engine measures and arranges.
- Instead of `UseMauiApp<App>()` the app calls the backend's registration (table below). Everything else is ordinary
  MAUI: XAML or C# pages, Shell, NavigationPage, bindings, styles, `DisplayAlertAsync`.
- All backends build against .NET MAUI 11 (`Microsoft.Maui.Controls` 11.0.10 or later) and need the .NET 11 SDK.
- **Don't set `<UseMaui>true</UseMaui>`** in a head project (the only exception is the web single project through
  `Platform.Maui.Web.Sdk`). The packages bring in MAUI's libraries; no MAUI workload is needed.
- Essentials come from each platform's Essentials package: `Platform.Maui.Drawn.Essentials` (macOS, Windows) and
  `Platform.Maui.Drawn.Linux.Essentials` (Linux) for every drawn backend, with `UseDrawnEssentials()`;
  `Platform.Maui.Web.Essentials` in the browser; iOS and Android drawn heads use MAUI's own Essentials.

## Choosing a backend

| Backend | Renders with | Hosts | Choose it when | Skill |
|---|---|---|---|---|
| Web (DOM) `Platform.Maui.Web` | Real DOM elements (`<button>`, `<input>`, `<dialog>`, SVG, canvas). No Blazor | Browser (WebAssembly) | The app must feel like a web page: text selection, find-in-page, browser accessibility, small download, no workload | `shiny-maui-web` |
| Apple TV `Platform.Maui.TvOS` | Native UIKit views, Siri Remote focus engine | tvOS | An Apple TV app | `shiny-maui-tvos` |
| Skia `Platform.Maui.Skia` | Skia on one GPU surface per window (Metal, OpenGL ES, WebGPU/WebGL2, D3D12) | macOS, iOS, Android, web, Linux, Windows | Pixel-identical UI everywhere, the most mature drawn backend, SkiaSharp views (`SKCanvasView`) and Shiny Office | `shiny-maui-skia` |
| Impeller `Platform.Maui.Impeller` | Flutter's Impeller (Metal, OpenGL ES 3, WebGL2, ANGLE) | macOS, iOS, Android, web, Linux, Windows | Drawn UI with no SkiaSharp in the app, lowest iOS memory | `shiny-maui-impeller` |
| Maui.Graphics `Platform.Maui.Graphics` | Microsoft.Maui.Graphics `ICanvas` on each OS's 2D API (Canvas 2D, CoreGraphics, Android Canvas, Cairo, GDI+) | macOS, iOS, Android, web, Linux, Windows | Drawn UI with no GPU library at all (HarfBuzz is the only native dependency), cheapest frames | `shiny-maui-graphics` |

macOS **AppKit with native controls** is not here: that backend moved to dotnet/maui-labs (`platforms/MacOS`). Use a
drawn backend's macOS host here, or maui-labs for native AppKit.

Cross-cutting skills: `shiny-maui-drawn` (write a control once for every drawn backend), `shiny-maui-platform-controls`
(Shiny.Maui.Controls on these backends), `shiny-maui-hotreload`, `shiny-maui-devflow`.

## Registration per host

| Backend | macOS | iOS | Android | Web | Linux | Windows |
|---|---|---|---|---|---|---|
| Web (DOM) | | | | `UseMauiAppWeb(_ => new App())` | | |
| tvOS | | `UseTvOSMauiApp(_ => new App())` (tvOS) | | | | |
| Skia | `UseMauiAppSkiaMacOS` | `UseMauiAppSkiaIos` | `UseMauiAppSkiaAndroid` | `UseMauiAppSkiaWeb` | `UseMauiAppSkiaLinux` | `UseMauiAppSkiaWindows` |
| Impeller | `UseMauiAppImpellerMacOS` | `UseMauiAppImpellerIos` | `UseMauiAppImpellerAndroid` | `UseMauiAppImpellerWeb` | `UseMauiAppImpellerLinux` | `UseMauiAppImpellerWindows` |
| Maui.Graphics | `UseMauiAppMgMacOS` | `UseMauiAppMgIos` | `UseMauiAppMgAndroid` | `UseMauiAppMgWeb` | `UseMauiAppMgLinux` | `UseMauiAppMgWindows` |

The drawn backends take an app factory, not a type: `.UseMauiAppSkiaMacOS(_ => new App())`. Each drawn host has an
application base class (`MacSkiaApplication`, `IosImpellerApplication`, `WebMgApplication`, ...; Android uses an
activity: `SkiaActivity`, `ImpellerActivity`, `MgActivity`). Full package/TFM matrix: `reference/packages.md`.

## Target frameworks per head

| Head | TFM | SDK | OutputType |
|---|---|---|---|
| Web (any backend) | `net11.0-browser` | `Microsoft.NET.Sdk.WebAssembly` (not BlazorWebAssembly) | `Exe` |
| macOS | `net11.0-macos` | `Microsoft.NET.Sdk` | `Exe` |
| iOS | `net11.0-ios` | `Microsoft.NET.Sdk` | `Exe` |
| Android | `net11.0-android` | `Microsoft.NET.Sdk` | `Exe` |
| Linux (GTK 4) | `net11.0` (there is no Linux TFM) | `Microsoft.NET.Sdk` | `Exe` |
| Windows (Win32, no Windows App SDK) | `net11.0-windows` (no OS version) | `Microsoft.NET.Sdk` | `WinExe` |
| Apple TV | `net11.0-tvos` | `Microsoft.NET.Sdk` | `Exe` |
| Shared code (pages, App, view models) | `net11.0` | `Microsoft.NET.Sdk` | library |

Workloads: `macos`, `ios`, `android`, `tvos` for those heads; `wasm-tools` for the **drawn** web heads (their native
code links into `dotnet.native.wasm`). The DOM web backend needs no workload (`wasm-tools` only for AOT).

## Compilation symbols

Each backend's `buildTransitive` props add symbols to the project that references it:

| Package referenced | Symbols |
|---|---|
| `Platform.Maui.Skia*` | `SKIA`, `DRAWN` |
| `Platform.Maui.Impeller*` | `IMPELLER`, `DRAWN` |
| `Platform.Maui.Graphics*` | `MAUIGRAPHICS`, `DRAWN` |
| `Platform.Maui.Web` | `WEB` (plus `BROWSER` from the `net11.0-browser` TFM) |

```csharp
#if SKIA
    // only on the Skia backend
#elif DRAWN
    // another drawn backend
#endif
```

Symbols apply per project. A `net11.0` shared library used by several backends' heads gets none of them, so check at
run time instead:

```csharp
OperatingSystem.IsSkia();      // Platform.Maui.Skia, true once a UseMauiAppSkia... ran
OperatingSystem.IsImpeller();  // Platform.Maui.Impeller
OperatingSystem.IsMg();        // Platform.Maui.Graphics
OperatingSystem.IsBrowser();   // combine with the above for the host
DrawnPlatform.CurrentOrNull?.Backend;  // Platform.Maui.Drawn: "Skia", "Impeller", "Maui.Graphics", "Native" or null
```

## Releases and versions

Every family has its own version and its own git tag; only tags publish to nuget.org. All are prereleases (beta).

| Family | Packages | Tag | Latest tag at the time of writing |
|---|---|---|---|
| Web | `Platform.Maui.Web*` (with `Platform.Maui.Web.Essentials`, `.Maps`, `.SkiaSharp`, `.Templates`, `.Sdk`) | `vX.Y.Z` | `v0.9.7-beta` |
| tvOS | `Platform.Maui.TvOS`, `Platform.Maui.Essentials.TvOS` | `tvos-vX.Y.Z` (released by `v` tags with web up to `v0.9.4-beta`) | `tvos-v0.9.6-beta` |
| Skia | `Platform.Maui.Skia*` | `skia-vX.Y.Z` | `skia-v0.4.0-beta` |
| Impeller | `Platform.Maui.Impeller*` | `impeller-vX.Y.Z` | `impeller-v0.3.15-beta` |
| Maui.Graphics | `Platform.Maui.Graphics*` | `mg-vX.Y.Z` | `mg-v0.2.12-beta` |
| Drawn layer | `Platform.Maui.Drawn`, `.Skia`, `.Impeller`, `.Graphics`, `.DevFlow`, `.Essentials`, `.Linux.Essentials` | `drawn-vX.Y.Z` | `drawn-v0.1.0-beta.3` |
| Themes | `Platform.Maui.Themes`, `.Skia`, `.Impeller`, `.Graphics`, `.Web` | `themes-vX.Y.Z` | `themes-v0.1.3-beta` |
| Shiny controls for these backends | the 10 `Shiny.Maui.Controls.*` packages of this repo | `controls-vX.Y.Z` | `controls-v1.0.0-beta.1` |

Rules for generated project files:
- Float on prereleases (`Version="*-*"`) or pin an exact version. Never mix the Skia version into Impeller packages, etc.:
  each family versions independently.
- `Platform.Maui.Web.Essentials` (the browser Essentials) is in the web family and is shared by **every** web head,
  DOM and drawn.
- `Platform.Maui.Drawn.Essentials` and `Platform.Maui.Drawn.Linux.Essentials` (the macOS, Windows and Linux
  Essentials) are in the drawn family and shared by every drawn backend; they don't reference a backend.
- The drawn layer and the Shiny controls packages aren't on nuget.org until their first tag: until then reference the
  projects from a clone, and say so.
- Each backend assembly (`Platform.Maui.Skia`, `.Impeller`, `.Graphics`, `.Web`) is getting a generated
  `PackageInfo` class (`Id`, `Version`, `Commit`) in its root namespace (`Microsoft.Maui.Platform.Skia.PackageInfo`,
  `Microsoft.Maui.Platform.Impeller.PackageInfo`, `Microsoft.Maui.Platform.MauiGraphics.PackageInfo`,
  `Microsoft.Maui.Platform.Web.PackageInfo`) to show which build is running. In Skia and Impeller from 0.3.2-beta and
  Maui.Graphics from 0.2.1-beta, `Platform.Maui.Web` from 0.9.1-beta.

## Project layout for several hosts

```
MyApp.Shared/      net11.0 library: App, pages, view models, MauiProgram.ConfigureApp(this MauiAppBuilder)
MyApp.MacOS/       net11.0-macos head:   backend package + Program.cs
MyApp.iOS/         net11.0-ios head
MyApp.Android/     net11.0-android head: MainActivity
MyApp.Web/         net11.0-browser head: Program.cs + wwwroot/index.html
MyApp.Linux/       net11.0 head
MyApp.Windows/     net11.0-windows head
```

Each head calls its host's `UseMauiApp...` first and then the shared `ConfigureApp()` extension. The heads can also be
one multitargeted project, each host's entry point in `Platforms/<Host>` and `-f` picking the host (plain `net11.0` is
Linux; `Platform.Maui.Web.Sdk` as the project SDK builds the browser target with the WebAssembly SDK, with
`MauiWebImplicitPackageReference` false since the browser host is the backend's): `samples/SampleSkia`, `samples/SampleImpeller` and `samples/SampleGraphics` are laid out that way (a `*.Shared`
project plus one `Sample<Backend>` project with a target framework per host, all compiling the pages in
`samples/SampleGallery`). The other samples: `samples/SampleWeb` (DOM),
`samples/SampleSingle` (MAUI single project plus the browser), `samples/SampleTv`.

## Best Practices

1. Reference the backend package from each head (`Platform.Maui.Skia`, `.Impeller` or `.Graphics`; NuGet picks the host from the head's TFM), or `Platform.Maui.Skia.Linux` (and so on) on a Linux head. The old per-host packages (`Platform.Maui.Skia.MacOS`, `.iOS`, `.Android`, `.Windows`, `.Web`, and the same for the other two) are no longer published.
2. Keep app code in a `net11.0` shared project; keep host projects to the csproj and entry point.
3. Use factory registrations (`AddSingleton<IFoo>(sp => new Foo())`, `AddHandler<TView>(_ => new Handler())`): the drawn backends use no reflection and are trim and AOT friendly.
4. Prefer compiled bindings (`x:DataType`, `SetBinding(..., static (Item i) => i.Name)`): web Release builds are trimmed.
5. Do platform-specific work behind the symbols or runtime checks above, never `#if ANDROID`/`#if IOS` alone (the web, Linux and Windows heads define neither).
6. Say clearly what is beta, preview or unreleased; don't promise features the status sections in the backend skills list as missing.

## Themes

`Platform.Maui.Themes` gives any of these backends (and native MAUI) full runtime-switchable themes. To make one, use
`MauiThemes.Create(new ThemeOptions { Id, Name, BasedOn, Primary, ... })`, `MauiThemes.Register` it for pickers, and
check it with `ThemeContrast.Check(theme, comparedTo: base)` in a test. Recipe and every option: `reference/themes.md`.

## Reference Files

- `reference/packages.md` - every package id, TFM, host class, Essentials call and namespace
- `reference/themes.md` - using the themes, making your own (`ThemeOptions`), checking contrast
