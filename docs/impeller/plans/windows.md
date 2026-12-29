# Plan: Impeller on Windows (OpenGL ES on ANGLE)

The Windows host draws with Impeller's OpenGL ES backend on Google's ANGLE (Direct3D 11), built from Flutter's own
tree. ANGLE translates GLES to Direct3D 11, which every Windows 10/11 machine has, including VMs without a Vulkan
driver (WARP, Direct3D's CPU rasterizer, stands in when there is no GPU). Vulkan or a native Direct3D backend aren't
options: Impeller has no Direct3D backend, and Vulkan isn't there in VMs and on many ARM64 PCs.

## Where things stand

| Piece | State |
|---|---|
| `src/Platform.Maui.Impeller.Windows` | Win32 host (`net11.0-windows`, no Windows App SDK), ported from `src/Platform.Maui.Skia.Windows`: an HWND per MAUI window, WM_POINTER mouse/touch/pen, wheel, keys with web key names, IMM32 composition and candidate placement, CF_UNICODETEXT clipboard, the page's MenuBarItems as an HMENU with accelerators, per-monitor v2 DPI, min/max sizes, fullscreen, light/dark from the registry and a dark title bar, a DwmFlush frame ticker, the dispatcher and synchronization context on the message loop. |
| Drawing | `Rendering/WindowsRenderer.cs`: one EGL display on ANGLE's Direct3D 11 (`eglGetPlatformDisplayEXT`, hardware then WARP; `MAUI_IMPELLER_ANGLE=warp` forces WARP), one ES 3 context (ES 2 fallback) with Impeller's GLES context on it, a 1×1 pbuffer that keeps it current between windows, an EGL window surface per HWND. Each WM_PAINT repaints the scene's damage into the window's `ImpellerRetainedSurface`, copies it to the window surface (FBO 0) and swaps with vsync. A surface that stops working (device lost) is made again up to three times. |
| Fonts | `WindowsFonts.cs`: DirectWrite's system collection through raw vtable calls (family, weight and style to a file and face index; variable fonts such as Segoe UI Variable at the asked weight), fallback through the faces Windows itself uses per script (Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei, Yu Gothic, Malgun Gothic, Nirmala UI...) and then any installed family with the character. |
| Images | `WindowsImageCodec.cs`: WIC decoding to premultiplied RGBA (EXIF orientation applied), JPEG encoding through WIC, PNG through the core. |
| `src/Platform.Maui.Impeller.Windows.Essentials` | The Skia Windows Essentials, renamed: AppInfo, DeviceInfo, DeviceDisplay, Battery, Preferences, DPAPI SecureStorage, FileSystem, Clipboard, Connectivity, Launcher, Browser, Map, Email, PhoneDialer, Sms, VersionTracking. |
| `src/Platform.Maui.Impeller.Native.Windows` | Packs `impeller.dll`, `libEGL.dll` and `libGLESv2.dll` for win-x64 and win-arm64 from `artifacts/impeller`. |
| `samples/SampleImpeller/SampleImpeller.Windows` | Gallery head with `IMPELLER_TOUR`, `IMPELLER_SNAPSHOT`, `IMPELLER_PAGE`, `IMPELLER_QUIT_AFTER`. |
| Web views and media | WebView2 (WebView, HybridWebView) and Media Foundation (MediaElement, VideoText, CameraView), the same Win32 code as the Skia Windows host (`src/Shared/Windows`, compiled into both): see [Web views and media](../../skia/windows.md#web-views-and-media). Frames reach Impeller as RGBA images (a CPU copy). `CreatePlatformView` takes an app's own HWND (boxed `nint`) and shows it over the canvas in a clipping child window. |
| Natives | `shinyorg/impeller-natives`: `build.py win-x64` / `win-arm64` builds `impeller.dll` and ANGLE's `libEGL.dll` / `libGLESv2.dll` from the same tree on Windows (Visual Studio 2022 C++ tools, Windows SDK 10.0.22621 with Debugging Tools); CI builds both, and both are in the pinned release (`eng/impeller/impeller.lock.json`). |
| Accessibility | `Accessibility/Uia*.cs`: the Skia host's UI Automation bridge, ported (a fragment tree from `ImpellerSemanticsMonitor` behind WM_GETOBJECT; Invoke, Toggle, Value, RangeValue, Selection, ExpandCollapse, Scroll and Text patterns; focus, property, structure, text and live-region events; announcements as notification events), on source-generated COM. `WindowsAccessibilitySettings.cs`: animation effects, contrast themes, transparency effects, text size and a running screen reader, at start and on WM_SETTINGCHANGE. The mapping is unit-tested (`tests/Platform.Maui.Impeller.Windows.Tests`). |
| Release | In `impeller-release.slnf`; the release job fetches the `win-x64` and `win-arm64` natives, and the package smoke test publishes a `win-x64` app from the packages and checks the natives land next to it. |

Zero reflection as everywhere in the backend: `[LibraryImport]` P/Invoke, COM through vtable slots counted from the
SDK headers (`Interop/Com.cs`), the window procedure as an `[UnmanagedCallersOnly]` function pointer, factory
registrations.

## Verification

Run in a Windows 11 ARM64 Parallels VM (Parallels Display Adapter, Direct3D 11 hardware) with `win-arm64` natives
built in that VM from impeller-natives (`build.py win-arm64`, about 1.5 hours under the x64 emulation of the engine's
clang), the gallery published from the Mac (`dotnet publish -r win-arm64 --self-contained`):

- The log: `Drawing with Impeller OpenGL ES on ANGLE (Direct3D 11, hardware): OpenGL ES 3.0 (ANGLE 2.1.1 ...)`.
- `IMPELLER_SNAPSHOT` and an on-screen capture (`prlctl capture`): the gallery at 200% DPI, crisp, with Segoe UI
  Variable text and Segoe UI Emoji's color glyphs (COLR) through DirectWrite fallback.
- `IMPELLER_TOUR`: all 149 pages (MAUI, Shiny Controls, Shiny Shell) with no backend errors, after one fix: the
  Essentials page threw from `MediaPicker.IsCaptureSupported` (MAUI's portable implementation) and left the shell
  showing that page for the rest of the run; the Windows Essentials now register a MediaPicker that reports no capture.
- `impeller.dll` imports only KERNEL32, USER32 and SHLWAPI (no C runtime DLLs to ship); `libGLESv2.dll` only system
  DLLs. All of `impeller.h` is exported.

Not verified (the VM ran headless, without input injection): mouse, touch, pen, wheel, keyboard, IME, clipboard, the
HMENU menu bar, resizing, DPI changes between monitors, fullscreen, multiple windows, theme switching, WARP
(`MAUI_IMPELLER_ANGLE=warp`), the `win-x64` natives, the UI Automation bridge (Narrator, NVDA, Inspect, FlaUI) and the
accessibility settings, and real hardware. The smoke test in `docs/skia/windows.md` lists what to try.

## Next

1. Run the smoke test of `docs/skia/windows.md` on real hardware (x64 with a GPU, an ARM64 PC) as well as in a VM,
   with Narrator / NVDA / Inspect against the UI Automation bridge.
2. Run the web view and media checks (`docs/skia/windows.md`, "Smoke test: web views and media", step 10 is this
   head). Then zero-copy video: the media engine's D3D11 frames shared with ANGLE
   (`EGL_ANGLE_d3d_texture_client_buffer`) instead of the CPU readback.
3. TSF instead of IMM32.
4. Partial presents (`eglSwapBuffersWithDamageKHR` / `EGL_ANGLE_surface_d3d_texture_2d_share_handle`) once measured.
