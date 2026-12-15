# Startup and runtime benchmark

Results of `tests/Benchmarks/bench.py` in `tests/Benchmarks/results/impeller-natives-p44bab604`. Method and caveats: tests/Benchmarks/readme.md.

Measured 2026-12-15 17:08 to 2026-12-15 17:10 on this machine.

## Android emulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | **268 (249–293)** | – | 20 | 0 | 0 |
| Impeller | 364 (346–430) | 36% more | 20 | 0 | 0 |

`am start -W` TotalTime (the OS's own launch time), median ms: .NET MAUI native 266, Impeller 368.

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 57 | 72 | 153 | 268 | 15 | 113 |
| Impeller | 72 | 132 | 153 | 364 | 59 | 210 |

### Size

| Build | Size |
|---|---|
| .NET MAUI native | 26.4 MB |
| Impeller | 36.0 MB |

Size of the signed APK.

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| .NET MAUI native | 215.1 MB | 4.8 MB | 316.0 MB | 22.9 MB |
| Impeller | 237.1 MB | 6.6 MB | 292.2 MB | 24.6 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 30 (30–31) |
| Impeller | 11 (9–12) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.7 | 16.7 | 18.8 | 19.4 | 33.1 | 1 |
| .NET MAUI native | CollectionView, 1000 items | 16.7 | 16.7 | 18.9 | 20.3 | 35.1 | 2 |
| Impeller | ScrollView, 200 rows | 16.7 | 16.6 | 19.3 | 22.1 | 28.3 | 1 |
| Impeller | CollectionView, 1000 items | 16.6 | 16.6 | 19.0 | 21.1 | 29.2 | 2 |

### Frame cost while scrolling

What each frame cost to make, from the drawn backend's own frame statistics (the display clock above caps every build at the refresh rate; this shows how much of each frame was used): Scene is the UI thread's render of the scene, Host the host's whole frame (render, GPU submit, present), Work the host's frame without its present, and Present the wait in it (Android's eglSwapBuffers or unlockCanvasAndPost block for a free buffer when the host is ahead of the display: idle time, not cost). Median over the full runs of each run's p50 / p95, ms. The native build draws in the OS and has no entry.

| Build | List | Scene p50 | Scene p95 | Host p50 | Host p95 | Work p50 | Work p95 | Present p50 |
|---|---|---|---|---|---|---|---|---|
| Impeller | ScrollView, 200 rows | 0.15 | 0.28 | 1.86 | 3.50 | 1.41 | 2.67 | 0.39 |
| Impeller | CollectionView, 1000 items | 0.16 | 0.29 | 1.80 | 2.97 | 1.32 | 2.31 | 0.48 |
