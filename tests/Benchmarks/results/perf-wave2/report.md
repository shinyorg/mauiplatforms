# Startup and runtime benchmark

Results of `tests/Benchmarks/bench.py` in `results/perf-wave2`. Method and caveats: tests/Benchmarks/readme.md.

Measured 2026-12-15 12:35 to 2026-12-15 13:35 on this machine.

## iOS simulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | 1,575 (1,471–1,857) | – | 20 | 0 | 0 |
| Skia | 1,602 (1,549–1,914) | 2% more | 20 | 0 | 0 |
| Impeller | 1,549 (1,507–1,802) | 2% less | 20 | 0 | 0 |
| Maui.Graphics | **1,484 (1,373–1,834)** | 6% less | 20 | 0 | 0 |

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 1,321 | 1,353 | 1,406 | 1,575 | 32 | 168 |
| Skia | 1,426 | 1,497 | 1,537 | 1,602 | 69 | 62 |
| Impeller | 1,373 | 1,450 | 1,482 | 1,549 | 78 | 70 |
| Maui.Graphics | 1,348 | 1,404 | 1,436 | 1,484 | 55 | 51 |

### Size

| Build | Size |
|---|---|
| .NET MAUI native | 67.7 MB |
| Skia | 87.8 MB |
| Impeller | 82.1 MB |
| Maui.Graphics | 77.5 MB |

Size of the simulator .app (Release, trimmed with MtouchLink=Full).

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| .NET MAUI native | 50.6 MB | 4.5 MB | 103.6 MB | 47.6 MB |
| Skia | 33.0 MB | 4.1 MB | 65.6 MB | 42.7 MB |
| Impeller | 26.8 MB | 4.7 MB | 56.1 MB | 45.0 MB |
| Maui.Graphics | 38.1 MB | 4.8 MB | 89.8 MB | 42.4 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 86 (78–89) |
| Skia | 11 (10–12) |
| Impeller | 11 (11–12) |
| Maui.Graphics | 13 (13–13) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.7 | 16.7 | 16.7 | 16.8 | 17.1 | 0 |
| .NET MAUI native | CollectionView, 1000 items | 16.7 | 16.7 | 16.7 | 32.8 | 33.4 | 3 |
| Skia | ScrollView, 200 rows | 16.7 | 16.7 | 17.6 | 18.2 | 18.9 | 0 |
| Skia | CollectionView, 1000 items | 16.7 | 16.7 | 17.4 | 18.4 | 20.4 | 0 |
| Impeller | ScrollView, 200 rows | 16.7 | 16.7 | 17.5 | 18.1 | 32.5 | 1 |
| Impeller | CollectionView, 1000 items | 16.7 | 16.7 | 17.6 | 18.6 | 31.5 | 1 |
| Maui.Graphics | ScrollView, 200 rows | 16.7 | 16.7 | 16.7 | 16.8 | 33.1 | 1 |
| Maui.Graphics | CollectionView, 1000 items | 16.7 | 16.7 | 16.7 | 16.7 | 33.0 | 1 |

### Frame cost while scrolling

What each frame cost to make, from the drawn backend's own frame statistics (the display clock above caps every build at the refresh rate; this shows how much of each frame was used): Scene is the UI thread's render of the scene, Host the host's whole frame (render, GPU submit, present), Work the host's frame without its present, and Present the wait in it (Android's eglSwapBuffers or unlockCanvasAndPost block for a free buffer when the host is ahead of the display: idle time, not cost). Median over the full runs of each run's p50 / p95, ms. The native build draws in the OS and has no entry.

| Build | List | Scene p50 | Scene p95 | Host p50 | Host p95 | Work p50 | Work p95 | Present p50 |
|---|---|---|---|---|---|---|---|---|
| Skia | ScrollView, 200 rows | 0.54 | 0.73 | 2.03 | 2.55 | 2.03 | 2.55 | 0.00 |
| Skia | CollectionView, 1000 items | 0.37 | 0.62 | 1.24 | 1.84 | 1.24 | 1.84 | 0.00 |
| Impeller | ScrollView, 200 rows | 0.25 | 0.45 | 1.58 | 2.44 | 1.58 | 2.44 | 0.00 |
| Impeller | CollectionView, 1000 items | 0.29 | 0.42 | 1.56 | 2.22 | 1.56 | 2.22 | 0.00 |
| Maui.Graphics | ScrollView, 200 rows | 0.09 | 0.11 | 0.36 | 0.43 | 0.36 | 0.43 | 0.00 |
| Maui.Graphics | CollectionView, 1000 items | 0.05 | 0.09 | 0.24 | 0.46 | 0.24 | 0.46 | 0.00 |

## Android emulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | 256 (242–273) | – | 20 | 0 | 0 |
| Skia | **211 (201–225)** | 18% less | 20 | 0 | 0 |
| Impeller | 361 (352–374) | 41% more | 20 | 0 | 0 |
| Maui.Graphics | 224 (204–317) | 12% less | 20 | 0 | 0 |

`am start -W` TotalTime (the OS's own launch time), median ms: .NET MAUI native 256, Skia 214, Impeller 366, Maui.Graphics 228.

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 56 | 70 | 144 | 256 | 14 | 111 |
| Skia | 69 | 91 | 110 | 211 | 23 | 101 |
| Impeller | 73 | 133 | 153 | 361 | 59 | 208 |
| Maui.Graphics | 70 | 97 | 119 | 224 | 27 | 104 |

### Size

| Build | Size |
|---|---|
| .NET MAUI native | 26.4 MB |
| Skia | 39.3 MB |
| Impeller | 35.9 MB |
| Maui.Graphics | 30.4 MB |

Size of the signed APK.

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| .NET MAUI native | 214.8 MB | 4.8 MB | 315.3 MB | 22.9 MB |
| Skia | 230.5 MB | 4.4 MB | 288.6 MB | 24.4 MB |
| Impeller | 237.0 MB | 6.6 MB | 291.9 MB | 24.5 MB |
| Maui.Graphics | 230.9 MB | 12.2 MB | 292.3 MB | 26.4 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 30 (28–30) |
| Skia | 11 (10–12) |
| Impeller | 11 (10–13) |
| Maui.Graphics | 11 (10–11) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.7 | 16.7 | 18.5 | 19.0 | 19.5 | 0 |
| .NET MAUI native | CollectionView, 1000 items | 16.6 | 16.7 | 18.7 | 19.7 | 35.2 | 2 |
| Skia | ScrollView, 200 rows | 16.7 | 16.7 | 18.8 | 19.7 | 34.4 | 1 |
| Skia | CollectionView, 1000 items | 16.7 | 16.6 | 18.9 | 20.6 | 27.5 | 1 |
| Impeller | ScrollView, 200 rows | 16.6 | 16.7 | 19.1 | 19.7 | 41.9 | 1 |
| Impeller | CollectionView, 1000 items | 16.5 | 16.6 | 19.2 | 20.5 | 33.4 | 1 |
| Maui.Graphics | ScrollView, 200 rows | 16.7 | 16.7 | 19.1 | 24.4 | 30.0 | 2 |
| Maui.Graphics | CollectionView, 1000 items | 16.6 | 16.7 | 18.9 | 24.9 | 28.2 | 2 |

### Frame cost while scrolling

What each frame cost to make, from the drawn backend's own frame statistics (the display clock above caps every build at the refresh rate; this shows how much of each frame was used): Scene is the UI thread's render of the scene, Host the host's whole frame (render, GPU submit, present), Work the host's frame without its present, and Present the wait in it (Android's eglSwapBuffers or unlockCanvasAndPost block for a free buffer when the host is ahead of the display: idle time, not cost). Median over the full runs of each run's p50 / p95, ms. The native build draws in the OS and has no entry.

| Build | List | Scene p50 | Scene p95 | Host p50 | Host p95 | Work p50 | Work p95 | Present p50 |
|---|---|---|---|---|---|---|---|---|
| Skia | ScrollView, 200 rows | 0.31 | 0.56 | 16.51 | 18.45 | 1.78 | 2.88 | 14.80 |
| Skia | CollectionView, 1000 items | 0.23 | 0.58 | 2.25 | 4.09 | 1.52 | 2.40 | 0.69 |
| Impeller | ScrollView, 200 rows | 0.16 | 0.37 | 16.40 | 18.22 | 1.81 | 2.68 | 14.54 |
| Impeller | CollectionView, 1000 items | 0.20 | 0.41 | 2.43 | 4.75 | 1.83 | 3.08 | 0.58 |
| Maui.Graphics | ScrollView, 200 rows | 0.11 | 0.18 | 0.93 | 1.89 | 0.67 | 1.53 | 0.20 |
| Maui.Graphics | CollectionView, 1000 items | 0.06 | 0.10 | 1.08 | 1.56 | 0.93 | 1.35 | 0.14 |
