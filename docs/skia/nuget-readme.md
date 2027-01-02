# Platform.Maui.Skia (beta)

A .NET MAUI backend drawn entirely by Skia. Each window is one GPU surface, and Skia draws the whole UI into it,
so you get the same pixels on every platform from MAUI's own layout and your existing pages.

| Package | What it is |
|---|---|
| `Platform.Maui.Skia` | The backend, one package with a build per target framework: the platform-agnostic core (`net11.0`: scene, input, text, drawn controls and handlers) and the hosts for macOS (`net11.0-macos`: AppKit, Metal), iOS (`net11.0-ios`: UIKit, Metal), Android (`net11.0-android`: OpenGL ES), Windows (`net11.0-windows`: Win32, Direct3D 12) and the browser (`net11.0-browser`: WebAssembly, WebGPU, falling back to WebGL2 and then the CPU) |
| `Platform.Maui.Skia.Linux` | Linux host (GTK 4, Wayland and X11), OpenGL. Linux has no target framework of its own, so its host is a separate `net11.0` package |
| `Platform.Maui.Drawn.Essentials`, `Platform.Maui.Drawn.Linux.Essentials`, `Platform.Maui.Web.Essentials` | MAUI Essentials for the macOS and Windows hosts, the Linux host and the browser (`UseDrawnEssentials()`; the Drawn ones are shared by every drawn backend and `Platform.Maui.Web.Essentials` by every web backend; iOS and Android use MAUI's own) |
| `Platform.Maui.Skia.Maps` | MAUI's Map control drawn by Skia (OpenStreetMap and Esri tiles) |
| `Platform.Maui.Skia.SkiaSharp` | SkiaSharp's `SKCanvasView` drawing straight into the scene |

On Linux the host needs GTK 4. WebView and HybridWebView also need WebKitGTK 6 (`libwebkitgtk-6.0-4`), and
MediaElement, VideoText and CameraView need GStreamer 1.0 with the base and good plugins (`gstreamer1.0-libav` for
H.264/AAC). Both are optional: they're loaded on first use, and without them a web view shows a placeholder and a
player reports a failure. On Windows, WebView and HybridWebView use the WebView2 runtime (part of
Windows 11; the loader ships in the package), and media uses Media Foundation.

## Getting started

Reference `Platform.Maui.Skia` from each platform head (`Platform.Maui.Skia.Linux` on Linux): NuGet picks the host
for the head's target framework. Then start the app with the host's builder method, passing a factory for your `App`:

```csharp
var builder = MauiApp.CreateBuilder();
builder.UseMauiAppSkiaMacOS(_ => new App());   // or UseMauiAppSkiaIos / UseMauiAppSkiaAndroid / UseMauiAppSkiaWeb / UseMauiAppSkiaLinux / UseMauiAppSkiaWindows
return builder.Build();
```

`OperatingSystem.IsSkia()` returns true once a host's `UseMauiAppSkia...` has run, so shared code can tell it is
on the Skia backend (with `OperatingSystem.IsBrowser()` and the rest saying which host).

The backend uses no reflection and is trim and AOT friendly. Handlers and services are registered with factories, so
there are no type-activated registrations.

Before the next release, each platform had its own host package (`Platform.Maui.Skia.MacOS`, `.iOS`, `.Android`,
`.Windows`, `.Web`). They're now one package, `Platform.Maui.Skia`, with a target framework per platform, and the old
IDs are no longer published. Replace the host package references with `Platform.Maui.Skia`. The host namespaces
didn't change; a browser app's static assets are now under `_content/Platform.Maui.Skia/`. The Essentials are now one
implementation shared by every drawn backend: replace `Platform.Maui.Skia.Essentials` (earlier `.MacOS.Essentials` /
`.Windows.Essentials`) with `Platform.Maui.Drawn.Essentials` and `Platform.Maui.Skia.Linux.Essentials` with
`Platform.Maui.Drawn.Linux.Essentials`, then `using Microsoft.Maui.Essentials.Skia.MacOS;` (or `.Windows`, `.Linux`)
with `using Microsoft.Maui.Essentials.Drawn;` and `UseSkiaMacOSEssentials()` (or `UseSkiaWindowsEssentials()`,
`UseSkiaLinuxEssentials()`) with `UseDrawnEssentials()`.

## Give the backend your colors

What the app doesn't style, the drawn controls take from `SkiaTheme` tokens (focus rings, selected rows, switches,
bars, menus). The defaults are a purple Material palette: replace them once, before `MauiApp.CreateBuilder()`:

```csharp
SkiaTheme.Light = SkiaTheme.Light with { Primary = SKColor.Parse("#512BD4"), PrimaryContainer = SKColor.Parse("#DFD8F7") };
SkiaTheme.Dark = SkiaTheme.Dark with { Primary = SKColor.Parse("#AC99EA"), PrimaryContainer = SKColor.Parse("#2B0B98") };
```

The backend's readme maps the .NET MAUI template's colors (`Primary`, `Secondary`, `Gray100`...) to the tokens.

## Control libraries with platform code

A library whose iOS or Android build is written for MAUI's native handlers is used in its portable `net11.0` build:
list it with `<SkiaPortablePackage Include="Its.Package.Id" />` in the app's project file. The portable build of such a
library often has **stubs** where its platform code would be: methods that throw `NotImplementedException` or do
nothing (no text, no touch, no redraw, or handlers that throw). The exceptions the backend catches are written to the
console as `[maui-skia] <what> failed: ...` and raised as `SkiaDiagnostics.UnhandledException`. Register handlers of
your own for those views (`builder.ConfigureMauiHandlers(h => h.AddHandler<TheView>(_ => new MyHandler()))`):
`SkiaView.Invalidate()` redraws a node on the next frame, and the input rules for a control that draws itself
(`HandlesInput`, `Handled` on the press, `YieldsDragToAncestors`) are in the backend's readme.

## Compilation symbols

Apps that reference a Platform.Maui.Skia package get two compilation symbols: `SKIA` for code specific to this backend, and
`DRAWN` for code shared by the drawn backends (Skia, Impeller and Microsoft.Maui.Graphics each define it):

```csharp
#if SKIA
    // only on the Platform.Maui.Skia backend
#elif DRAWN
    // on another drawn backend
#endif
```

This is a beta release, so expect gaps and changes between versions. You'll find the full documentation, the sample
gallery and the status of each feature at https://github.com/shinyorg/mauiplatforms/tree/main/docs/skia.
