# Platform.Maui.Impeller (preview)

A .NET MAUI backend drawn entirely by Flutter's Impeller renderer. Each window is one GPU surface, and Impeller draws
the whole UI into it, so you get the same pixels on every platform from MAUI's own layout and your existing pages.

| Package | What it is |
|---|---|
| `Platform.Maui.Impeller` | The platform-agnostic core: scene, input, text, drawn controls and handlers |
| `Platform.Maui.Impeller.Interop` | The generated binding of Impeller's C API |
| `Platform.Maui.Impeller.MacOS` | macOS (AppKit) host, Metal |
| `Platform.Maui.Impeller.iOS` | iOS (UIKit) host, Metal |
| `Platform.Maui.Impeller.Android` | Android host, OpenGL ES |
| `Platform.Maui.Impeller.Linux` | Linux host (GTK 4, Wayland and X11), OpenGL ES |
| `Platform.Maui.Impeller.Windows` | Windows host (Win32), OpenGL ES on ANGLE (Direct3D 11) |
| `Platform.Maui.Impeller.Web` | Browser (WebAssembly) host, WebGL2 |
| `Platform.Maui.Impeller.*.Essentials` | MAUI Essentials for the macOS, Linux, Windows and web hosts |
| `Platform.Maui.Impeller.Native.*` | Impeller itself for each platform (a dependency of the host packages) |

On Linux the host needs GTK 4. WebView and HybridWebView also need WebKitGTK 6 (`libwebkitgtk-6.0-4`), and
MediaElement, VideoText and CameraView need GStreamer 1.0 with the base and good plugins (`gstreamer1.0-libav` for
H.264/AAC). Both are optional: they're loaded on first use, and without them a web view shows a placeholder and a
player reports a failure. On Windows, WebView and HybridWebView use the WebView2 runtime (part of Windows 11; the
loader ships in the package), and media uses Media Foundation.

## Getting started

Reference the host package for your platform. Then start the app with the host's builder method, passing a factory
for your `App`:

```csharp
var builder = MauiApp.CreateBuilder();
builder.UseMauiAppImpellerMacOS(_ => new App());   // or UseMauiAppImpellerIos / ...Android / ...Linux / ...Windows / ...Web
return builder.Build();
```

`OperatingSystem.IsImpeller()` returns true once a host's `UseMauiAppImpeller...` has run, so shared code can tell it
is on the Impeller backend.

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
