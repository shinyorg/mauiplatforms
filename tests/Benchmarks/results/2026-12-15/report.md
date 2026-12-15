# Startup and runtime benchmark

Results of `tests/Benchmarks/bench.py` in `results/2026-12-15`. Method and caveats: tests/Benchmarks/readme.md.

Measured 2026-12-15 08:51 to 2026-12-15 09:10 on this machine.

## iOS simulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | 1,422 (1,382–1,544) | – | 20 | 0 | 0 |
| Skia | 1,380 (1,368–1,468) | 3% less | 20 | 0 | 0 |
| Impeller | 1,408 (1,385–1,734) | 1% less | 20 | 0 | 0 |
| Maui.Graphics | **1,328 (1,316–1,404)** | 7% less | 20 | 0 | 0 |

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 1,190 | 1,221 | 1,271 | 1,422 | 30 | 152 |
| Skia | 1,234 | 1,292 | 1,325 | 1,380 | 58 | 56 |
| Impeller | 1,229 | 1,299 | 1,326 | 1,408 | 71 | 81 |
| Maui.Graphics | 1,185 | 1,235 | 1,262 | 1,328 | 51 | 64 |

### Size

| Build | Size |
|---|---|
| .NET MAUI native | 67.7 MB |
| Skia | 87.7 MB |
| Impeller | 82.1 MB |
| Maui.Graphics | 77.4 MB |

Size of the simulator .app (Release, trimmed with MtouchLink=Full).

### Memory

Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android. Managed: GC.GetTotalMemory.

| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |
|---|---|---|---|---|
| .NET MAUI native | 50.8 MB | 4.5 MB | 105.5 MB | 47.7 MB |
| Skia | 33.1 MB | 4.2 MB | 71.2 MB | 49.8 MB |
| Impeller | 78.8 MB | 18.1 MB | 104.6 MB | 65.3 MB |
| Maui.Graphics | 120.3 MB | 10.8 MB | 201.3 MB | 75.9 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 89 (88–89) |
| Skia | 10 (10–10) |
| Impeller | 10 (10–10) |
| Maui.Graphics | 13 (13–13) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.7 | 16.7 | 17.3 | 17.3 | 17.3 | 0 |
| .NET MAUI native | CollectionView, 1000 items | 16.7 | 16.7 | 16.7 | 32.7 | 33.4 | 3 |
| Skia | ScrollView, 200 rows | 16.7 | 16.7 | 18.6 | 20.9 | 27.4 | 1 |
| Skia | CollectionView, 1000 items | 16.7 | 16.7 | 17.3 | 18.6 | 21.2 | 0 |
| Impeller | ScrollView, 200 rows | 16.7 | 16.7 | 18.5 | 20.8 | 38.4 | 1 |
| Impeller | CollectionView, 1000 items | 16.7 | 16.7 | 17.3 | 19.7 | 36.4 | 1 |
| Maui.Graphics | ScrollView, 200 rows | 16.7 | 16.7 | 16.7 | 19.0 | 33.4 | 2 |
| Maui.Graphics | CollectionView, 1000 items | 16.7 | 16.7 | 16.7 | 16.8 | 33.4 | 1 |

## Android emulator

### First frame

Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs (10 runs × 2 sets; the first set after the install is discarded).

| Build | First frame | Against .NET MAUI native | Runs | Failed launches | Failed full runs |
|---|---|---|---|---|---|
| .NET MAUI native | 253 (235–282) | – | 20 | 0 | 0 |
| Skia | **222 (201–268)** | 12% less | 20 | 0 | 0 |
| Impeller | 463 (439–501) | 83% more | 20 | 0 | 0 |
| Maui.Graphics | 237 (218–277) | 6% less | 20 | 0 | 0 |

`am start -W` TotalTime (the OS's own launch time), median ms: .NET MAUI native 253, Skia 231, Impeller 470, Maui.Graphics 241.

### Where the time goes

Median ms from the OS process start.

| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |
|---|---|---|---|---|---|---|
| .NET MAUI native | 58 | 73 | 141 | 253 | 14 | 111 |
| Skia | 73 | 97 | 116 | 222 | 24 | 107 |
| Impeller | 77 | 129 | 146 | 463 | 53 | 319 |
| Maui.Graphics | 76 | 104 | 126 | 237 | 28 | 109 |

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
| .NET MAUI native | 213.6 MB | 4.8 MB | 315.6 MB | 22.8 MB |
| Skia | 229.1 MB | 4.4 MB | 290.2 MB | 24.6 MB |
| Impeller | 240.7 MB | 8.9 MB | 310.5 MB | 25.6 MB |
| Maui.Graphics | 245.9 MB | 21.6 MB | 319.0 MB | 38.9 MB |

### Navigation

Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).

| Build | Push to first frame |
|---|---|
| .NET MAUI native | 30 (30–33) |
| Skia | 10 (10–12) |
| Impeller | 11 (10–12) |
| Maui.Graphics | 11 (6–12) |

### Scrolling

Scrolled one step per display frame for 240 frames, timed with the platform's display clock (Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames longer than 1.5× the idle refresh interval.

| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |
|---|---|---|---|---|---|---|---|
| .NET MAUI native | ScrollView, 200 rows | 16.5 | 16.6 | 18.5 | 19.4 | 19.7 | 0 |
| .NET MAUI native | CollectionView, 1000 items | 16.6 | 16.6 | 18.6 | 21.3 | 34.3 | 2 |
| Skia | ScrollView, 200 rows | 16.7 | 16.6 | 18.3 | 19.7 | 38.0 | 1 |
| Skia | CollectionView, 1000 items | 16.6 | 16.7 | 19.1 | 20.9 | 30.3 | 1 |
| Impeller | ScrollView, 200 rows | 16.6 | 16.6 | 19.4 | 20.1 | 46.8 | 1 |
| Impeller | CollectionView, 1000 items | 16.7 | 16.7 | 19.8 | 22.2 | 37.3 | 1 |
| Maui.Graphics | ScrollView, 200 rows | 16.6 | 24.3 | 29.6 | 38.1 | 59.5 | 100 |
| Maui.Graphics | CollectionView, 1000 items | 16.7 | 16.6 | 20.0 | 21.1 | 38.1 | 1 |
