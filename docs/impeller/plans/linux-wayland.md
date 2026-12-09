# Plan: Impeller on Linux, with Wayland support

Linux is paused for the Impeller backend. The projects stay in the repo and in `impeller.slnf`, but they aren't released
(`impeller-release.slnf` and the release job leave them out) and `shinyorg/impeller-natives` doesn't build a Linux
library. This plan brings Linux back, with Wayland as a first-class target, not just X11.

## Where things stand

| Piece | State |
|---|---|
| `src/Platform.Maui.Impeller.Linux` | GTK 4 host: a `GtkGLArea` asked for an OpenGL ES context (`SetAllowedApis(Gles)`), Impeller's GLES backend drawing into the GLArea's framebuffer through a retained offscreen surface. fontconfig fonts, GdkPixbuf codec. |
| `src/Platform.Maui.Impeller.Linux.Essentials` | Ported from the Skia Linux Essentials. |
| `src/Platform.Maui.Impeller.Native.Linux` | Packs `libimpeller.so` for linux-x64 and linux-arm64 from `artifacts/impeller`. |
| `samples/SampleImpeller/SampleImpeller.Linux` | Gallery head with `IMPELLER_TOUR` / `IMPELLER_SNAPSHOT` / `IMPELLER_PAGE`. |
| Verified | All 40 gallery pages, on **X11 only** (Xvfb, Mesa llvmpipe, EGL, Ubuntu 24.04 container), and only with the earlier natives. Never on Wayland, never with the upstream-based natives. |
| Natives | Not built. The upstream build fails at GN: `//flutter/testing` pulls in `//flutter/third_party/angle:libGLESv2_static`, whose Linux config expands `$wayland_dir`, which isn't defined in our checkout. |

GTK 4 already runs on Wayland natively (GDK picks the Wayland backend when `WAYLAND_DISPLAY` is set, and the GLArea's
context is EGL on Wayland). So most of the host should carry over; what has never been checked is everything around it.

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

- impeller-natives releases `linux-x64` and `linux-arm64` from upstream Flutter, with no display-server dependency.
- The gallery tour passes on headless Wayland and X11 in CI, and on GNOME and KDE by hand with fractional scaling.
- `impeller-v*` releases ship `Platform.Maui.Impeller.Linux`, `.Linux.Essentials` and `.Native.Linux`.
