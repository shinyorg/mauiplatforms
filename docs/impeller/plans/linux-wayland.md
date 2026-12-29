# Plan: Impeller on Linux, with Wayland support

This plan brought Linux back for the Impeller backend, with Wayland as a first-class target, not just X11. Steps 1-4
are done (below, with what was checked and how). The Linux projects are in `impeller-release.slnf`; the release job
fetches `linux-x64` and `linux-arm64` from the pinned impeller-natives release (`eng/impeller/impeller.lock.json`),
`impeller-v*` tags ship them, and the package smoke test publishes a `linux-x64` app from the packages. What's left is
checking on real desktops.

## Status (2026-12-10)

- **Natives.** The GN failure came from how we configured the build, not from a missing checkout: Flutter's own Linux
  builds are *host* builds (`linux-x64` with no `--linux` flag, `linux-arm64` as `--linux --linux-cpu arm64`, which
  the engine's `tools/gn` also treats as a host build), and for host builds `tools/gn` sets `angle_use_x11=false` and
  `angle_use_wayland=false` (ANGLE only matters there for SwiftShader). Upstream has no Wayland checkout in DEPS
  (`build_overrides/wayland.gni`: "Flutter has no wayland third-party dir"), so there's nothing to sync; using the same
  configuration as upstream fixed it, with no patch and no `angle_use_wayland` override. `scripts/build.py` in
  impeller-natives (branch `linux-windows`) builds both, and fails the build if `libimpeller.so` links anything but
  the C library. Built: `linux-arm64` in an arm64 Ubuntu 24.04 container on the Mac, `linux-x64` in an amd64 one
  (emulated). Both need only `libc`, `libm`, `libdl`, `libpthread` and the loader, and export all of `impeller.h`.
  `linux-x64` needs an x64 machine (the host build doesn't cross-compile from arm64); CI uses `ubuntu-24.04` and
  `ubuntu-24.04-arm`.
- **Host.** It ran on Wayland unchanged except for one bug: under fractional scaling GTK 4.14 renders a GLArea at the
  next integer scale (a 2x buffer at 150%) and the compositor scales it down, while `Scale` reported the surface's
  1.5, so the scene filled three quarters of the buffer. `Scale` now follows the framebuffer (buffer pixels over the
  widget's size), which also stays right on GTK versions that give fractional buffers. The renderer's log line names
  the display server, scale and buffer size.
- **Verified** (Ubuntu 24.04, GTK 4.14.5, Mesa 25.2 llvmpipe over EGL, the upstream-based natives):
  - `IMPELLER_TOUR`: all 149 gallery pages (MAUI, Shiny Controls, Shiny Shell tabs) with no backend errors, on
    headless **weston** with `GDK_BACKEND=wayland` and on **Xvfb** with `GDK_BACKEND=x11` (arm64).
  - Drawn on screen under weston (compositor screenshot: GTK's client-side decorations around the Impeller surface),
    under headless **mutter** (GNOME's compositor) and **sway** (wlroots), and on X11; the x64 library on weston and
    Xvfb too.
  - Scale: weston at output scale 2 (a 2048x1366 buffer, crisp), sway at 1.5 (the 2x buffer above, laid out right).
  - X11 with xdotool: typing into an Entry, Ctrl+A / Ctrl+X / Ctrl+V through the GDK clipboard, wheel scrolling, and a
    second window from the gallery's Multiple Windows page (both windows drawing with the one shared Impeller context
    on separate EGL contexts, the same mechanism as on Wayland; the new window reports 0,0 as GTK can't place windows).
- **Input on X11 and Wayland** (2026-12-29, `tests/impeller-linux-input`): pressing a field and a button, typing,
  Ctrl+A / Ctrl+C / Ctrl+V against the system clipboard (xclip on X11, wl-clipboard on Wayland), Backspace and wheel
  scrolling, on Xvfb with xdotool and on headless sway. Sway's headless backend has no input devices, and `wtype`'s
  virtual keyboard lives only for the one call, gone before GTK binds it; `wayvnc` adds a virtual pointer and keyboard
  to the seat for each VNC connection, driven with vncdotool, and those reach the client. The AT-SPI tree read through
  pyatspi on both, and the desktop's text size, animations and high contrast changed live through GSettings.
- **Not verified** (needs a real desktop or devices): IME through `text-input-v3` (IBus/Fcitx on GNOME and KDE), touch
  and touchpad gestures, primary selection, Orca by ear, a real GPU driver, KDE/KWin, and fractional scaling on a GTK
  that renders GL at fractional scale (4.16+).

## Where things stand

| Piece | State |
|---|---|
| `src/Platform.Maui.Impeller.Linux` | GTK 4 host: a `GtkGLArea` asked for an OpenGL ES context (`SetAllowedApis(Gles)`), Impeller's GLES backend drawing into the GLArea's framebuffer through a retained offscreen surface. fontconfig fonts, GdkPixbuf codec. |
| `src/Platform.Maui.Impeller.Linux.Essentials` | Ported from the Skia Linux Essentials. |
| `src/Platform.Maui.Impeller.Native.Linux` | Packs `libimpeller.so` for linux-x64 and linux-arm64 from `artifacts/impeller`. |
| `samples/SampleImpeller/SampleImpeller.Linux` | Gallery head with `IMPELLER_TOUR` / `IMPELLER_SNAPSHOT` / `IMPELLER_PAGE`. |
| Verified | The whole tour (149 pages) on headless weston (Wayland) and Xvfb (X11) with the upstream-based natives; see Status. |
| Natives | Built from upstream as host builds (linux-x64, linux-arm64), linking only the C library; see Status. Released by shinyorg/impeller-natives with the other platforms (the tag pinned in `eng/impeller/impeller.lock.json`). |
| Web views, media, touch (2026-12-29) | WebKitGTK 6 WebView/HybridWebView over the canvas, GStreamer MediaElement/VideoText/CameraView, multi-touch and touchpad pinch, from `src/Shared/Linux` (shared with the Skia Linux host, see [../../skia/linux.md](../../skia/linux.md)). Checked on Xvfb: the web pages and the bridge, a network MP4, the test-pattern camera. Not checked: touch, pinch and webcams on real devices. |

GTK 4 runs on Wayland natively (GDK picks the Wayland backend when `WAYLAND_DISPLAY` is set, and the GLArea's context
is EGL on Wayland), so the host carried over; the steps below were the checklist.

## Goals

1. A Linux `libimpeller.so` (x64, arm64) from upstream Flutter, built by `shinyorg/impeller-natives` CI.
2. The GTK 4 host working on **Wayland** (GNOME/Mutter, KDE/KWin, wlroots compositors) and still on X11 (XWayland and
   bare X11), with nothing to configure.
3. Verified in CI on a headless Wayland compositor, like the X11 run.
4. Linux back in the release: packages, the release job, docs.

## Steps

### 1. Natives (shinyorg/impeller-natives)

- Find out why the engine's Linux GN graph needs ANGLE's Wayland config. Check Flutter's DEPS for the Wayland checkout
  and the variable that controls it (search DEPS for `wayland`). Choose one:
  - **Sync the Wayland sources** for Linux targets (a `checkout.py --target linux` that sets the right gclient custom
    var), so the graph is complete as Flutter's own Linux CI has it. Preferred: no divergence from upstream.
  - Or keep `//flutter/testing` out of the graph for interop-only builds (a GN condition in our patch), if syncing is
    heavy or flaky.
  - Avoid `angle_use_wayland=false` as the long-term answer: it hides the problem, and the interop doesn't use ANGLE,
    so the real fix is not to need it.
- Build on `ubuntu-24.04` (x64) and `ubuntu-24.04-arm` (arm64) runners; check that `libimpeller.so` depends only on
  libc, libdl, libm, libpthread and no X11/Wayland libraries (`readelf -d`). GL entry points come through the
  host's proc-address callback, so the library stays display-server neutral.
- Put `linux-x64` and `linux-arm64` back in `build.py` and the CI matrix.

### 2. Host on Wayland (src/Platform.Maui.Impeller.Linux)

Check, and fix where needed:
- **Context:** GtkGLArea on Wayland gives an EGL context. Confirm GLES 3 is granted with `SetAllowedApis(Gles)`
  (Mesa, NVIDIA's EGL); log the renderer as on X11.
- **Framebuffer:** keep reading GTK's framebuffer binding before Impeller's offscreen draw (the X11 bug), and confirm
  the retained-surface present path on Wayland's buffer handling (GTK may give a different buffer each render).
- **Scale:** per-output scale, and fractional scaling (`wp_fractional_scale_v1`, GTK 4.12+ reports it through
  `gdk_surface_get_scale`). Render at the surface's real scale, not the integer scale factor, or text blurs.
- **Input:** pointer, touch and touchpad gestures (pinch, swipe) and high-resolution scroll; tablets.
- **Keyboard and IME:** `GtkIMMulticontext` over `text-input-v3`; check preedit, commit and the candidate window
  position (`SetCursorLocation`) on GNOME and KDE.
- **Clipboard and drag and drop:** GDK clipboard on Wayland only works while the window has focus; check copy and paste
  and primary selection.
- **Windows:** client-side decorations, `Window.Width/Height`, fullscreen, multiple windows (they share one Impeller
  context; GDK's GL contexts share objects per display), and positioning. Wayland doesn't let apps place windows, so
  `IImpellerPositionedWindowHost` must degrade gracefully.
- **Cursors:** named cursors through `gdk_cursor_new_from_name` and the cursor-shape protocol.
- **Accessibility:** the AT-SPI layer is GTK's, so it should be unchanged; check with Orca on GNOME.

Out of scope unless needed: a GTK-free host on raw `wl_surface` + `wayland-egl`. GTK handles the protocols listed
above; dropping it would mean redoing them.

### 3. Verification

The container recipe (done; arm64 natively, x64 with `--platform linux/amd64`):

```dockerfile
FROM ubuntu:24.04
RUN apt-get update && apt-get install -y --no-install-recommends \
    libgtk-4-1 libgl1-mesa-dri libegl1 libgles2 libgl1 libegl-mesa0 xvfb xauth xdotool imagemagick \
    fontconfig fonts-dejavu-core fonts-noto-core fonts-noto-cjk fonts-noto-color-emoji libicu74 ca-certificates \
    dbus-x11 at-spi2-core weston sway grim wtype wayland-utils xwayland     # + mutter for GNOME's compositor
```

```bash
dotnet publish samples/SampleImpeller/SampleImpeller.Linux -c Debug -r linux-arm64 --self-contained -o publish
docker run --rm -v $PWD/publish:/app -v $PWD/out:/out <image> bash -c '
  export XDG_RUNTIME_DIR=/tmp/xdg; mkdir -p -m 700 $XDG_RUNTIME_DIR
  weston --backend=headless --renderer=gl --width=1280 --height=860 --socket=wayland-1 --debug --idle-time=0 &  # --scale=2
  sleep 2; cd /app
  WAYLAND_DISPLAY=wayland-1 GDK_BACKEND=wayland IMPELLER_TOUR=/out/tour dbus-run-session -- ./SampleImpeller.Linux'
# on screen: WAYLAND_DISPLAY=wayland-1 weston-screenshooter (weston started with --debug)
# X11: Xvfb :99 & then DISPLAY=:99 GDK_BACKEND=x11 ...; sway: WLR_BACKENDS=headless sway, grim;
# mutter: mutter --headless --virtual-monitor 1280x860 --wayland --no-x11 --wayland-display=wayland-9 (in a D-Bus session)
```

The original checklist:

- Add a headless Wayland run to the container recipe (`docs/skia/linux.md` has the X11 one), with **weston**
  (`weston --backend=headless --renderer=gl`) or `mutter --headless`, and run the sample with `GDK_BACKEND=wayland`.
  Captures come from `IMPELLER_SNAPSHOT` and the compositor's screenshooter (`weston-screenshooter`, or
  `grim` on wlroots via `sway --headless`).
- Run the full `IMPELLER_TOUR` on both Wayland and X11, x64 and arm64, and compare the snapshots with macOS's.
- Check on a real desktop (GNOME and KDE, with fractional scaling at 125% / 150%): text, IME, clipboard and multiple
  windows.

### 4. Release

- Add the four Linux projects back to `impeller-release.slnf` and `linux-x64 linux-arm64` back to the release job's
  `fetch-natives.sh` list in `.github/workflows/build.yml`.
- Add the Linux row back to `docs/impeller/nuget-readme.md`, update the platform status in `docs/impeller/readme.md`
  and the Shiny docs page, and put "OpenGL ES on Android and Linux" back on the sample's home page.

## Done when

(Natives, the release, the tour and input on headless Wayland and X11: done, locally. Left: the tour in CI and the
desktop checks by hand.)


- impeller-natives releases `linux-x64` and `linux-arm64` from upstream Flutter, with no display-server dependency.
- The gallery tour passes on headless Wayland and X11 in CI, and on GNOME and KDE by hand with fractional scaling.
- `impeller-v*` releases ship `Platform.Maui.Impeller.Linux`, `.Linux.Essentials` and `.Native.Linux`.
