# Platform.Maui.Skia (beta)

A .NET MAUI backend drawn entirely by Skia. Each window is one GPU surface, and Skia draws the whole UI into it,
so you get the same pixels on every platform from MAUI's own layout and your existing pages.

| Package | What it is |
|---|---|
| `Platform.Maui.Skia` | The platform-agnostic core: scene, input, text, drawn controls and handlers |
| `Platform.Maui.Skia.MacOS` | macOS (AppKit) host, Metal |
| `Platform.Maui.Skia.iOS` | iOS (UIKit) host, Metal |
| `Platform.Maui.Skia.Android` | Android host, OpenGL ES |
| `Platform.Maui.Skia.Web` | Browser (WebAssembly) host: WebGPU, falling back to WebGL2 and then the CPU |
| `Platform.Maui.Skia.MacOS.Essentials`, `Platform.Maui.Skia.Web.Essentials` | MAUI Essentials for those hosts |
| `Platform.Maui.Skia.Maps` | MAUI's Map control drawn by Skia (OpenStreetMap and Esri tiles) |
| `Platform.Maui.Skia.SkiaSharp` | SkiaSharp's `SKCanvasView` drawing straight into the scene |

## Getting started

Reference the host package for your platform. Then start the app with the host's builder method, passing a factory
for your `App`:

```csharp
var builder = MauiApp.CreateBuilder();
builder.UseMauiAppSkiaMacOS(_ => new App());   // or UseMauiAppSkiaIos / UseMauiAppSkiaAndroid / UseMauiAppSkiaWeb
return builder.Build();
```

`OperatingSystem.IsSkia()` returns true once a host's `UseMauiAppSkia...` has run, so shared code can tell it is
on the Skia backend (with `OperatingSystem.IsBrowser()` and the rest saying which host).

The backend uses no reflection and is trim and AOT friendly. Handlers and services are registered with factories, so
there are no type-activated registrations.

This is a beta release, so expect gaps and changes between versions. You'll find the full documentation, the sample
gallery and the status of each feature at https://github.com/shinyorg/mauiplatforms/tree/main/docs/skia.
