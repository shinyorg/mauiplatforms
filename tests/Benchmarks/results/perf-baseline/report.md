# Startup and runtime benchmark

Results of `tests/Benchmarks/bench.py` in `results/perf-baseline`. Method and caveats: tests/Benchmarks/readme.md.

Measured 2026-12-15 11:49 to 2026-12-15 11:53 on this machine.

## Android emulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 1 sets; the first set after the install is discarded).

| Build | First frame | Against – | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| Skia | **213 (202–226)** | – | 10 | 0 | 0 |
| Impeller | 445 (441–462) | – | 10 | 0 | 0 |
| Maui.Graphics | 218 (209–338) | – | 10 | 0 | 0 |

`am start -W` TotalTime (the OS's own launch time), median ms: Skia 218, Impeller 451, Maui.Graphics 224.

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| Skia | 66 | 89 | 107 | 213 | 23 | 104 |
| Impeller | 73 | 123 | 141 | 445 | 51 | 306 |
| Maui.Graphics | 71 | 96 | 117 | 218 | 25 | 102 |

### Size

| Build | Size |
|---|---|
| Skia | 39.3 MB |
| Impeller | 35.9 MB |
| Maui.Graphics | 30.3 MB |

Size of the signed APK.

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| Skia | 229.6 MB | 4.4 MB | 290.5 MB | 24.5 MB |
| Impeller | 241.1 MB | 8.9 MB | 303.4 MB | 30.5 MB |
| Maui.Graphics | 246.0 MB | 21.6 MB | 319.2 MB | 45.1 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| Skia | 13 (10–13) |
| Impeller | 12 (11–12) |
| Maui.Graphics | 9 (6–9) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| Skia | ScrollView, 200 rows | 16.7 | 16.7 | 18.8 | 19.9 | 31.6 | 1 |
| Skia | CollectionView, 1000 items | 16.6 | 16.6 | 18.9 | 20.4 | 31.4 | 1 |
| Impeller | ScrollView, 200 rows | 16.6 | 16.7 | 18.9 | 19.6 | 28.3 | 1 |
| Impeller | CollectionView, 1000 items | 16.6 | 16.7 | 19.0 | 21.0 | 28.3 | 2 |
| Maui.Graphics | ScrollView, 200 rows | 16.6 | 23.6 | 29.5 | 33.6 | 53.2 | 83 |
| Maui.Graphics | CollectionView, 1000 items | 16.6 | 16.7 | 19.5 | 21.5 | 40.5 | 2 |

### Frame cost while scrolling

What each frame cost to make, from the drawn backend's own frame statistics (the display clock above caps every build at the refresh rate; this shows how much of each frame was used): Scene is the UI thread's render of the scene, Host the host's whole frame (render, GPU submit, present), Work the host's frame without its present, and Present the wait in it (Android's eglSwapBuffers or unlockCanvasAndPost block for a free buffer when the host is ahead of the display: idle time, not cost). Median over the full runs of each run's p50 / p95, ms. The native build draws in the OS and has no entry.

| Build | List | Scene p50 | Scene p95 | Host p50 | Host p95 | Work p50 | Work p95 | Present p50 |
|---|---|---|---|---|---|---|---|---|
| Skia | ScrollView, 200 rows | 2.20 | 2.67 | 3.80 | 4.63 | – | – | – |
| Skia | CollectionView, 1000 items | 0.30 | 0.72 | 2.14 | 4.69 | – | – | – |
| Impeller | ScrollView, 200 rows | 2.82 | 3.22 | 4.20 | 4.88 | – | – | – |
| Impeller | CollectionView, 1000 items | 0.21 | 0.45 | 1.58 | 2.45 | – | – | – |
| Maui.Graphics | ScrollView, 200 rows | 1.75 | 4.39 | 23.31 | 28.98 | – | – | – |
| Maui.Graphics | CollectionView, 1000 items | 0.15 | 0.49 | 2.46 | 4.87 | – | – | – |
