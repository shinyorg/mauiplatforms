# Linux host (GTK 4)

`src/Platform.Maui.Skia.Linux` is the Linux host for Platform.Maui.Skia: each MAUI window is one GTK 4 window whose
content is a `GtkGLArea`, and Skia draws the whole scene into it with **Ganesh GL** (`GRContext.CreateGl` on the
context GTK made current). It is a plain `net11.0` library (there is no Linux target framework); GTK is reached through
[GirCore](https://github.com/gircore/gir.core)'s bindings (`GirCore.Gtk-4.0` 0.8.1), and the app ships
`SkiaSharp.NativeAssets.Linux` and `HarfBuzzSharp.NativeAssets.Linux`.

| Project | What it is |
|---|---|
| `src/Platform.Maui.Skia.Linux` | The host: `LinuxSkiaApplication`, `LinuxSkiaWindowHost`, `UseMauiAppSkiaLinux(...)` |
| `src/Platform.Maui.Drawn.Linux.Essentials` | MAUI Essentials for it (and for the other drawn backends' Linux hosts): `UseDrawnEssentials()`, adapted from dotnet/maui-labs' Linux GTK 4 Essentials |
| `samples/SampleSkia/SampleSkia` (`net11.0`) | The gallery on Linux: the sample's plain `net11.0` target is the Linux host |

Why GTK 4 and not SDL3: GTK gives the desktop integration a drawn UI can't make itself (the input method framework
through `GtkIMContext`, the clipboard, cursors, HiDPI and fractional scaling, client-side decorations on Wayland, the
GLib main loop that D-Bus based Essentials want, portals and file dialogs), on X11 and Wayland alike, with one window
per MAUI window. Nothing blocked it.

## Setup

```csharp
public class App : LinuxSkiaApplication
{
    protected override MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiAppSkiaLinux(_ => new MyApp())   // instead of UseMauiApp<MyApp>()
            .UseDrawnEssentials();
        return builder.Build();
    }
}

public static class Program
{
    public static void Main(string[] args) => LinuxSkiaApplication.Run<App>(args);
}
```

The project is a plain `net11.0` `Exe` that references `Platform.Maui.Skia.Linux` (and `Platform.Maui.Drawn.Linux.Essentials`). Its
`ApplicationTitle`, `ApplicationId`, `ApplicationDisplayVersion` and `ApplicationVersion` go into the runtime config
(the package's build targets), where `IAppInfo` and the GTK application id read them. `MauiImage`, `MauiFont` and
`MauiAsset` items are copied next to the executable, where the backend and `FileSystem.OpenAppPackageFileAsync` find
them. A project reference must import `buildTransitive/Platform.Maui.Skia.Linux.targets` itself (the sample does).

The machine needs GTK 4.14+ (the Linux Essentials need it) and an OpenGL (ES) driver; Mesa's llvmpipe works when there is no GPU. On Ubuntu 24.04:
`libgtk-4-1 libgl1-mesa-dri libegl1`.

## Running the sample

```bash
dotnet build samples/SampleSkia/SampleSkia -f net11.0   # builds on any OS (it's net11.0)
dotnet publish samples/SampleSkia/SampleSkia -f net11.0 -c Debug -r linux-x64 --self-contained -o out   # or linux-arm64
./out/SampleSkia
```

The sample is one project with a target framework per host, and a build restores all of them: the browser's needs the
`wasm-tools` workload. Without it, add `-p:DrawnTargetFrameworks=net11.0` to the build (a publish with `-r linux-*`
restores the Linux host alone).

Environment variables on the sample (as on the macOS head): `SKIA_SNAPSHOT=/path.png` (the first window drawn on the
CPU with `SkiaRoot.Snapshot`, 1.5 s in), `SKIA_PAGE="Page title"`, `SKIA_TOUR=/folder` (every gallery page to a PNG,
then quit) and `SKIA_QUIT_AFTER=seconds`. On the host: `SKIA_LINUX_RENDERER=software` draws on the CPU into a
`GtkPicture` instead of GL. The log says which renderer draws:
`[maui-skia] Drawing with Ganesh GL: OpenGL ES 3.2 Mesa ... (llvmpipe ..., EGL)`.

### In a container (how it was verified)

From a Mac (arm64), with Docker:

```dockerfile
FROM ubuntu:24.04
RUN apt-get update && apt-get install -y --no-install-recommends \
    libgtk-4-1 libgl1-mesa-dri libegl1 libgles2 libgl1 xvfb xauth xdotool imagemagick \
    fontconfig fonts-dejavu-core fonts-noto-core fonts-noto-color-emoji libicu74 ca-certificates dbus-x11 at-spi2-core \
    libwebkitgtk-6.0-4 glib-networking \
    gstreamer1.0-plugins-base gstreamer1.0-plugins-good gstreamer1.0-libav gstreamer1.0-tools
```

The last two lines are only for the WebView, HybridWebView, MediaElement and CameraView pages. Run those with
`WEBKIT_DISABLE_SANDBOX_THIS_IS_DANGEROUS=1` (WebKit's bubblewrap sandbox can't start inside an unprivileged
container) and `MAUI_LINUX_TEST_CAMERA=1` (adds a GStreamer `videotestsrc` "Test pattern" camera, since a container
has no webcam).

```bash
dotnet publish samples/SampleSkia/SampleSkia -f net11.0 -c Debug -r linux-arm64 --self-contained -o publish
docker run --rm -v $PWD/publish:/app -v $PWD/out:/out <image> bash -c '
  Xvfb :99 -screen 0 1280x860x24 & sleep 1.5
  cd /app && DISPLAY=:99 GDK_BACKEND=x11 SKIA_SNAPSHOT=/out/snapshot.png SKIA_QUIT_AFTER=14 \
    dbus-run-session -- ./SampleSkia & sleep 9; DISPLAY=:99 import -window root /out/screen.png; wait'
```

`screen.png` is the X server's screen (what GTK and GL put on it), `snapshot.png` the CPU snapshot. xdotool drove
typing (the filter box), Ctrl+A/C/V through the GDK clipboard, clicks, wheel scrolling, the dark theme switch and
Application.OpenWindow (a second GTK window) in that container; Mesa llvmpipe gave an OpenGL ES 3.2 context over EGL.
`SKIA_TOUR` opened all 156 gallery pages (MAUI, Shiny Controls, Shiny Shell tabs) with no backend error logged.
The same container ran the WebView page (an app package page with its stylesheet and photo, and HTML content), the
HybridWebView page (Greet from JavaScript, the slider calling `setLevel` from .NET, typing into the page), the
MediaElement page (a network MP4 playing with the drawn transport bar over it), and the CameraView page (the test
pattern previewed, a photo taken, a WebM clip recorded and played back). Scrolling the drawn page clips the web views at
the page's edge.

## Status

Works:

- One GTK 4 window per MAUI window (`Application.OpenWindow` / `CloseWindow`, close button, activation from GTK's
  `is-active`, the app quits after the last window), Window.Width/Height resize it, title, fullscreen
  (`ISkiaFullScreenWindowHost`: `gtk_window_fullscreen`).
- Drawing: Ganesh GL into the `GtkGLArea`'s framebuffer (EGL or GLX, functions resolved for whichever context is
  current), on demand: the scene's frame requests become `gtk_gl_area_queue_render`; a request made while a frame
  draws (an animation) is re-queued from the next frame-clock tick, because GTK drops renders queued inside its render
  signal. If GL is unavailable the window falls back to CPU frames in a `GtkPicture` (or `SKIA_LINUX_RENDERER=software`).
  Both paths repaint only the scene's damage into a retained frame and show it whole (see
  [rendering.md](rendering.md)).
- HiDPI: the surface's (fractional) scale, else GTK's scale factor; `scale-factor` changes relayout.
- Input: mouse buttons, drags with capture (`GtkGestureDrag`, so a press keeps reporting after it moves), hover and
  leave, wheel and smooth touchpad scrolling (`GtkEventControllerScroll`), pen; keys with DOM key names
  and modifiers (Ctrl is the command modifier on Linux), Tab focus, the menu bar's accelerators.
- Multi-touch: every touch sequence is its own pointer (a `GtkEventControllerLegacy` in the capture phase reads the raw
  touch events), so two fingers make a pinch in the scene's recognizers as on the touch platforms. A touchpad pinch
  (`GDK_TOUCHPAD_PINCH`) becomes the Ctrl+wheel steps the recognizers already take for a desktop zoom gesture.
- WebView and HybridWebView (`ISkiaNativeViews`): WebKitGTK 6 web views over the drawn canvas, placed and clipped as
  macOS places WKWebViews. They sit in a pass-through layer on the window's GtkOverlay: each web view is in its own
  clip box that is allocated at the view's bounds and hides overflow, and presses between web views reach the canvas.
  WebView covers `UrlWebViewSource` (app package paths load from next to the executable), `HtmlWebViewSource` with a
  base URL, `Navigated`, back/forward/reload, `EvaluateJavaScriptAsync` and snapshots. HybridWebView covers the page at
  `HybridRoot/DefaultFile` with .NET MAUI's `window.HybridWebView` bridge (a `WebKitUserContentManager` script message
  handler), raw messages both ways, `InvokeJavaScriptAsync` and `InvokeDotNet`. While a web view has the keyboard, the
  scene doesn't hear the keys. `MAUI_LINUX_WEBVIEW_DEVTOOLS=1` turns on WebKit's inspector.
- MediaElement and VideoText (`ISkiaMediaPlatform`): a GStreamer `playbin` whose video sink is an RGBA `appsink`. Each
  frame becomes an image drawn in the scene, so the transport bar draws over the picture. It covers play/pause/seek,
  speed, volume and mute, looping, buffering and size events, and the screen kept awake (`gtk_application_inhibit`).
- CameraView: GStreamer's device monitor ("Video/Source": V4L2, or PipeWire where the portal hands it out) feeds an
  RGBA `appsink` preview. It covers photos (JPEG), WebM recording (VP8, plus Opus when audio is asked for, via
  `vp8enc`/`webmmux`) and frame analyzers on the luminance plane (Shiny's BarcodeAnalyzer).
- The web views and media need optional system libraries: `libwebkitgtk-6.0-4` (WebKitGTK 6) and GStreamer 1.0 with
  the base and good plugins (`gstreamer1.0-libav` for H.264/AAC). Both are loaded on first use, so an app runs
  without them. A WebView then shows the drawn placeholder (and logs a warning once), and a MediaElement reports a
  failure.
- Text input: keys go to the scene first (shortcuts), then to a `GtkIMMulticontext` when a text field is focused:
  committed text, preedit (composition) with its cursor, the caret rectangle for the candidate window, the surrounding
  text. Printable keys the input method doesn't take are typed directly.
- Clipboard (`GdkClipboard`), cursors (CSS cursor names), the desktop font (`gtk-font-name`) as the default family,
  light/dark from `gtk-application-prefer-dark-theme` / the theme name / `GTK_THEME`, followed live.
- Dispatcher on the GLib main loop (`g_idle_add` / `g_timeout_add`) and a synchronization context for `await`, both at
  `G_PRIORITY_DEFAULT` (GirCore's own context posts at `G_PRIORITY_DEFAULT_IDLE`, which GTK's redraw starves while frames
  take longer than the refresh interval),
  MAUI's animation ticker on a window's GDK frame clock (`gtk_widget_add_tick_callback`), a GLib timeout before a
  window is mapped.
- Accessibility (Orca, AT-SPI): the scene's semantics tree as invisible GTK proxy widgets over the surface (roles,
  names, states, values, text, actions, focus events), through GTK's own AT-SPI backend; see
  [accessibility-linux.md](accessibility-linux.md). The key and focus controllers sit on a GtkOverlay above the
  surface for it.
- Menu bar: the page's MenuBarItems are drawn by the backend along the top of the window with their accelerators (as
  on the web): GTK 4 has no global menu bar, and a `GtkPopoverMenuBar` would sit outside the drawn scene.
- Essentials (`Platform.Maui.Drawn.Linux.Essentials`, `UseDrawnEssentials`): AppInfo (host), DeviceInfo, DeviceDisplay, Preferences (JSON under
  `$XDG_CONFIG_HOME/<app id>/`), SecureStorage (Secret Service via `secret-tool`), FileSystem (XDG folders, package
  files next to the executable), Clipboard, Connectivity (`/sys/class/net`), Launcher/Browser/Map/Email/SMS/phone
  (`xdg-open`), Share, FilePicker and MediaPicker (`GtkFileDialog`, GStreamer capture), Geolocation (GeoClue's where-am-i),
  Battery (`/sys/class/power_supply`), TextToSpeech (`spd-say` / `espeak-ng`), Screenshot (GSK), SemanticScreenReader, VersionTracking,
  WebAuthenticator (the default browser and a loopback redirect; a custom-scheme callback such as `myapp://callback`
  becomes `http://127.0.0.1:<port>/callback`, and a result in the fragment is sent back by a small page), sensors (iio-sensor-proxy where present). Adapted from dotnet/maui-labs without
  reflection (its JSON preferences are written with `Utf8JsonWriter`; System.Text.Json's source generator emits
  reflection the build bans).

Not yet:

- **GPU video frames**: video and camera frames are CPU RGBA images uploaded each frame. GL texture sharing (a
  `glsinkbin` on GTK's context, or dmabuf import) would save the copy for large videos.
- **Picture-in-picture**: GTK has no system PiP window, so the transport bar's PiP button doesn't appear on Linux.
- **Camera controls**: zoom, torch and focus aren't mapped. V4L2 controls exist but differ by device.
- **Now playing**: there's no MPRIS bridge for the desktop's media keys and now-playing panel.
- **Window position**: GTK 4 can't place windows (Wayland has no global coordinates), so Window.X/Y are ignored and
  reported as 0,0; MinimumWidth/Height aren't mapped (the window's minimum is 320x240).
- **Graphite on Vulkan** instead of Ganesh GL; dirty-region repaint (core work).
- Not tried on a real Wayland compositor or a real GPU yet (verified on X11/Xvfb with llvmpipe); IME tested only with
  GTK's simple input method (no IBus/Fcitx in the container). Multi-touch, touchpad pinch, a real webcam and audio
  output weren't checked either, since Xvfb has no touch devices and the container has no camera or sound card.
- The input method's `delete-surrounding` signal isn't honoured (the core has no API for it).
