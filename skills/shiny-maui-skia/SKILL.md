---
name: shiny-maui-skia
description: Set up a .NET MAUI app on the Skia-drawn backend (Platform.Maui.Skia) - one GPU surface per window, the same pixels on macOS (Metal), iOS (Metal), Android (OpenGL ES), the web (WebGPU, WebGL2, CPU), Linux (GTK 4) and Windows (Win32, D3D12) - one multitargeted package (Linux separate), shared project plus one head per host, csproj, Program/MainActivity with UseMauiAppSkia..., Essentials per host, resources, SkiaTheme colors, SkiaPortablePackage for control libraries with native builds, Maps and SKCanvasView add-ons, AOT on the web, and status per host
auto_invoke: true
triggers:
  - skia backend
  - maui skia
  - skia drawn maui
  - drawn maui app
  - Platform.Maui.Skia
  - Platform.Maui.Skia.Essentials
  - Platform.Maui.Drawn.Essentials
  - Platform.Maui.Drawn.Linux.Essentials
  - Platform.Maui.Skia.MacOS
  - Platform.Maui.Skia.iOS
  - Platform.Maui.Skia.Android
  - Platform.Maui.Skia.Web
  - Platform.Maui.Skia.Linux
  - Platform.Maui.Skia.Windows
  - Platform.Maui.Skia.Maps
  - Platform.Maui.Skia.SkiaSharp
  - UseMauiAppSkiaMacOS
  - UseMauiAppSkiaIos
  - UseMauiAppSkiaAndroid
  - UseMauiAppSkiaWeb
  - UseMauiAppSkiaLinux
  - UseMauiAppSkiaWindows
  - UseSkiaMacOSEssentials
  - UseSkiaLinuxEssentials
  - UseSkiaWindowsEssentials
  - UseDrawnEssentials
  - UseMauiMapsSkia
  - UseSkiaSharpSkia
  - MacSkiaApplication
  - IosSkiaApplication
  - SkiaActivity
  - WebSkiaApplication
  - LinuxSkiaApplication
  - WindowsSkiaApplication
  - SkiaTheme
  - SkiaPortablePackage
  - SkiaUsePortablePackageAssets
  - SkiaDiagnostics
  - OperatingSystem.IsSkia
  - "#if SKIA"
  - maui-skia-backend
  - maui linux gtk4 skia
---

# Shiny MAUI Skia backend (Platform.Maui.Skia)

You are an expert in `Platform.Maui.Skia`, a .NET MAUI backend that draws the whole UI with Skia: each window is one
GPU surface, so an app gets the same pixels on every host from MAUI's own layout and its existing pages.

## When to Use This Skill

- Create or extend a MAUI app drawn by Skia on macOS, iOS, Android, the web, Linux or Windows
- Add a host head, an Essentials package, Maps or `SKCanvasView`
- Restyle the drawn controls (`SkiaTheme`) or make a third-party control library work on the backend

## Library Overview

**GitHub**: https://github.com/shinyorg/mauiplatforms (docs/skia) · **Docs**: https://shinylib.net/mauiplatforms/skia/
**Live**: https://shinyorg.github.io/mauiplatforms/skia/

`Platform.Maui.Skia` is one multitargeted package: NuGet picks the host from the head's target framework. Only Linux
(which has no target framework of its own) has a separate host package.

| Host | Package | Draws with | Essentials | Status |
|---|---|---|---|---|
| macOS (AppKit) | `Platform.Maui.Skia` (net11.0-macos) | Metal | `Platform.Maui.Drawn.Essentials` | Beta |
| iOS (UIKit) | `Platform.Maui.Skia` (net11.0-ios) | Metal | MAUI's own (nothing to add) | Beta |
| Android | `Platform.Maui.Skia` (net11.0-android) | OpenGL ES | MAUI's own (nothing to add) | Beta |
| Web (WebAssembly) | `Platform.Maui.Skia` (net11.0-browser) | WebGPU, then WebGL2, then CPU | `Platform.Maui.Web.Essentials` (shared by every web head) | Beta |
| Linux (GTK 4) | `Platform.Maui.Skia.Linux` | OpenGL, then CPU | `Platform.Maui.Drawn.Linux.Essentials` | Beta |
| Windows (Win32) | `Platform.Maui.Skia` (net11.0-windows) | Direct3D 12, then OpenGL, then CPU | `Platform.Maui.Drawn.Essentials` | Preview: not yet run on Windows |

Add-ons: `Platform.Maui.Skia.Maps` (MAUI `Map`, OpenStreetMap/Esri tiles), `Platform.Maui.Skia.SkiaSharp` (SkiaSharp's
`SKCanvasView` drawing straight into the scene). `Platform.Maui.Skia.Linux` brings the core `Platform.Maui.Skia`.
`Platform.Maui.Drawn.Essentials` and `Platform.Maui.Drawn.Linux.Essentials` are shared by every drawn backend (drawn
family, `drawn-v` tags) and registered with `UseDrawnEssentials()` (`using Microsoft.Maui.Essentials.Drawn;`).

**Migrating:** before the next release each platform had its own host package (`Platform.Maui.Skia.MacOS`, `.iOS`,
`.Android`, `.Windows`, `.Web`), and they're no longer published. Replace them with `Platform.Maui.Skia`. The host
namespaces, `using`s and `UseMauiAppSkia...` calls don't change. Web static assets moved from
`_content/Platform.Maui.Skia.Web/` to `_content/Platform.Maui.Skia/`. The Essentials are now shared by every drawn
backend: replace `Platform.Maui.Skia.Essentials` (earlier `.MacOS.Essentials` / `.Windows.Essentials`) with
`Platform.Maui.Drawn.Essentials` and `Platform.Maui.Skia.Linux.Essentials` with `Platform.Maui.Drawn.Linux.Essentials`,
`using Microsoft.Maui.Essentials.Skia.MacOS;` (or `.Windows`, `.Linux`) with `using Microsoft.Maui.Essentials.Drawn;`,
and `UseSkiaMacOSEssentials()` / `UseSkiaWindowsEssentials()` / `UseSkiaLinuxEssentials()` with `UseDrawnEssentials()`.

Version: own release family, `skia-vX.Y.Z` tags (`skia-v0.4.0-beta` at the time of writing). Beta: expect gaps and
changes. Apps get the `SKIA` and `DRAWN` compilation symbols; `OperatingSystem.IsSkia()` is true once a host's
`UseMauiAppSkia...` has run.

Requirements: .NET 11 SDK; workloads `macos`, `ios`, `android`, `wasm-tools` (web: Skia links into
`dotnet.native.wasm`) for the heads you build; Linux and Windows need none. GTK 4 on Linux machines
(`sudo apt install libgtk-4-1`). **No MAUI workload; never set `UseMaui` in a head.**

## Setup

### 1. Shared project (`MyApp.Shared`, `net11.0`)

References `Microsoft.Maui.Controls` (it compiles `*.xaml`) and holds `App`, pages, view models and one builder
extension every head calls after its `UseMauiAppSkia...`:

```csharp
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;

namespace MyApp;

public class App : Application
{
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
        => new(new MainPage());   // XAML or C# pages, Shell, bindings: everything MAUI
}

public static class MauiProgram
{
    public static MauiAppBuilder ConfigureApp(this MauiAppBuilder builder)
    {
        builder.ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));
        // builder.Services.AddSingleton<IMyService>(sp => new MyService());   // factory registrations
        return builder;
    }
}
```

### 2. One head per host

Every head: a small project that references `Platform.Maui.Skia` (+ Essentials) and the shared project, and a class
derived from the host's application type that builds MAUI with `UseMauiAppSkia...(_ => new App())`. macOS example:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-macos</TargetFramework>
    <OutputType>Exe</OutputType>
    <SupportedOSPlatformVersion>14.0</SupportedOSPlatformVersion>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <ProjectReference Include="..\MyApp.Shared\MyApp.Shared.csproj" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.MacOS;

namespace MyApp;

public class MyMacApp : MacSkiaApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaMacOS(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();

    public static void Main(string[] args) => MacSkiaApplication.Run<MyMacApp>(args);
}
```

iOS, Android, web, Linux and Windows heads (csproj, entry point, index.html, run commands): `reference/hosts.md`.

### 3. Optional add-ons

```csharp
using Microsoft.Maui.Platform.Skia.Maps;          // UseMauiMapsSkia
using Microsoft.Maui.Platform.Skia.SkiaSharpViews; // UseSkiaSharpSkia

builder
    .UseMauiAppSkiaWeb(_ => new App())   // or another host
    .UseMauiMapsSkia()                   // INSTEAD of UseMauiMaps()
    .UseSkiaSharpSkia();                 // INSTEAD of UseSkiaSharp()
```

Drawn controls, Shiny controls, DevFlow and hot reload: `shiny-maui-drawn`, `shiny-maui-platform-controls`,
`shiny-maui-devflow`, `shiny-maui-hotreload`.

## Give the backend your colors

What the app doesn't style itself (focus rings, selected rows, switches, bars, menus, dialogs) uses `SkiaTheme`
tokens, a purple Material palette by default. Replace them once, **before** `MauiApp.CreateBuilder()`:

```csharp
using Microsoft.Maui.Platform.Skia;
using SkiaSharp;

SkiaTheme.Light = SkiaTheme.Light with
{
    Primary = SKColor.Parse("#512BD4"),
    OnPrimary = SKColors.White,
    PrimaryContainer = SKColor.Parse("#DFD8F7"),
};
SkiaTheme.Dark = SkiaTheme.Dark with
{
    Primary = SKColor.Parse("#AC99EA"),
    OnPrimary = SKColor.Parse("#242424"),
    PrimaryContainer = SKColor.Parse("#2B0B98"),
};
```

Other tokens: `Background`, `Surface`, `SurfaceVariant`, `OnSurface`, `OnSurfaceMuted`, `Outline`, `Error`, `Scrim`,
`CornerRadius`, `ControlHeight`, `FocusRingWidth`, `FontFamily`, `FontSize`, `DisabledOpacity`, `FlyoutItem`.
`SkiaTheme.HighContrastLight`/`HighContrastDark` apply under the system's increased contrast. A control's own MAUI
properties and styles still win.

## Control libraries with native builds

On iOS, Android and macOS the host swaps libraries whose platform build targets native MAUI handlers for their
portable `net11.0` build (`SkiaPortablePackage` items in the package's buildTransitive props; MAUI itself,
SkiaSharp.Views.Maui, Shiny.Maui.Controls and its add-ons are already listed). Add your own:

```xml
<ItemGroup>
  <SkiaPortablePackage Include="Some.Control.Library" />
  <SkiaPortablePackage Remove="Shiny.Gamepad" />
</ItemGroup>
```

A portable build often has **stubs** where its platform code was (no text, no touch, `NotImplementedException`).
The backend catches what it can, logs `[maui-skia] <what> failed: ...` and raises `SkiaDiagnostics.UnhandledException`.
Register your own handler (`builder.ConfigureMauiHandlers(h => h.AddHandler<TheView>(_ => new MyHandler()))`), or,
better, a backend-neutral `DrawnRenderer` (`shiny-maui-drawn`).

## Code Generation Rules

1. Heads reference `Platform.Maui.Skia` (`Platform.Maui.Skia.Linux` on Linux), never the old per-host IDs; the host's
   `UseMauiAppSkia...` comes first, then Essentials (`UseDrawnEssentials()`), then the shared
   `ConfigureApp()`.
2. Pass an app factory: `UseMauiAppSkiaIos(_ => new App())`. Register services and handlers with factories; the
   backend uses no reflection and is trim/AOT friendly.
3. Resources: macOS, web, Linux and Windows take `MauiImage`/`MauiFont`/`MauiAsset` items; iOS takes
   `BundleResource` and Android `AndroidAsset` items (see `reference/hosts.md`). Images load by name; `"logo.png"`
   finds `logo.svg`, drawn as vectors.
4. Usage descriptions (`NSCameraUsageDescription`, ...) go in an `Info.plist` you add; permissions in
   `AndroidManifest.xml` as usual. The iOS package adds the scene manifest and a default launch screen.
5. Use `#if SKIA` in a head or Skia-only library; in a shared library used by several backends use
   `OperatingSystem.IsSkia()`.
6. Web head: `OverrideHtmlAssetPlaceholders=true` and the import-map `index.html` from `reference/hosts.md`.
   `RunAOTCompilation=true` works (SkiaSharp.dll and HarfBuzzSharp.dll stay interpreted automatically).
   Force a renderer with `?maui-skia-backend=webgl` (or `raster`).
7. Windows heads: plain `net11.0-windows` (no OS version), `WinExe`, `[STAThread]` `Main` returning `int`. Add
   `<EnableWindowsTargeting>true</EnableWindowsTargeting>` to build them on macOS or Linux.

## What works, and what doesn't

Works: every page type (Shell with flyout, tabs, badges, query navigation), every layout, CollectionView (virtualized,
grouping, selection), CarouselView, RefreshView, SwipeView (Reveal and Drag transitions), all input controls with IME and clipboard, drawn
Picker/DatePicker/TimePicker popups, Image (file, URI, stream, font glyph, SVG), Shapes, GraphicsView, WebView and
HybridWebView (platform views over the canvas), gestures including pinch and drag/drop, hover, menu bars and
accelerators on macOS, multiple windows, light/dark, accessibility (VoiceOver on macOS/iOS, TalkBack, ARIA mirror on
the web), video and camera in the scene (web, macOS, iOS, Android), dirty-region repaint.

Gaps: Windows host never run on Windows; drawn-only popups have no MAUI element; libraries with native-only handlers
need a handler or drawn renderer. Status per host: `docs/skia/readme.md`, `docs/skia/linux.md`,
`docs/skia/windows.md`, `docs/skia/ios-android.md` in the repository.

## Reference Files

- `reference/hosts.md` - csproj and entry point for iOS, Android, web, Linux and Windows heads, and how to run each
