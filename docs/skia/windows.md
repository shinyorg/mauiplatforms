# Windows host (Win32)

`Platform.Maui.Skia`'s `net11.0-windows` build (`src/Platform.Maui.Skia/Platforms/Windows`) hosts the Skia-drawn
backend in plain Win32 windows: no WinUI, no Windows App SDK, no XAML. Each MAUI window is one top-level HWND whose
client area is a single GPU surface Skia draws the whole UI into. `Platform.Maui.Drawn.Essentials`
(`src/Platform.Maui.Drawn.Essentials/Platforms/Windows`, shared by every drawn backend) adds the MAUI Essentials, and
`samples/SampleSkia/SampleSkia`'s `net11.0-windows` target is the gallery on Windows.

> **Status: built, never run.** Everything here was written and cross-compiled on a Mac (`EnableWindowsTargeting`).
> Nothing has run on Windows yet. The platform-neutral parts (key and scan-code mapping, DPI and wheel arithmetic, menu
> labels) are unit-tested (`tests/Platform.Maui.Skia.Windows.Tests`, 88 tests, run on any OS); the Win32, DXGI/D3D12,
> WGL and IMM32 code is unverified. Run the [smoke test](#smoke-test) before relying on it.

## Setup

```xml
<PropertyGroup>
    <TargetFramework>net11.0-windows</TargetFramework>   <!-- no OS version: see below -->
    <OutputType>WinExe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
</PropertyGroup>
<ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="..." />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="..." />
</ItemGroup>
```

```csharp
public class MyApp : WindowsSkiaApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaWindows(_ => new App())
        .UseDrawnEssentials()
        .Build();
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => WindowsSkiaApplication.Run<MyApp>(args);
}
```

- **`net11.0-windows` with no OS version** is what makes this work without the Windows App SDK: MAUI's packages ship
  WinUI builds for `net11.0-windows10.0.19041` and up, which a `windows7.0` project can't use, so NuGet picks their
  portable `net11.0` assemblies, exactly what a drawn backend needs (and the Shiny packages resolve the same way). No
  `UseMaui`, so none of the WinUI build steps run.
- `ApplicationTitle`, `ApplicationId`, `ApplicationDisplayVersion` and `ApplicationVersion` reach `IAppInfo` through
  runtimeconfig.json (the package's buildTransitive targets), not assembly attributes.
- `MauiImage`, `MauiFont` and `MauiAsset` items are copied next to the executable, where the host loads fonts and images
  by name and `FileSystem.OpenAppPackageFileAsync` finds raw assets. (The gallery head lists its files as `Content`.)
- `EnableWindowsTargeting=true` is set in the backend projects, so their `net11.0-windows` builds build (and pack) on
  macOS and Linux too.

Running the gallery on Windows:

```powershell
dotnet run --project samples/SampleSkia/SampleSkia -f net11.0-windows
# Debug builds are console apps, so the backend's log shows: "[maui-skia] Drawing with Direct3D12."
$env:SKIA_SNAPSHOT="C:\temp\shot.png"     # the first window as Skia drew it, to a PNG
$env:SKIA_PAGE="Entry"                    # opens a gallery page at launch
$env:SKIA_TOUR="C:\temp\tour"             # every page to a PNG, then quits
$env:MAUI_SKIA_RENDERER="gl"              # d3d12 (default), gl or raster
$env:MAUI_SKIA_D3D12_DEBUG="1"            # the D3D12 debug layer (needs the Graphics Tools optional feature)
```

## How it is built

| File | What it does |
|---|---|
| `WindowsSkiaApplication.cs` | `WindowsSkiaApplication` (`Run<TApp>`, the message loop), `WindowsPlatform` (per-monitor-v2 DPI awareness, `EnableMouseInPointer`, the window classes, a message-only window for posted work), the dispatcher, dispatcher timers, a `SynchronizationContext` (await continuations come back to the UI thread), the frame ticker, `IAppInfo`, the light/dark theme from the registry |
| `WindowsSkiaWindowHost.cs` | One window: `ISkiaWindowHost`, `ISkiaPositionedWindowHost`, `ISkiaNativeMenuBar`, `ISkiaFullScreenWindowHost`, and the window procedure (paint, size, DPI, activation, pointer, wheel, keyboard, cursor, close) |
| `WindowsTextInput.cs` | The IME through IMM32 |
| `WindowsMenuBar.cs` | MenuBarItems as an HMENU |
| `WindowsClipboard.cs` | CF_UNICODETEXT |
| `Rendering/` | `D3D12Renderer` (+ the shared `D3D12Device`), `WglRenderer`, `RasterRenderer`, and the fallback order |
| `Input/` | Platform-neutral, unit-tested: `WindowsKeys` (virtual key and scan code to KeyboardEvent `key`/`code`, UTF-16 surrogate assembly for WM_CHAR), `WindowsUnits` (DPI and wheel math), `WindowsMenuText` (menu labels) |
| `Interop/` | Source-generated `[LibraryImport]` P/Invoke (user32, kernel32, gdi32, imm32, dwmapi, shell32, opengl32), and DXGI/D3D12 COM calls as raw vtable calls through unmanaged function pointers |

Zero reflection, as everywhere in the backend (NoReflection.props is imported): no `DllImport` marshalling stubs, no
runtime COM interop (`[ComImport]`, built-in COM), the window procedure is an `[UnmanagedCallersOnly]` function pointer,
services are registered with factories. Trim and AOT safe. COM that Windows calls *into* (the UI Automation providers)
uses the .NET COM source generator (`[GeneratedComInterface]` / `[GeneratedComClass]` with a `StrategyBasedComWrappers`),
which is generated code, not reflection; calls *out* to COM stay raw vtable calls.

### Rendering: Direct3D 12 first

The order is **Direct3D 12 → OpenGL (WGL) → CPU**, decided per window at creation; a GPU renderer that fails later
(device removed) hands the window to the CPU renderer.

- **Direct3D 12**: SkiaSharp 4.159 exposes Ganesh's D3D backend (`GRContext.CreateDirect3D`, `GRD3DBackendContext`,
  `GRD3DTextureResourceInfo`) and the Win32 native library is built with it (`gr_direct_context_make_direct3d`), so this
  is the native path: no extra DLLs, the API Windows' own compositor is built on, and the best-supported GPU API on
  current Windows drivers (including ARM64 PCs, whose OpenGL is a translation layer). One device, queue and Skia context
  are shared by all windows; each window has a two-buffer flip-discard swap chain. Each frame wraps the current back
  buffer (in PRESENT state), lets Skia draw and submit, then runs a pre-recorded barrier (RENDER_TARGET → PRESENT) and
  presents with vsync; a fence per buffer keeps the CPU from reusing one the GPU still draws into. That final barrier is
  ours because SkiaSharp has no flush with Skia's "present" surface access; Skia leaves a render target it can't sample
  in RENDER_TARGET after its last draw. The COM calls are vtable slots counted from the SDK headers (commented in
  `Interop/D3D12.cs`).
- **ANGLE was not chosen**: SkiaSharp.NativeAssets.Win32 doesn't ship libEGL/libGLESv2, so ANGLE would mean bundling
  another native dependency to reach D3D11 through a GL translation layer, when Skia can drive D3D12 directly.
- **OpenGL (WGL)** is the second choice: simple, robust, available on most desktop drivers. A double-buffered pixel
  format on the window's own DC (CS_OWNDC), a GL context per window, Skia's native GL interface, vsync through
  `WGL_EXT_swap_control`.
- **CPU raster** always works: Skia draws into a top-down 32-bit DIB that `SetDIBitsToDevice` copies to the paint DC,
  paced to the display with `DwmFlush`.

Frames are drawn on demand: `RequestFrame` invalidates the window and the frame is drawn in `WM_PAINT` (which Windows
coalesces), presented with vsync. Each renderer repaints only the scene's damage into a retained frame
(`SkiaRetainedSurface`: a GPU texture on Direct3D 12 and OpenGL, the DIB itself on the CPU), then copies the whole frame
to the screen, since flip-discard and double-buffered back buffers start undefined (see [rendering.md](rendering.md)).
Not yet run on Windows.

### Input

- **Pointer**: `EnableMouseInPointer` makes mouse, touch and pen all arrive as `WM_POINTER*`; `GetPointerInfo` gives the
  device, position and which button changed (primary/secondary/middle; the pen tip is primary and the barrel button
  secondary). Touch pointers keep their own ids, so multi-touch gestures (pinch) work. The mouse is captured while a
  button is held. Hover ends on `WM_POINTERLEAVE` or `WM_MOUSELEAVE`. If mouse-in-pointer is unavailable the classic
  mouse messages are handled instead.
- **Wheel**: `WM_MOUSEWHEEL` / `WM_MOUSEHWHEEL` (and the `WM_POINTER` forms) honour the system's lines-per-notch
  setting; a notch scrolls 100 units, as browsers on Windows do. Ctrl+wheel zooms (pinch), as on the other hosts.
- **Keyboard**: `WM_KEYDOWN`/`WM_SYSKEYDOWN` become the scene's web-style key names (`ToUnicodeEx` with Ctrl/Alt
  released names character keys, so Ctrl+A is "a"; AltGr keeps its character) plus the physical `code` from the scan
  code. Typed text comes from `WM_CHAR` (surrogate pairs assembled), skipped when the scene handled the key down.
  Unhandled system keys go on to Windows, so Alt+F4, Alt+Space and menu mnemonics work; a lone Alt tap without a menu
  bar doesn't enter system-menu mode.
- **Text input: IMM32**, not TSF, for this pass. The composition string is drawn inline by the focused field
  (`OnCompositionChanged`, with the IME's cursor position); the system composition window is suppressed and the candidate
  list is placed under the caret (`ImmSetCompositionWindow`/`ImmSetCandidateWindow` from `UpdateTextInput`'s caret
  rectangle). The IME is detached from the window when no text field, or a password field, has focus. Windows' TSF IMEs
  serve IMM32 apps through their compatibility layer.

### Windows, menus, theme

- **Multiple windows**: every MAUI window is its own HWND; activation, closing (the app quits after the last) and
  `Window.X/Y/Width/Height` (in units at the window's scale) work through the core's window hooks.
- **DPI**: per-monitor v2. `WM_DPICHANGED` takes Windows' suggested rectangle and re-lays out at the new scale; the
  window honours Window.MinimumWidth/Height and MaximumWidth/Height (320 × 240 units minimum by default).
- **Menu bar**: the page's MenuBarItems become the window's native menu bar (HMENU), with sub-menus, separators,
  disabled items and each item's first accelerator shown right-aligned ("Save\tCtrl+S"). Accelerators are matched
  against key presses the scene didn't handle, with the drawn menus' rules (`SkiaMenus.FindAccelerator`), rather than a
  Win32 accelerator table. Adding or removing the bar resizes the window so the content keeps its size.
- **Fullscreen** (MediaElement's fullscreen, `ISkiaFullScreenWindowHost`): borderless over the window's monitor, menu
  bar hidden; restored to the previous placement.
- **Theme**: light/dark from `AppsUseLightTheme`, updated on `WM_SETTINGCHANGE` ("ImmersiveColorSet"); the title bar
  follows the app's effective theme (`DWMWA_USE_IMMERSIVE_DARK_MODE`).
- **Cursors**: the scene's cursors as system cursors (`WM_SETCURSOR`).
- **Fonts**: Segoe UI Variable Text (Windows 11) or Segoe UI for text that sets no family.

### Web views and media

The Win32 code for these lives in `src/Shared/Windows` and is compiled into both drawn Windows hosts (Skia and
Impeller) as internal types; each host wraps it in its own native-view and media contracts (`WindowsWebViews.cs`,
`Media/WindowsMedia.cs`). COM calls into Windows' objects are raw vtable calls (slots and IIDs in
`Portable/WebView2Abi.cs` and `Portable/MediaFoundationAbi.cs`), the host's callbacks are source-generated COM classes:
no COM interop wrappers, no WinRT projections, no reflection.

- **WebView and HybridWebView** (`ISkiaNativeViews`): WebView2 in a clipping child window of the host's HWND, placed
  each frame where its node is and clipped to its scroll views (`WindowsWebView2`). The loader, `WebView2Loader.dll`,
  ships in the package as a runtime asset (from the WebView2 SDK, none of its managed assemblies); the WebView2 runtime
  itself is part of Windows 11 (Windows 10 needs the Evergreen runtime). Without either, the views draw their
  placeholder and the log says why (`[maui-webview2]`). User data goes to `%LOCALAPPDATA%\<exe name>\WebView2`. App
  package files (a `WebView` source like `web/index.html`, and HTML strings' relative resources) are served from
  `https://appfiles.maui.example/` (the folder next to the executable); HybridWebView pages from
  `https://0.0.0.1/`, as .NET MAUI's own Windows HybridWebView serves them, with the same window.HybridWebView bridge as
  the other hosts over `window.chrome.webview.postMessage`. `InvokeJavaScriptAsync` gets its (awaited) answer back as a
  web message, since `ExecuteScript` doesn't wait for promises. Screenshots of the view use `CapturePreview`. A press on
  the canvas takes keyboard focus back from a web view.
- **MediaElement and VideoText** (`ISkiaMediaPlatform`): Media Foundation's media engine (`IMFMediaEngine`, the engine
  behind HTML video in Windows) in frame-server mode on a Direct3D 11 device of its own: decoding is on the GPU, a
  frame thread copies each new frame (`OnVideoStreamTick` → `TransferVideoFrame` into a BGRA target → staging copy)
  to the CPU, and `SkiaVideoView` draws it as an image inside the scene, so drawn content sits on top. Audio plays
  through the engine. Volume, mute, rate, loop, seek, buffering progress, errors and KeepScreenOn
  (`SetThreadExecutionState`) work; the system media transport controls and picture-in-picture need WinRT and aren't
  offered. Sources: http(s) URLs, files, app package files (next to the executable) and bytes (a temporary file).
- **CameraView** (`ISkiaCamera`): webcams through a Media Foundation source reader with video processing on, so
  frames arrive as RGB32 whatever the camera delivers; the preview is mirrored (as desktop cameras are shown), frame
  analyzers get a luminance plane (Shiny's `BarcodeAnalyzer` works unchanged), stills are JPEG and recordings are H.264
  MP4 through a sink writer (video only for now). Windows has no consent prompt for desktop apps: when
  Settings > Privacy & security > Camera turns them off, opening the camera fails and says so.

### Essentials

`UseDrawnEssentials()` registers: AppInfo (from the host), DeviceInfo (maker and model from SMBIOS via the
registry, `DevicePlatform.WinUI`, desktop idiom), DeviceDisplay (primary monitor, refresh rate, KeepScreenOn through
`SetThreadExecutionState`), Battery (`GetSystemPowerStatus`, polled while observed), Preferences (a JSON file per
preference set in `%LOCALAPPDATA%\{ApplicationId}`), SecureStorage (DPAPI, current user), FileSystem (app data and cache
under `%LOCALAPPDATA%\{ApplicationId}`, package files next to the executable), Clipboard, Connectivity
(`System.Net.NetworkInformation`, changes on the UI thread), Launcher and Browser (`ShellExecute`), Map (`bingmaps:`),
Email (`mailto:`), PhoneDialer (`tel:`), Sms (`sms:`), VersionTracking, and unsupported Vibration/HapticFeedback.

It also registers the following (the Impeller and Maui.Graphics Windows hosts use the same package):

- **Screenshot** (registered by the Skia host, since the backend draws it): the app's window drawn off screen by the backend's own snapshot (`SkiaRoot.Snapshot`), so the pixels
  are the app's whatever overlaps it; `VisualElement.CaptureAsync` cuts the snapshot to the view (`IViewScreenshot`).
  PNG and JPEG.
- **Sensors**: Accelerometer (with MAUI's shake detection), Gyroscope, Magnetometer, Compass, Barometer and
  OrientationSensor on `Windows.Devices.Sensors` through raw Windows Runtime ABI calls (the TFM has no WinRT
  projection). Readings are polled with `GetCurrentReading` at the report interval. Where the PC lacks a sensor,
  `IsSupported` is false and `Start`/`Stop` throw `FeatureNotSupportedException`, as in MAUI.
- **FilePicker** and **MediaPicker** (pick only) through the Open dialog (`GetOpenFileName`). There's no camera capture
  (`IsCaptureSupported` false, capture throws `FeatureNotSupportedException`). Photos aren't resized or recompressed.
  The results open with `File.OpenRead(result.FullPath)`, because MAUI's portable `FileResult.OpenReadAsync` throws on
  plain net11.0 and a host can't replace it.
- **Geolocation** (`Windows.Devices.Geolocation.Geolocator`, which honors the desktop-apps location setting; listening
  polls), **Permissions** (granted, except location, which follows that setting), **TextToSpeech** (SAPI 5, the
  registered voices), **Share** (text and links through the Windows share sheet; files throw
  `FeatureNotSupportedException`) and **WebAuthenticator** (default browser plus a loopback redirect: a
  custom-scheme callback such as `myapp://callback` becomes `http://127.0.0.1:<port>/callback`, so the mobile heads'
  callback works unchanged, and a result in the fragment is sent back by a small page).
- These answer "unsupported" the way MAUI does: Flashlight, Contacts, Geocoding (no map service key), AppActions (no
  jump list yet), Passkeys and AppleSignInAuthenticator.

`SKIA_ESSENTIALS=C:\path\report.txt` (`IMPELLER_ESSENTIALS`, `MG_ESSENTIALS`) makes the sample head call every facade
that doesn't need user input, write one line per call (plus the screenshot as a PNG) and quit.

## Smoke test

On a Windows 10 (1703+) or 11 machine with the .NET 11 SDK, run the gallery head in Debug (a console shows the log) and
check:

1. **Startup and renderer**: the window opens at about 1024 × 720 units at the system's default position, titled
   "MAUI Skia", with the executable's icon; the console says `[maui-skia] Drawing with Direct3D12.`; no `[maui-skia] ... failed` lines. Repeat with
   `MAUI_SKIA_RENDERER=gl` and `=raster`: each draws the same gallery. Try `MAUI_SKIA_D3D12_DEBUG=1` (Graphics Tools
   installed) and watch the debugger output for D3D12 validation errors, especially about resource states at Present.
2. **Resize**: drag the window edges and maximize/restore: content re-lays out, no stretching that persists, no black
   frames or flicker, no `ResizeBuffers failed` in the log. Minimize and restore.
3. **DPI**: at 100%, 150% and 200% display scale the UI is crisp and the same physical size; drag the window between
   monitors with different scales: it re-scales once it crosses (WM_DPICHANGED) and stays sharp.
4. **Mouse**: hover highlights and clears when the pointer leaves the window; click buttons, right-click for context
   menus, middle-click; drag a slider and keep dragging outside the window; double-click selects a word in an Entry.
5. **Wheel**: vertical wheel scrolls lists (about three lines per notch), a tilt wheel scrolls horizontally, precision
   touchpad two-finger scrolling is smooth, Ctrl+wheel pinch-zooms where supported.
6. **Touch and pen** (on a touch screen / pen): tap, scroll with momentum, pinch, swipe a SwipeView, open the flyout by
   edge swipe; pen tip taps and drags, pen hover shows hover states.
7. **Keyboard**: type in Entry and Editor (letters, digits, shifted symbols, AltGr characters on a non-US layout, dead
   keys such as ´ + e = é); arrows, Home/End, Shift-selection, Ctrl+arrows word moves, Backspace/Delete, Tab focus
   moves, Enter in an Editor; Ctrl+C/X/V/A/Z work and paste to and from Notepad (clipboard); emoji from Win+. .
   Alt+F4 closes the window; tapping Alt alone does not freeze the next key.
8. **IME**: with Japanese (Microsoft IME) or Chinese (Pinyin) input, the composition is drawn inline in the field, the
   candidate list appears just below the caret and follows it, Enter commits once (no doubled text), Escape cancels;
   switching focus to a password Entry disables the IME.
9. **Menu bar**: the gallery's Menus page (MenuBarItems) shows a native menu bar; items, sub-menus, separators and
   disabled items look right, "Save\tCtrl+S"-style shortcuts are shown and the shortcuts trigger the items; F10 / Alt+letter opens the menus.
10. **Windows**: open a second window (the gallery's Windows page): both draw and take input independently; close
    one, the other stays; closing the last quits the process. Window.X/Y/Width/Height move and size the window.
11. **Theme**: switch Windows between light and dark mode while running: the app and the title bar follow.
12. **Fullscreen**: MediaElement's fullscreen button covers the monitor without borders and returns to the old placement.
13. **Essentials pages**: Preferences persist across restarts (`%LOCALAPPDATA%\org.shiny.skia.sample\preferences.json`),
    SecureStorage round-trips, DeviceInfo shows the PC's maker/model, Connectivity reports Internet and changes when the
    network drops, Launcher/Browser open the default browser, Email opens the mail app.
14. **Snapshot hooks**: `SKIA_SNAPSHOT` writes a PNG; `SKIA_TOUR` walks every page and exits 0.
15. **Publish**: `dotnet publish -c Release -r win-x64 -p:PublishAot=true` produces a working native executable
    (trim/AOT warnings should be none from the host).

## Smoke test: web views and media

Written and cross-built on a Mac; the ABI (every WebView2 slot and IID, counted from `WebView2.idl` in the SDK
package) and the bridge are unit-tested (`Win32MediaWebTests`), the Media Foundation slots and GUIDs are counted from
the Windows SDK headers by hand. On Windows, with the gallery head in Debug:

1. **Loader and runtime**: `bin\...\runtimes\win-x64\native\WebView2Loader.dll` exists (and in a `-r win-x64` publish,
   `WebView2Loader.dll` next to the exe); the log has no `[maui-webview2]` lines. Rename the loader: the WebView page
   shows its placeholder and the log says why.
2. **WebView page**: the page loads inside its frame, not over the rest of the window; scroll the page: the web view
   moves with its node and is clipped by the scroll view (no part of it over the header); open a modal or a flyout
   over it: it hides; Back/Forward/Reload work; the app package page (`webview/index.html`) loads with its CSS and
   images from `https://appfiles.maui.example/`; the HTML-string sample's relative image loads; `EvaluateJavaScriptAsync`
   returns strings and numbers as MAUI does. Check with each renderer (`MAUI_SKIA_RENDERER=gl`, `=raster`): the web
   view must draw over the canvas, not under it (the D3D12 flip-model swap chain and the child window).
3. **Focus**: click into the web page and type; click a drawn Entry: typing goes to the Entry.
4. **DPI**: at 150% the web view's bounds match its node exactly (no gap, no overlap), and after dragging the window
   to a monitor with another scale.
5. **HybridWebView page**: the page loads from `https://0.0.0.1/`; SendRawMessage both ways; InvokeDotNet (JS → C#,
   including an exception surfacing as a JS error); InvokeJavaScriptAsync (C# → JS, a promise-returning function's
   awaited result); EvaluateJavaScriptAsync.
6. **Window snapshot**: `SKIA_SNAPSHOT` on the WebView page draws the web content in (CapturePreview).
7. **MediaElement**: an MP4 over https, an app package video and a local file each play with sound; the picture is
   inside the scene (drawn controls over it), the right way up and the right colors (BGRA); pause, seek (the frame at the
   new position shows while paused), loop, volume, mute, rate 2×, buffering progress on a slow network; an unsupported
   file reports an error; the display stays on with KeepScreenOn while playing. Watch the CPU and the log for
   `TransferVideoFrame`/`Map` failures with 1080p and 4K sources.
8. **VideoText**: renders over the video.
9. **CameraView**: the webcam previews mirrored; Capture photo gives an upright, unmirrored JPEG; Record makes an MP4
   that plays; the barcode sample reads a QR code; unplugging the camera raises Failed; turning camera access off in
   Settings makes opening fail with that message.
10. **Media on Impeller**: the same checks on the Impeller head (`samples/SampleImpeller/SampleImpeller`, `-f net11.0-windows`).

## Accessibility: UI Automation

`Accessibility/WindowsAccessibility.cs` answers `WM_GETOBJECT` for `UiaRootObjectId` with a fragment root
(`UiaRoot`, its host provider from the HWND) whose fragments are one `UiaElement` per item of the scene's semantics
tree, nested as the tree is (`ParentId`): lists hold their items, dialogs their controls, and scroll views and
unlabeled groups stay in as Pane / Group fragments that aren't content (UIA's content view skips them). Providers are
source-generated COM classes (see above); the mapping from nodes to control types, properties, patterns and runtime ids
is platform-neutral (`Accessibility/Portable`) and unit-tested on any OS (`UiaMappingTests`, `UiaTextNavigationTests`).

| Node | UI Automation |
|---|---|
| Role | Button, Edit (Document for an Editor), CheckBox, Button + Toggle (switch, localized "toggle switch"), RadioButton, Slider, Spinner, ProgressBar, Image, Text (heading: HeadingLevel), Hyperlink, List / ListItem, DataGrid / DataItem, ComboBox, Menu / MenuBar / MenuItem, Tab / TabItem, ToolBar, Group (radio group, landmarks), Window (dialog, IsDialog), Pane (scroll views). |
| Properties | Name (field: placeholder when unlabeled), AutomationId, HelpText, FullDescription (error text), IsEnabled, HasKeyboardFocus, IsKeyboardFocusable, IsOffscreen, IsPassword, IsRequiredForForm, LiveSetting, LandmarkType, PositionInSet / SizeOfSet (of the whole items source), LabeledBy, Culture, BoundingRectangle (screen pixels), RuntimeId. |
| Patterns | Invoke, Toggle, Value (settable on fields; bullets for passwords), RangeValue, Selection / SelectionItem, ExpandCollapse, Scroll / ScrollItem, Text and TextRange (character, word, line, paragraph, document; bounds per line; Select moves the caret). |
| Events | AutomationFocusChanged, property changes (name, value, toggle, selection, expanded, range, offscreen, positions, description), StructureChanged, TextChanged, TextSelectionChanged, LiveRegionChanged, WindowOpened (dialogs). `SemanticScreenReader.Announce` → `UiaRaiseNotificationEvent` (Windows 10 1709+; the Essentials implementation is the fallback). |

COM calls that arrive on another thread are run on the UI thread (3 s timeout). `MAUI_SKIA_A11Y=0` turns the bridge
off. **Not yet run on Windows**: check with Inspect (tree, patterns), Narrator (reading, lists "1 of 200", toggles,
announcements) and FlaUI. Not done: Grid / GridItem / Table patterns, text attributes (fonts), the Text pattern on
labels.

The system's accessibility settings reach `SkiaAccessibilitySettings` (`WindowsAccessibilitySettings.cs`, at start and on
every WM_SETTINGCHANGE): Animation effects off is reduce motion (`SPI_GETCLIENTAREAANIMATION`), a contrast theme is
increased contrast (`SPI_GETHIGHCONTRAST`), Transparency effects off is reduced transparency (the Personalize
`EnableTransparency` value), Text size is the text scale (`HKCU\Software\Microsoft\Accessibility` `TextScaleFactor`,
100-225 %), and `SPI_GETSCREENREADER` tells whether a screen reader runs.

## What's left

- **Run it** (the smoke test above), then fix what it finds. The highest-risk pieces are the raw D3D12/DXGI vtable calls
  and the RENDER_TARGET → PRESENT assumption, the WM_POINTER mouse path, and IMM32 placement.
- **TSF** (ITextStoreACP) instead of IMM32: reconversion, per-character candidate placement, the touch keyboard's text
  suggestions, and showing the touch keyboard when a field gets focus on tablets.
- **Run the UI Automation bridge** (below) with Inspect / Accessibility Insights, Narrator and FlaUI.
- **Run the web view and media checks** ([above](#smoke-test-web-views-and-media)). After that: zero-copy video (share
  the media engine's D3D11 texture with the D3D12 renderer instead of the CPU readback), the camera's microphone in
  recordings, camera controls (zoom, torch) through `IAMCameraControl`, and the system media transport controls.
- **Dirty-region presents** (`Present1` with dirty rects) once the core renders dirty regions.
- Essentials still missing: sharing files (needs WinRT StorageFile collections), MediaPicker camera capture (CameraView works), app actions as a jump
  list, passkeys (webauthn.dll), display-change events, and clipboard change notifications from other apps
  (AddClipboardFormatListener).
- A Windows Store / MSIX packaging story (the host is unpackaged today), and drag and drop from Explorer (OLE
  `IDropTarget`).
