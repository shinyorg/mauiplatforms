# Startup and runtime benchmark

Results of `tests/Benchmarks/bench.py` in `results/2026-12-14`. Method and caveats: tests/Benchmarks/readme.md.

Measured 2026-12-14 23:21 to 2026-12-15 00:33 on this machine.

## iOS simulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | 1,432 (1,409–1,703) | – | 20 | 0 | 0 |
| Skia | 1,440 (1,411–1,502) | 1% more | 20 | 0 | 0 |
| Impeller | 1,437 (1,405–1,520) | 0% more | 20 | 0 | 0 |
| Maui.Graphics | **1,326 (1,304–1,350)** | 7% less | 20 | 0 | 0 |

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 1,194 | 1,224 | 1,273 | 1,432 | 30 | 158 |
| Skia | 1,285 | 1,346 | 1,382 | 1,440 | 59 | 57 |
| Impeller | 1,260 | 1,330 | 1,359 | 1,437 | 70 | 79 |
| Maui.Graphics | 1,184 | 1,233 | 1,261 | 1,326 | 50 | 64 |

### Size

| Build | Size |
|---|---|
| .NET MAUI native | 67.7 MB |
| Skia | 87.7 MB |
| Impeller | 82.0 MB |
| Maui.Graphics | 77.4 MB |

Size of the simulator .app (Release, trimmed with MtouchLink=Full).

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| .NET MAUI native | 50.9 MB | 4.5 MB | 104.6 MB | 47.5 MB |
| Skia | 33.3 MB | 4.2 MB | 70.7 MB | 48.2 MB |
| Impeller | 56.4 MB | 2.8 MB | 104.8 MB | 65.3 MB |
| Maui.Graphics | 120.5 MB | 10.8 MB | 200.2 MB | 77.3 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 76 (72–88) |
| Skia | 11 (9–11) |
| Impeller | 10 (10–10) |
| Maui.Graphics | 11 (11–11) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.7 | 16.7 | 17.3 | 17.3 | 17.3 | 0 |
| .NET MAUI native | CollectionView, 1000 items | 16.7 | 16.7 | 16.7 | 32.7 | 33.4 | 3 |
| Skia | ScrollView, 200 rows | 16.7 | 16.6 | 18.4 | 20.6 | 25.9 | 1 |
| Skia | CollectionView, 1000 items | 16.7 | 16.7 | 17.4 | 19.0 | 21.3 | 0 |
| Impeller | ScrollView, 200 rows | 16.7 | 16.7 | 18.5 | 21.2 | 39.6 | 1 |
| Impeller | CollectionView, 1000 items | 16.7 | 16.7 | 17.6 | 20.4 | 30.2 | 1 |
| Maui.Graphics | ScrollView, 200 rows | 16.7 | 16.7 | 16.8 | 18.3 | 31.8 | 1 |
| Maui.Graphics | CollectionView, 1000 items | 16.7 | 16.7 | 16.7 | 18.2 | 31.8 | 1 |

## Android emulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | 242 (232–257) | – | 20 | 0 | 0 |
| Skia | 227 (209–292) | 6% less | 20 | 0 | 0 |
| Impeller | 457 (437–787) | 89% more | 20 | 0 | 0 |
| Maui.Graphics | **223 (211–262)** | 8% less | 20 | 0 | 0 |

`am start -W` TotalTime (the OS's own launch time), median ms: .NET MAUI native 242, Skia 230, Impeller 460, Maui.Graphics 226.

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 56 | 70 | 139 | 242 | 14 | 104 |
| Skia | 71 | 95 | 116 | 227 | 23 | 109 |
| Impeller | 74 | 127 | 145 | 457 | 53 | 313 |
| Maui.Graphics | 67 | 94 | 118 | 223 | 27 | 103 |

### Size

| Build | Size |
|---|---|
| .NET MAUI native | 26.4 MB |
| Skia | 39.3 MB |
| Impeller | 35.9 MB |
| Maui.Graphics | 30.3 MB |

Size of the signed APK.

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| .NET MAUI native | 213.8 MB | 4.8 MB | 315.9 MB | 22.9 MB |
| Skia | 223.9 MB | 4.4 MB | 284.2 MB | 25.0 MB |
| Impeller | 235.4 MB | 8.9 MB | 295.3 MB | 29.4 MB |
| Maui.Graphics | 240.7 MB | 21.6 MB | 311.1 MB | 44.8 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 28 (27–29) |
| Skia | 11 (10–12) |
| Impeller | 12 (11–12) |
| Maui.Graphics | 6 (6–9) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.7 | 16.6 | 21.0 | 21.6 | 22.1 | 0 |
| .NET MAUI native | CollectionView, 1000 items | 16.6 | 16.6 | 20.4 | 23.0 | 34.0 | 2 |
| Skia | ScrollView, 200 rows | 16.7 | 16.7 | 18.7 | 20.8 | 30.9 | 1 |
| Skia | CollectionView, 1000 items | 16.6 | 16.6 | 18.4 | 19.5 | 24.9 | 0 |
| Impeller | ScrollView, 200 rows | 16.7 | 16.7 | 18.6 | 19.4 | 40.8 | 1 |
| Impeller | CollectionView, 1000 items | 16.7 | 16.7 | 18.9 | 19.8 | 29.8 | 1 |
| Maui.Graphics | ScrollView, 200 rows | 16.7 | 23.1 | 28.0 | 32.5 | 40.5 | 55 |
| Maui.Graphics | CollectionView, 1000 items | 16.5 | 16.7 | 19.1 | 20.3 | 32.4 | 1 |

## macOS (drawn: AppKit; native: Mac Catalyst)

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | **348 (303–420)** | – | 20 | 1 | 0 |
| Skia | 421 (407–498) | 21% more | 20 | 0 | 3 |
| Impeller | 455 (444–467) | 31% more | 20 | 0 | 3 |
| Maui.Graphics | 445 (433–454) | 28% more | 20 | 0 | 3 |

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 54 | 121 | 206 | 348 | 69 | 142 |
| Skia | 94 | 213 | 298 | 421 | 119 | 119 |
| Impeller | 114 | 225 | 304 | 455 | 110 | 151 |
| Maui.Graphics | 109 | 210 | 290 | 445 | 101 | 156 |

### Size

| Build | Size |
|---|---|
| .NET MAUI native | 67.9 MB |
| Skia | 152.3 MB |
| Impeller | 144.5 MB |
| Maui.Graphics | 136.6 MB |

Size of the .app.

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| .NET MAUI native | 68.1 MB | 4.6 MB | 150.2 MB | 49.0 MB |
| Skia | 289.6 MB | 8.8 MB | 209.5 MB | 31.2 MB |
| Impeller | 371.5 MB | 13.3 MB | 252.0 MB | 28.2 MB |
| Maui.Graphics | 205.8 MB | 13.5 MB | 280.0 MB | 32.7 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 73 (57–74) |
| Skia | 11 (10–11) |
| Impeller | 11 (11–11) |
| Maui.Graphics | 10 (7–10) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.7 | 16.7 | 16.7 | 16.7 | 16.7 | 0 |
| .NET MAUI native | CollectionView, 1000 items | 16.7 | 16.7 | 16.7 | 16.7 | 30.2 | 1 |
| Skia | ScrollView, 200 rows | – | – | – | – | – | – |
| Skia | CollectionView, 1000 items | – | – | – | – | – | – |
| Impeller | ScrollView, 200 rows | – | – | – | – | – | – |
| Impeller | CollectionView, 1000 items | – | – | – | – | – | – |
| Maui.Graphics | ScrollView, 200 rows | – | – | – | – | – | – |
| Maui.Graphics | CollectionView, 1000 items | – | – | – | – | – | – |

Notes: Skia: The first three full runs timed out waiting for display frames (display asleep); redone with --full-only, scrolling unavailable. Impeller: The first three full runs timed out waiting for display frames (display asleep); redone with --full-only, scrolling unavailable. Maui.Graphics: The first three full runs timed out waiting for display frames (display asleep); redone with --full-only, scrolling unavailable.

Errors in full runs: Impeller collection: no display frames (display asleep?); Impeller scroll: no display frames (display asleep?); Maui.Graphics collection: no display frames (display asleep?); Maui.Graphics scroll: no display frames (display asleep?); Skia collection: no display frames (display asleep?); Skia scroll: no display frames (display asleep?)

## Web (headless Chrome)

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against DOM (Platform.Maui.Web) | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| DOM (Platform.Maui.Web) | **282 (278–300)** | – | 20 | 0 | 0 |
| Skia | 435 (421–480) | 54% more | 20 | 0 | 0 |
| Impeller | 502 (498–529) | 78% more | 20 | 0 | 0 |
| Maui.Graphics | 323 (319–329) | 14% more | 20 | 0 | 0 |

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| DOM (Platform.Maui.Web) | 115 | 174 | 206 | 282 | 59 | 76 |
| Skia | 170 | 254 | 285 | 435 | 85 | 151 |
| Impeller | 154 | 367 | 396 | 502 | 213 | 106 |
| Maui.Graphics | 139 | 209 | 238 | 323 | 70 | 85 |

### Size

| Build | Size | Brotli |
|---|---|---|
| DOM (Platform.Maui.Web) | 23.3 MB | 5.3 MB |
| Skia | 37.8 MB | 8.7 MB |
| Impeller | 34.3 MB | 7.8 MB |
| Maui.Graphics | 31.7 MB | 7.0 MB |

Size of _framework (WebAssembly, assemblies, runtime); Brotli is what a static host serves.

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android; in a browser, Chrome's JS heap. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| DOM (Platform.Maui.Web) | 9.4 MB | 4.1 MB | – | 26.4 MB |
| Skia | 10.1 MB | 4.8 MB | – | 29.4 MB |
| Impeller | 9.8 MB | 4.5 MB | – | 41.7 MB |
| Maui.Graphics | 9.8 MB | 4.8 MB | – | 47.2 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| DOM (Platform.Maui.Web) | 12 (12–13) |
| Skia | 8 (8–9) |
| Impeller | 9 (8–9) |
| Maui.Graphics | 8 (7–9) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| DOM (Platform.Maui.Web) | ScrollView, 200 rows | 16.7 | 16.7 | 17.3 | 17.5 | 17.6 | 0 |
| DOM (Platform.Maui.Web) | CollectionView, 1000 items | 16.7 | 16.7 | 17.1 | 17.5 | 17.6 | 0 |
| Skia | ScrollView, 200 rows | 16.7 | 16.7 | 17.0 | 17.5 | 17.5 | 0 |
| Skia | CollectionView, 1000 items | 16.7 | 16.7 | 17.0 | 17.5 | 17.6 | 0 |
| Impeller | ScrollView, 200 rows | 16.7 | 16.7 | 17.1 | 17.4 | 17.5 | 0 |
| Impeller | CollectionView, 1000 items | 16.7 | 16.7 | 16.8 | 17.5 | 17.5 | 0 |
| Maui.Graphics | ScrollView, 200 rows | 16.7 | 16.7 | 17.1 | 17.3 | 25.1 | 1 |
| Maui.Graphics | CollectionView, 1000 items | 16.7 | 16.7 | 17.0 | 17.5 | 17.6 | 0 |
