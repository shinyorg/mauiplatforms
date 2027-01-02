# webOS (and slow-device) performance for MAUI Web

What we measured making `samples/SampleWebOS` (MAUI TV) fast on an LG C1, what we changed, what we tried and dropped,
and what to do next. Most of it applies to MAUI Web on any slow device, not only TVs.

## The device

The LG C1 (2021) runs webOS 6, with a Chromium 79 web engine, 4 ARM cores and 2 GB of memory
(`navigator.hardwareConcurrency` 4, `deviceMemory` 2). It is roughly a phone from several years ago, and .NET runs on
one core: WebAssembly .NET runs on the page's main thread.

## How to measure

Measure on the TV, or in a local browser for JavaScript and .NET costs only. A local browser doesn't show the TV's GPU
costs at all, and it shows text layout costs the TV doesn't have.

- **On the TV,** over its DevTools port (`http://<tv>:9998/json`, app in developer mode). Scripts in the session
  scratchpad, worth turning into `tests/perf/` tools:
  - `tvperf.mjs` sends remote keys with `Input.dispatchKeyEvent`, times how long focus takes to move, and records
    long tasks and frame times (a `requestAnimationFrame` loop).
  - `tvnav.mjs` times opening a title and going back.
  - `tvtrace.mjs` traces (`Tracing.start`, devtools.timeline and GPU categories) and sums the events by thread and
    name.
  - `tvstart2.mjs` and `tvreload.mjs` reload with `Page.addScriptToEvaluateOnNewDocument` marks: wasm instantiate,
    `[mark]` console lines, the first view, the home screen. A reload keeps the renderer, so also check clean starts.
  - `tvmeasure.sh` packages a variant, installs it, does clean starts (`ares-launch --close`, then launch) and polls
    for the home screen.
  - `tvfilm.mjs` takes a screenshot every 0.7 s from launch, to see what the viewer sees.
- **Locally:** the test harness's old Chromium builds (79, 87, 94, 108) with `Emulation.setCPUThrottlingRate` 6. That
  is close to the TV for .NET and JavaScript time (startup 13.2 s there, 14.4 s on the TV). It is useless for GPU cost.
  It also misleads for text: Chromium 79 on macOS took 3.7 s for one layout that the TV does in 92 ms, because of macOS
  font fallback.
- **Which DOM calls .NET makes:** `interop.mjs` with `instrument.py` wraps every `maui-web.js` export with a counter
  and a timer. It also counts the calls that changed nothing.

Headless Chromium needs `Emulation.setFocusEmulationEnabled`, or `:focus` and focus events wait for input. Pages must
retry `Focus()` until it takes (the sample's `Theme.FocusSoon`).

## Findings and what we did

| Area | Before | After | Change |
|---|---|---|---|
| Moving between rows | 300–700 ms, frames up to 767 ms | ~50 ms, 60 fps | JPEG art instead of SVG with blur filters; instant focus scale, no `Shadow`, no `ScaleToAsync`; scrollers as compositor layers |
| Launch to home | 14.4 s | 9.6 s | rows below the fold built after the first screen; `InvariantGlobalization` |
| What the viewer sees while it loads | a white page with a tiny "Loading…" (the splash's CSS didn't parse) | the app's splash and a loading bar that steps | TV-safe splash styles, a stepped bar, fonts fetched early |
| DOM calls to start the sample | 13,433 | 5,107 | `WebElement` skips calls that change nothing (`WebElementState`): opening a title ~10% faster, startup ~4% (local, unthrottled) |
| Opening a title | 1.4–2.0 s | ~1.3 s | "More like this" built after the page appears |

Details:

- **GPU.** The TV's GPU thread was busy 5.8 s in an 11 s trace, with tile rasterisation up to 255 ms per tile, almost
  all of it SVG blur filters. Bitmaps at their display size fixed it: full-screen `art_*` at 1920×1080 and
  `thumb_*` at 768×432.
- **Animations.** `ScaleToAsync` and `FadeToAsync` run through .NET every frame and repaint the view each time. A
  blurred `Shadow` also repaints. Set the value directly instead.
- **Any looping animation while .NET starts costs 2–3 s of startup** on the C1. That includes a splash spinner or bar,
  even a compositor transform animation on its own layer (9.1–9.6 s without one, 10.9–13.5 s with one). Hence the
  splash bar steps (`scaleX` at 0.25 when the config loads and 0.7 when the runtime is ready) rather than animating.
- **Scrolling.** The engine only gives a scroller its own layer when that costs no LCD text, so otherwise each scroll
  repaints the whole scroller. `Platform.Maui.Web.WebOS` adds `.maui-webos .maui-scroll { will-change: transform }`.
  That halved the worst frames by itself.
- **Runtime compile.** `dotnet.native.wasm` is compiled at every launch: 5.6 s for 3 MB on the C1, while reading it
  takes 24 ms. The engine keeps no code cache for an app's own files, so a second launch is as slow as the first.
  `InvariantGlobalization` leaves out ICU and halves the file (3.0 → 1.57 MB), and drops the ICU data, so `_framework`
  goes from 11 MB to 6.4 MB. That saves 2.5 s. The catch is invariant culture formatting.
- **.NET work.** After the runtime loads, a launch is interpreted .NET: `builder.Build()` about 1.8 s, the home page's
  views and handlers about 5.5 s. A row of cards costs about 0.5 s. The sample's `Theme.BuildLater` adds off-screen
  content one step at a time after the page appears.
- **Fonts.** MAUI registers fonts while the app is built, and each step of a font load then waits for a gap in .NET's
  work. The font was ready 4 s after the home screen, so the first screen drew in the fallback font. The build now
  lists the `MauiFont` files in the runtime config (`Platform.Maui.Web.Fonts`). `Platform.Maui.Web.lib.module.js`
  fetches them while the runtime compiles, and `loadFontUrl` uses those bytes. The splash waits for fonts, up to 3 s,
  before it fades.
- **Splash CSS.** The SDK's splash rules use `:where()` and `inset`. Chromium 79 and 87 drop those rules, so the
  splash was unstyled and the page white. The webOS package puts TV-safe rules first in `<head>`.
- **DOM calls.** 60 per view when a view is created. 65% changed nothing, mostly removing a style, attribute or class
  that was never set, because MAUI maps every property of a new view, defaults included. `WebElementState` (in
  `WebElement`) skips these. Skipping is limited to what .NET knows:
  - removals of names .NET never set;
  - sets to the value .NET last set;
  - a frame the element already has.

  Names that script sets and leaves set (`setFrame`'s, `src`, the transition classes) always go through. So does a
  removal while a related shorthand or longhand is set, and a shorthand change forgets its longhands' values.

  The bookkeeping has to be cheap, because it runs in the interpreter too. The first version worked out style groups
  with substrings and LINQ on every call, and it was no faster than the calls it saved. Caching the groups and
  counting styles per group made each check a lookup.

  Measuring this needs care. On a busy Mac, wall time at 6× throttling varied 11–17 s between runs. Compare
  alternating runs without throttling (renderer CPU time is steadier), and check the pages look the same. The gallery
  tour screenshots of both builds differed only in clocks, random values and video frames.

## Tried and dropped

- **AOT** (`RunAOTCompilation`). Pages open about twice as fast (0.8–0.9 s), but the runtime is 15 MB and startup is
  32 s, against 16 s with the interpreter. Revisit only if the engine caches compiled wasm (see "Next").
- **V8 Liftoff** (`"v8ExtraFlags": "--liftoff"` in `appinfo.json`, which webOS honours). It compiles the runtime in
  1.9 s instead of 5.6 s, but the interpreter then runs slower. On the invariant build startup got worse (10.3 s
  against 9.6 s), and pages slowed by 100–300 ms.
- **Animated splash indicators:** see above.

## Gotchas

- Building AOT and then non-AOT into the same `obj` leaves an app that dies at start with `OutOfMemoryException`
  (`MONO interpreter: NIY encountered in method System.OutOfMemoryException:.ctor`). Fix it with
  `rm -rf obj/Release`.
- Chromium 79 can't animate the `translate` property MAUI Web's page transitions use, so webOS 6 gets a fade and no
  slide.
- `tests/browser/smoke.mjs` already fails 8 checks before these changes. It predates the merged gallery (flyout
  labels, Maps, ControlTemplate, theme) and needs updating.

## Next, in order

1. **Measure caching.** `measure` is the most expensive DOM call: 207 calls cost 475–525 ms of JavaScript at 6×
   throttling, a third of all DOM time, and each one forces a layout. Ideas:
   - measure detached subtrees once, not once per label;
   - measure plain labels with `measureText` (canvas) when their text has no wrapping or spans;
   - cache by text, font and constraint.
2. **Fewer `listen` calls.** About 4.6 per view (1,007 at startup). Subscribe lazily, when a gesture recognizer or a
   focus-dependent visual state needs the event, or use one delegated listener per event type at the window.
3. **Batch DOM calls.** Queue style, attribute and class changes in .NET and send them in one call per frame (a packed
   string or `MemoryView`). It crosses the boundary once instead of hundreds of times. This is bigger work: reads
   (`measure`, `getPropString`) have to flush the queue first.
4. **Startup work in `builder.Build()`** (about 1.8 s on the TV). Profile which services and initializers run, and
   make the registrations lazy.
5. **Cache compiled wasm.** Check whether the TV caches compiled WebAssembly for an app loaded from an `http(s)` URL
   (Chromium's wasm code cache needs streaming compilation over HTTP). If it does, a hosted app, or a local server in
   a webOS JS service, would skip the 3–5 s compile after the first launch, and AOT might become worth it.
6. **Smaller runtime.** Try `-Oz` linking (`EmccLinkOptimizationFlag`), and check what else links into
   `dotnet.native.wasm` that a TV app doesn't use.
7. **Page slide transitions on old engines:** `transform` instead of `translate` where `translate` isn't supported.
8. **Perf tests.** Turn the scratchpad scripts into `tests/perf` tools with a budget: DOM calls per view, startup
   marks, frame times.
