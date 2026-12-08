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

A host that translates the canvas (safe-area insets) does so before the call; the damage it gets back is in the
scene's own pixels.

## Per-host strategy

All hosts use (a), a retained offscreen surface: the scene repaints its damage into an offscreen render target, then
the whole target is copied to the screen (one textured rectangle). It saves the drawing (the CPU cost of walking and
encoding the tree, and the GPU cost of the draws), which dominates; the copy is a blit. Frames with no damage present
nothing.

| Host | Retained surface | Present | Full redraw on |
|---|---|---|---|
| macOS (`MTKView`, Ganesh Metal) | `SKSurface.Create(GRContext, budgeted, info)` texture, BGRA | `DrawSurface` into the drawable's surface, `presentDrawable`; nothing presented when empty | resize, backing scale change (`DrawableSizeWillChange` → `InvalidateVisual`), each window has its own surface |
| iOS (`MTKView`, Ganesh Metal) | same, drawable-sized (insets inside it) | same; the fullscreen black strips are painted on whole frames | layout/safe area/keyboard changes (`OnLayoutChanged`), fullscreen toggles |
| Android (`SurfaceView`, EGL + Ganesh GL) | GL texture render target on the context | drawn into framebuffer 0, `eglSwapBuffers`; no swap when empty | surface changed/destroyed (`Invalidate`), context released (`ReleaseGl` disposes it), layout changes |
| Web, WebGPU (Graphite/Dawn) | `SKSurface.Create(SKGraphiteRecorder, info)` | drawn into the canvas's current texture; nothing acquired when empty | resize; a failed frame falls back to the CPU renderer, whose fresh surface starts whole |
| Web, WebGL2 (Ganesh) | GL texture render target | drawn into the canvas framebuffer (`preserveDrawingBuffer` stays off) | resize, context recreation |
| Web, CPU | the raster `SKSurface` it already kept | **(b) partial present**: only the damaged rows are marshalled and `putImageData` copies only the damaged columns (the 2D canvas keeps its pixels) | resize (canvas resize clears it, and the frame is whole anyway) |
| Web, framed windows | (the page's surface) | | every frame while a framed window is open, and the frame after the last closes: their pixels are drawn over the page's |

True partial present (b) was not done on the GPU hosts: CAMetalLayer has no partial present; EGL's
`EGL_KHR_partial_update`/buffer age need per-device handling (and Android's compositor composites the whole surface
anyway); WebGPU canvases hand out fresh textures. The copy is cheap next to drawing, so (a) gets most of the win.

## Verification

- `SkiaRoot.Snapshot()` is unchanged and full-frame: the gallery tour (`SKIA_TOUR`) on the macOS head before and after
  is pixel-identical on every page that renders deterministically (see the numbers below).
- `SKIA_DEBUG_DAMAGE=verify` checks every frame of a real session: a CPU copy of the retained frame gets the same
  damage, a whole frame is rendered beside it, and they are compared. Differences outside the damage (stale pixels) or
  deep inside it are reported with the nodes under them (`[skia-damage] frame N: ... suspects: ...`) and both images
  are written to `SKIA_DEBUG_DAMAGE_DIR`. Small differences within 8 pixels inside a damage rectangle's edge are not
  reported: the CPU rasterizer starts antialiased edges at the clip, so an edge cut by a damage rectangle can come out a
  few levels different (on the GPU, coverage is computed per pixel and doesn't depend on the scissor).
- `SKIA_TOUR_SWEEP=<step>` (macOS head) makes the tour hover a grid of points over each page and scroll it up and down
  after its snapshot; with verify on, that checks hover, pointer-exit and scroll damage on every gallery page.
- `SKIA_BENCH=idle|caret|hover` with `SKIA_PAGE` (macOS head) measures a page with synthesized input
  (`SampleSkia.Shared/SkiaDamageBench.cs`).

## Numbers

NUMBERS_PLACEHOLDER
