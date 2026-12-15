# Startup and runtime benchmark

Repeatable numbers for the drawn backends against .NET MAUI native, with the metrics of the telepathy drawn-backends
report (davidortinau/telepathy, `docs/drawn-backends-benchmark-report.md` and `docs/startup-benchmark.md`), plus memory,
navigation and scrolling. One small app, the same source on every head, so the numbers compare the backends and not the
apps.

```sh
python3 tests/Benchmarks/bench.py --platform ios-sim     # native, skia, impeller, graphics on a dedicated simulator
python3 tests/Benchmarks/bench.py --platform android     # on a dedicated headless emulator (or --device <serial>)
python3 tests/Benchmarks/bench.py --platform web         # dom, skia, impeller, graphics in headless Chrome
python3 tests/Benchmarks/bench.py --platform macos       # drawn AppKit heads and the Mac Catalyst native head (windows open)
python3 tests/Benchmarks/report.py tests/Benchmarks/results/<date>   # writes report.md there
```

Options: `--heads skia,native`, `--runs 10`, `--sets 3` (the first is discarded), `--full 3` (runs of the navigation,
scroll and memory tests), `--out <folder>`, `--no-build` (reuse the last build of each head). Results are one JSON file
per head (every run, raw) in `results/<date>/<platform>/`. Builds go to `results/.work/` (not committed).

## The app

`Bench.Shared` is compiled into every head (`Bench.props`); the head only says which backend hosts it. It starts like a
typical MAUI app: a Shell with a flyout, opening on a page close to the telepathy main page (a header, a horizontal row
of project cards with progress bars, a chart drawn in a GraphicsView, 14 task rows with check boxes and tag pills, a
floating button). All UI is C#, no XAML, so every head inflates it the same way.

| Head | Project | Platforms |
|---|---|---|
| .NET MAUI native | `Heads/Bench.Native` (UseMaui) | Android, iOS, Mac Catalyst |
| Skia, Impeller, Maui.Graphics | `Heads/Bench.<Backend>.<Platform>` | iOS, Android, macOS (AppKit), Web |
| DOM (the web's reference) | `Heads/Bench.Dom.Web` (Platform.Maui.Web) | Web |

## What is measured

**Startup marks** (`BenchTrace`), in ms from the **OS process start**, so the time before managed code (loader, runtime
start) is included, as in the telepathy benchmark. The process start comes from `sysctl(KERN_PROC_PID)` on Apple
platforms, `Process.StartRequestedElapsedRealtime` (API 33+) on Android, and `performance.now()` (navigation start, so
the download is included) in a browser.

| Mark | Where |
|---|---|
| `main` (first managed code) | `Main` on iOS, macOS and the web; the `Application` constructor (static constructor in the drawn heads) on Android |
| `create-maui-app` / `maui-app-built` | around `MauiApp.CreateBuilder()` … `Build()` |
| `mainpage-ctor` | the main page's constructor |
| `first-frame` | the main page's first `SizeChanged` with a width, plus one dispatcher turn (the telepathy definition) |

Derived as in the report: builder time (first managed code to MauiApp built) and constructor to first frame. On Android
`am start -W` TotalTime is recorded too.

**Cold launches.** Each head is installed, launched once (warm-up, not counted), then launched `sets × runs` times, each
time from a stopped process; the first set is discarded. The app is never uninstalled between runs and its data is not
cleared. On Android the screen is woken and the keyguard dismissed before each launch, and `svc power stayon` keeps the
emulator awake (the telepathy report found a sleeping screen skews Impeller by ~370 ms).

**Full runs** (`BENCH_MODE=full`) add, after startup:

- **Memory** at the first frame and after the tests: the physical footprint (task_info `phys_footprint`, what Xcode and
  the OS's memory limit use) on Apple platforms, VmRSS on Android, Chrome's JS heap in a browser, and the managed heap
  everywhere.
- **Navigation**: 10 warm pushes of a form page (one untimed first), push to the page's first sized layout plus a
  dispatcher turn.
- **Scrolling**: a ScrollView with 200 rows (14 px per frame) and a CollectionView with 1000 items (one item per
  frame), 240 frames each, timed with the platform's display clock (Choreographer, CADisplayLink, the screen's display
  link on macOS, requestAnimationFrame). A frame the UI thread is late for comes late, so the intervals are the frame
  times; dropped frames are those longer than 1.5× the idle refresh interval measured first.
- **Frame cost while scrolling** (drawn heads): what each of those frames cost, from the backend's own frame
  statistics, p50 and p95 in ms. Scene is the scene's render on the UI thread; Host the host's whole frame (render,
  GPU submit, present); Work the host's frame without its present; Present the wait in it. On Android
  `eglSwapBuffers` and `unlockCanvasAndPost` block for a free buffer when the host is ahead of the display, so a
  vsync-paced host shows up to a refresh interval there: idle time, not cost. The display clock caps every build at
  the refresh rate; this shows how much of each frame was used.

**Backend switches.** `--env NAME=VALUE` (repeatable) passes a backend's switch to the app: an environment variable on
Apple platforms and the desktop, an intent extra the Android heads turn into one. For instance
`--env SKIA_PICTURE_CACHE=0` turns Skia's picture cache off for an A/B run; the switches are listed in each backend's
`RenderDebug` (`SKIA_`, `IMPELLER_`, `MG_` prefixes).

## Caveats

- **Simulators and emulators are not phones.** Absolute numbers are much larger than on a device (the iOS simulator
  spends ~1.4 s before `Main` starting CoreCLR); compare builds with each other on the same target, and use a phone
  (`--device` on Android; iOS devices are not scripted yet) for numbers to quote.
- iOS simulator builds are trimmed (`MtouchLink=Full` in `Bench.props`): an untrimmed simulator Release build puts
  every framework assembly in one ~370 MB ReadyToRun image, whose load swamps everything else.
- The iOS 27 simulator's PosterBoard crashes over and over on a headless boot, each time with a macOS crash report.
  `bench.py` uses its own simulator ("Bench iPhone 18 Pro"), turns PosterBoard off in it, stops if the simulator writes
  crash reports, and shuts it down at the end.
- Headless Chrome paces requestAnimationFrame itself, so web frame times show main-thread stalls, not compositor work.
- On macOS the native head is Mac Catalyst (UIKit), the drawn heads AppKit: same window size, different toolkits.
