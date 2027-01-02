# Platform.Maui.Impeller (preview)

A .NET MAUI backend drawn entirely by Flutter's Impeller renderer. Each window is one GPU surface, and Impeller draws
the whole UI into it, so you get the same pixels on every platform from MAUI's own layout and your existing pages.

| Package | What it is |
|---|---|
| `Platform.Maui.Impeller` | The backend, one package with a build per target framework: the platform-agnostic core (`net11.0`: scene, input, text, drawn controls and handlers) and the hosts for macOS (`net11.0-macos`: AppKit, Metal), iOS (`net11.0-ios`: UIKit, Metal), Android (`net11.0-android`: OpenGL ES), Windows (`net11.0-windows`: Win32, OpenGL ES on ANGLE over Direct3D 11) and the browser (`net11.0-browser`: WebAssembly, WebGL2) |
| `Platform.Maui.Impeller.Interop` | The generated binding of Impeller's C API |
| `Platform.Maui.Impeller.Linux` | Linux host (GTK 4, Wayland and X11), OpenGL ES. Linux has no target framework of its own, so its host is a separate `net11.0` package |
| `Platform.Maui.Drawn.Essentials`, `Platform.Maui.Drawn.Linux.Essentials`, `Platform.Maui.Web.Essentials` | MAUI Essentials for the macOS and Windows hosts, the Linux host and the browser (`UseDrawnEssentials()`; the Drawn ones are shared by every drawn backend and `Platform.Maui.Web.Essentials` by every web backend; iOS and Android use MAUI's own) |
| `Platform.Maui.Impeller.Native.*` | Impeller itself for each platform (`Platform.Maui.Impeller` depends on the right one for each target framework, and `Platform.Maui.Impeller.Linux` on the Linux one) |

On Linux the host needs GTK 4. WebView and HybridWebView also need WebKitGTK 6 (`libwebkitgtk-6.0-4`), and
MediaElement, VideoText and CameraView need GStreamer 1.0 with the base and good plugins (`gstreamer1.0-libav` for
H.264/AAC). Both are optional: they're loaded on first use, and without them a web view shows a placeholder and a
player reports a failure. On Windows, WebView and HybridWebView use the WebView2 runtime (part of Windows 11; the
loader ships in the package), and media uses Media Foundation.

## Getting started

Reference `Platform.Maui.Impeller` from each platform head (`Platform.Maui.Impeller.Linux` on Linux): NuGet picks the
host for the head's target framework. Then start the app with the host's builder method, passing a factory for your
`App`:

```csharp
var builder = MauiApp.CreateBuilder();
builder.UseMauiAppImpellerMacOS(_ => new App());   // or UseMauiAppImpellerIos / ...Android / ...Linux / ...Windows / ...Web
return builder.Build();
```

`OperatingSystem.IsImpeller()` returns true once a host's `UseMauiAppImpeller...` has run, so shared code can tell it
is on the Impeller backend.

Before the next release, each platform had its own host package (`Platform.Maui.Impeller.MacOS`, `.iOS`, `.Android`,
`.Windows`, `.Web`). They're now one package, `Platform.Maui.Impeller`, with a target framework per platform, and the
old IDs are no longer published. Replace the host package references with `Platform.Maui.Impeller`. The host
namespaces didn't change; a browser app's static assets are now under `_content/Platform.Maui.Impeller/`. The
Essentials are now one implementation shared by every drawn backend: replace `Platform.Maui.Impeller.Essentials`
(earlier `.MacOS.Essentials` / `.Windows.Essentials`) with `Platform.Maui.Drawn.Essentials` and
`Platform.Maui.Impeller.Linux.Essentials` with `Platform.Maui.Drawn.Linux.Essentials`, then
`using Microsoft.Maui.Essentials.Impeller.MacOS;` (or `.Windows`, `.Linux`) with `using Microsoft.Maui.Essentials.Drawn;`
and `UseImpellerMacOSEssentials()` (or `UseImpellerWindowsEssentials()`, `UseImpellerLinuxEssentials()`) with
`UseDrawnEssentials()`.

## Compilation symbols

Apps that reference a Platform.Maui.Impeller package get two compilation symbols: `IMPELLER` for code specific to this backend, and
`DRAWN` for code shared by the drawn backends (Skia, Impeller and Microsoft.Maui.Graphics each define it):

```csharp
#if IMPELLER
    // only on the Platform.Maui.Impeller backend
#elif DRAWN
    // on another drawn backend
#endif
```

There's no SkiaSharp in an Impeller app. The backend uses no reflection and is trim and AOT friendly. It doesn't
include web views (WebView, HybridWebView), which show a placeholder.

This is a preview, so expect gaps and changes between versions. You'll find the documentation and the status of each
platform at https://github.com/shinyorg/mauiplatforms/tree/main/docs/impeller.
