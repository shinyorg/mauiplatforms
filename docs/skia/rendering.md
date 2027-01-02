# Rendering: dirty-region repaint

A window's scene is drawn on demand (a node invalidates, the host asks for a frame at the next display refresh).
Until this change every frame redrew the whole window; now a frame repaints only its **damage**: the areas where
something changed since the last frame, into a surface that still holds the last frame's pixels.

## Core (`src/Platform.Maui.Skia/Platform`)

### Painted areas and damage

Every `SkiaView` remembers, in window units, where it painted in the last frame:

- `PaintRect`: its own drawing (background, `OnDraw`, `OnDrawOverlay`), which is `PaintBounds` (the bounds plus
  `PaintMargin` = 4 units for focus rings, which reach 3.5 units out, and antialiasing) mapped through the node's
  transform to the window (translation, scale, rotation about the anchor, the ancestors' `ChildrenOffset`), clipped by
  the clips above it (`Clip` geometry, `ChildClipBounds`), and spread by the shadows of the node and its ancestors
  (offset plus three sigmas, scaled by the transform).
- `SubtreePaintRect`: the union over the node and its descendants (used to skip whole subtrees).

Each frame, after the animation callbacks and layout, the **paint pass** (`SkiaView.UpdatePaint`, one walk over the
visible tree, no drawing) computes the new rectangles and adds damage (`SkiaDamage`):

| What happened | Damage |
|---|---|
| `Invalidate()` (content changed: text, color, hover/pressed state, caret, a video frame, a property mapped by a handler) | the node's old and new subtree areas |
| The node moved or resized (layout, a parent's scroll offset, a transform, an animation) | its old and new painted areas (found by comparing, no call needed) |
| The node or an ancestor was hidden (`IsVisible`, opacity 0) | the area it painted last |
| The node was added | wherever it now paints (it had no area) |
| The node was removed (`Detach`) | the area its subtree painted last |
| A node that reads its backdrop (`ReadsBackdrop`: the frosted glass) intersects damage | its whole area (it must not blur pixels it drew over last frame) |

A frame is drawn **whole** when the host's surface isn't trusted (`contentPreserved: false`), on the first frame,
after a resize (`OnHostResized`), a scale change, a theme change (`InvalidateVisual`), when a font loaded
(`SkiaFonts.Generation` changed), when the root itself invalidates, or when the damage covers more than 60% of the
window.

Damage rectangles are converted to whole device pixels (one pixel wider on each side for antialiasing), clipped to the
window, rectangles that touch are merged, and beyond 4 the pair whose union wastes least area is merged until 4 remain.
Each rectangle is then drawn as its own pass: clip to it (a scissor on the GPU), fill the theme background, draw the
layers with that rectangle as the cull area. `SkiaView.Render` skips any node whose `SubtreePaintRect` misses it.

Rules for node authors (also in the XML docs of `SkiaView`):

- Anything that changes what `OnDraw`/`OnDrawOverlay` draws calls `Invalidate()`. Moves and resizes need nothing.
  `InvalidateLayout()` damages nothing by itself (MAUI invalidates the measure of every ancestor up to the page).
- A node that draws outside its bounds by more than `PaintMargin` overrides `PaintBounds` (RefreshView's pull
  indicator does; a GraphicsView assumes 16 units, since an `IDrawable` isn't clipped and icon strokes and bounce
  animations reach past its rect) or clips its drawing (the map now clips its tiles to its bounds: it used to paint
  whole tiles over the page around it, which partial frames turned into stale tiles).
- An override of `ClipChildren` that clips differently overrides `ChildClipBounds` too (Border, ImageButton do).
- A node whose drawing doesn't depend on hover/pressed returns false from `DrawsPointerState` (layouts, borders,
  pages), so a pointer moving through containers doesn't repaint them.
- Handlers: `SkiaViewHandler.UpdateValue` invalidates the node for every property the mapper maps, so mapped
  properties that land in plain node properties (colors, strokes) are repainted without each one calling `Invalidate`.

### API

| Member | What it does |
|---|---|
| `SkiaRoot.RenderFrameRetained(SKCanvas, bool contentPreserved)` → `SkiaFrameDamage` | Draws the damage into a canvas holding the last frame (or everything when `contentPreserved` is false). Returns the repainted device-pixel rectangles, `IsFull`, `IsEmpty` (nothing changed: the host may skip presenting). |
| `SkiaRoot.RenderFrame(SKCanvas)` | Unchanged contract: draws the whole window (for hosts without a retained surface). |
| `SkiaRoot.RenderInto(SKCanvas)` | Unchanged: a whole window into another's canvas (the web's framed windows). |
| `SkiaRoot.Snapshot()` | Unchanged: always the whole window, on the CPU. |
| `SkiaRoot.InvalidateVisual()` | Now means "the next frame is whole" (hosts call it when their pixels can't be trusted). Nodes call `Invalidate()`. |
| `SkiaRetainedSurface` | Helper for hosts: keeps an offscreen `SKSurface` of the window's size (`Acquire` makes it, reports whether its pixels are a complete last frame), `Present` copies it 1:1 to the screen surface, `Invalidate`/`Dispose` for failed frames and lost contexts. |
| `SkiaRenderDebug` | `DamageTracking` (env `SKIA_DAMAGE=0` turns it off), `FlashDamage` (`SKIA_DEBUG_DAMAGE=1`: repainted rectangles are tinted magenta, fading over 250 ms), `VerifyDamage` (`SKIA_DEBUG_DAMAGE=verify`, below), `VerifyOutput` (`SKIA_DEBUG_DAMAGE_DIR`). |
| `SkiaFrameStats` | `SKIA_FRAME_STATS=1`: every two seconds of activity, per window: frames (partial/full/empty), scene render time on the CPU, the host's whole frame (`RecordHostFrame`: flush and present included), nodes drawn of nodes in the tree, share of the window repainted. |

On the web the page URL stands in for the environment: `?maui-skia-damage=0`, `?maui-skia-debug-damage=1|verify`,
`?maui-skia-stats=1`. `SKIA_DAMAGE_TRACE=1` (native) prints each frame's damage and the nodes that invalidated.

### Host contract (`ISkiaWindowHost` is unchanged)

Nothing was added to `ISkiaWindowHost`: a host that keeps calling `RenderFrame` works as before (whole frames). To
repaint only damage, a host:

1. keeps a surface whose pixels survive between frames (`SkiaRetainedSurface`, or a swap chain that preserves them);
2. calls `RenderFrameRetained(canvas, contentPreserved)`, passing false whenever that surface is new, resized, was
   drawn into by anything else, or lives on a recreated GPU context;
3. presents it (copying the whole retained surface is fine; `SkiaFrameDamage.Rects` allow a partial present), or skips
   presenting when `IsEmpty`;
4. calls `SkiaRoot.InvalidateVisual()` (or passes `contentPreserved: false`) after a device loss, and
   `OnHostResized()` on resize and scale changes as before.

A host that translates the canvas does so before the call; the damage it gets back is in the scene's own pixels.
(The phone hosts no longer translate for the safe area: the scene covers the surface and applies `SafeAreaEdges`
itself, see [ios-android.md](ios-android.md#safe-area-safeareaedges).)

## Per-host strategy

All hosts use (a), a retained offscreen surface: the scene repaints its damage into an offscreen render target, then
the whole target is copied to the screen (one textured rectangle). It saves the drawing (the CPU cost of walking and
encoding the tree, and the GPU cost of the draws), which dominates; the copy is a blit. Frames with no damage present
nothing.

| Host | Retained surface | Present | Full redraw on |
|---|---|---|---|
| macOS (`MTKView`, Ganesh Metal) | `SKSurface.Create(GRContext, budgeted, info)` texture, BGRA | `DrawSurface` into the drawable's surface, `presentDrawable`; nothing presented when empty | resize, backing scale change (`DrawableSizeWillChange` → `InvalidateVisual`), each window has its own surface |
| iOS (`MTKView`, Ganesh Metal) | same, drawable-sized | same; the fullscreen black strips are painted on whole frames | layout/safe area/keyboard changes (`OnLayoutChanged`), fullscreen toggles |
| Android (`SurfaceView`, EGL + Ganesh GL) | GL texture render target on the context | drawn into framebuffer 0, `eglSwapBuffers`; no swap when empty | surface changed/destroyed (`Invalidate`), context released (`ReleaseGl` disposes it), layout changes |
| Web, WebGPU (Graphite/Dawn) | `SKSurface.Create(SKGraphiteRecorder, info)` | drawn into the canvas's current texture; nothing acquired when empty | resize; a failed frame falls back to the CPU renderer, whose fresh surface starts whole |
| Web, WebGL2 (Ganesh) | GL texture render target | drawn into the canvas framebuffer (`preserveDrawingBuffer` stays off) | resize, context recreation |
| Web, CPU | the raster `SKSurface` it already kept | **(b) partial present**: only the damaged rows are marshalled and `putImageData` copies only the damaged columns (the 2D canvas keeps its pixels) | resize (canvas resize clears it, and the frame is whole anyway) |
| Web, framed windows | (the page's surface) | | every frame while a framed window is open, and the frame after the last closes: their pixels are drawn over the page's |
| Linux, GL (`GtkGLArea`, Ganesh GL) | GL texture render target on GTK's context | drawn into the GLArea's framebuffer on **every** render, damage or not: GTK 4 takes the GLArea's texture from a pool, so its framebuffer can't be trusted between renders | resize, scale change, context released (`unrealize` disposes it), a failed frame |
| Linux, CPU (`GtkPicture`) | the raster `SKSurface` | copied whole into a `GdkMemoryTexture`; when a frame has no damage the picture keeps the texture it has | resize, scale change, the switch from GL to the CPU fallback (a new surface) |
| Windows, Direct3D 12 | texture render target on the shared context | drawn into the flip-discard back buffer (its contents are undefined), presented | resize, a failed frame, device loss (the raster renderer takes over with a new surface) |
| Windows, OpenGL (WGL) | GL texture render target | drawn into the double-buffered back buffer, `SwapBuffers` | resize, a failed frame |
| Windows, CPU | the top-down DIB's `SKSurface` | `SetDIBitsToDevice` of the whole bitmap (a `WM_PAINT` may also be Windows asking to redraw an uncovered area) | resize, a failed frame |

The Windows renderers are cross-built and unit tested, not yet run on Windows. Every desktop host copies the retained
frame on each paint, damage or not: GTK and Windows can ask for a frame for their own reasons (an uncovered window, a
new GLArea texture), and nothing presented by then would show undefined pixels.

True partial present (b) was not done on the GPU hosts: CAMetalLayer has no partial present; EGL's
`EGL_KHR_partial_update`/buffer age need per-device handling (and Android's compositor composites the whole surface
anyway); WebGPU canvases hand out fresh textures. The copy is cheap next to drawing, so (a) gets most of the win.

## Verification

- `SkiaRoot.Snapshot()` is unchanged and full-frame: the gallery tour (`SKIA_TOUR`) on the macOS head before and after
  is pixel-identical on every page that renders deterministically, except the intended Maps fix (numbers below).
- `SKIA_DEBUG_DAMAGE=verify` checks every frame of a real session: a CPU copy of the retained frame gets the same
  damage, a whole frame is rendered beside it, and they are compared. Differences outside the damage (stale pixels) or
  deep inside it are reported with the nodes under them (`[skia-damage] frame N: ... suspects: ...`) and both images
  are written to `SKIA_DEBUG_DAMAGE_DIR`. Small differences within 8 pixels inside a damage rectangle's edge are not
  reported: the CPU rasterizer starts antialiased edges at the clip, so an edge cut by a damage rectangle can come out a
  few levels different (on the GPU, coverage is computed per pixel and doesn't depend on the scissor).
- `SKIA_TOUR_SWEEP=<step>` (macOS head) makes the tour hover a grid of points over each page and scroll it up and down
  after its snapshot; with verify on, that checks hover, pointer-exit and scroll damage on every gallery page.
- `SKIA_BENCH=idle|caret|hover` with `SKIA_PAGE` (macOS head) measures a page with synthesized input
  (`samples/SampleSkia/SampleSkia/SkiaDamageBench.cs`).

## Numbers

Measured with `SKIA_FRAME_STATS=1` (CPU time; GPU time isn't measured, so the GPU's saving shows only as the share of
the window repainted). "Before" is the same build with damage tracking off (`SKIA_DAMAGE=0` /
`?maui-skia-damage=0`), which draws whole frames exactly as the backend did before; each pair was run back to back.
"render" is `RenderFrameRetained` (callbacks, layout, paint pass, drawing); "host" is the host's whole frame (render,
the copy to the screen, flush, present).

**macOS head** (Apple silicon, 1024×720 window at 2×: 2048×1440 px, Ganesh Metal; `SKIA_PAGE=… SKIA_BENCH=…`):

| Scenario | Whole frames (before) | Damage only (after) |
|---|---|---|
| Caret blink in an Entry (Controls page, 2 frames/s) | render 1.96–2.02 ms, host 3.1–3.7 ms, 190 of 194 nodes, 100% repainted | render 0.27–0.28 ms, host 0.68–0.70 ms, 11 nodes, 4.2% repainted |
| Hover on/off a Button, 20×/s (Controls page) | render 1.56–1.86 ms, host 2.4–2.8 ms, 190 nodes, 100% | render 0.30–0.34 ms, host 0.83–0.94 ms, 11 nodes, 4.5% |
| Home page's animated GraphicsView wave, 60 frames/s | render 1.77 ms, host 2.30 ms, 200 of 204 nodes, 100% | render 1.54 ms, host 2.03 ms, 14 nodes, 17.3% |

(An earlier, quieter run of the hover pair gave 0.67–0.75 → 0.17–0.19 ms render, 1.05–1.16 → 0.49–0.54 ms host.) The
wave's own `IDrawable` dominates its frame, so the CPU saving there is small; the GPU fills 17% of the window
instead of all of it.

**Web head** (Chrome for Testing, headed, 1280×800 at 1×, Controls page, real Playwright input):

| Scenario | Backend | Whole frames (before) | Damage only (after) |
|---|---|---|---|
| Caret blink | WebGPU (Graphite) | render 3.40–3.53 ms, host 4.0–4.2 ms, 202 of 206 nodes | render 0.53–0.60 ms, host 0.98–1.03 ms, 11 nodes, 4.2% |
| Hover 20×/s | WebGPU (Graphite) | render 3.13–3.27 ms, host 3.5–3.7 ms | render 0.35–0.38 ms, host 0.68–0.85 ms, 4.5% |
| Hover 20×/s | WebGL2 (Ganesh) | render 2.88–2.97 ms, host 3.2–3.3 ms | render 0.32–0.33 ms, host 0.56 ms |
| Hover 20×/s | CPU (partial `putImageData`) | render 3.96–4.01 ms, host 4.5 ms | render 0.36–0.38 ms, host 0.45–0.47 ms |

The home page's wave repaints 14% of the web window per frame (it used to be 100%).

**Linux head** (Ubuntu 24.04 in Docker on an Apple silicon Mac, Xvfb 1280×860, 1024×720 window at 1×, Mesa llvmpipe
over EGL, so the "GPU" is the CPU too and the host time includes its rasterizing; `SKIA_BENCH` as on macOS, each pair
back to back, the steady two-second windows after the first):

| Scenario | Renderer | Whole frames (before) | Damage only (after) |
|---|---|---|---|
| Caret blink (Controls page) | GL | render 0.47–0.50 ms, host 7.8–15.3 ms, 100% repainted | render 0.66–0.87 ms, host 2.9–3.1 ms, 16 nodes, 2.2% |
| Hover 20×/s (Controls page) | GL | render 0.31–0.37 ms, host 16.4–18.3 ms, 100% | render 0.18–0.27 ms, host 1.5–2.2 ms, 13 nodes, 4.8% |
| Home page's wave, 60 frames/s | GL | render 0.46–0.49 ms, host 5.3–6.5 ms, 100% | render 0.35–0.36 ms, host 2.3–4.4 ms, 15 nodes, 19.5% |
| Hover 20×/s (Controls page) | CPU (`SKIA_LINUX_RENDERER=software`) | render 2.4–2.9 ms, host 3.6–4.2 ms | render 0.23–0.55 ms, host 2.0–5.0 ms, 4.8% |
| Home page's wave | CPU | render 2.5–2.7 ms, host 4.6–4.9 ms | render 1.1–1.2 ms, host 3.0–3.4 ms, 19.5% |

On the CPU path the host time is now mostly the copy of the whole bitmap into a new `GdkMemoryTexture` (and GTK's
upload of it). GTK 4.16's `GdkMemoryTextureBuilder` can update only a region of the previous texture; Ubuntu 24.04 has
GTK 4.14, so that is left for later.

Linux correctness: `SKIA_DEBUG_DAMAGE=verify` reported nothing on X11 (GL: idle wave, hover, caret; CPU: hover, wave),
on headless weston (`GDK_BACKEND=wayland`, the wave), or across two window resizes (`xdotool windowsize`); X screen
captures show the GL and CPU frames on screen with only the damage tinted.

**Correctness**

- Snapshots (`SKIA_TOUR`, full-frame `Snapshot()`), base commit vs this branch, all 156 gallery pages, exact pixel
  compare: 132 identical. Of the 24 that differ, 22 also differ between two runs of the base commit (animations,
  video, camera, clocks, the image cache's "Disk/Memory" label, the agenda's current time), one is the Images page's
  cache label, and one is the intended Maps fix (tiles no longer paint over the page around the map).
- `SKIA_DEBUG_DAMAGE=verify` + `SKIA_TOUR_SWEEP=110` on the macOS head (every page hovered on a grid and scrolled
  down and up, each frame checked against a whole CPU render): 90 of 3623 partial frames reported differences, all
  small (most under 45 levels, a few dozen pixels) and all on pages whose drawables sample a clock while drawing
  (Motion Icons, Gauge, Skeleton, Marquee, keyframe/border/background animations, the Mermaid and editor carets, the
  home wave): the check's whole render runs a moment after the partial one, so these pages draw a different instant.
  No stale-content failures remained after the fixes this run found (the map overpainting, GraphicsView drawing past
  its bounds, the scroll bar's time-based opacity).
- Web (`?maui-skia-debug-damage=verify`, WebGPU, plus WebGL2 and CPU runs), no differences reported for: scrolling a
  CollectionView, opening and closing the Picker list and the DatePicker popup (screenshots show no ghost pixels),
  caret blink and typing, a running ActivityIndicator (StateView's loading state: only its 40-unit square repaints),
  dragging a Slider, opening, dragging and closing a framed window, toggling the dark theme, resizing the viewport.
