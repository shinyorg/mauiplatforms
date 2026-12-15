#!/usr/bin/env python3
"""
Writes report.md for a results folder of bench.py (tests/Benchmarks/readme.md): the tables of the telepathy drawn-backends
report (first frame, against the native build, where the time goes, size) plus memory, navigation and scrolling.

  python3 tests/Benchmarks/report.py tests/Benchmarks/results/2026-12-15
"""
import glob, json, os, statistics, sys

ORDER = ["native", "dom", "skia", "impeller", "graphics"]
NAMES = {"native": ".NET MAUI native", "dom": "DOM (Platform.Maui.Web)", "skia": "Skia", "impeller": "Impeller", "graphics": "Maui.Graphics"}
PLATFORMS = {"ios-sim": "iOS simulator", "android": "Android emulator", "macos": "macOS (drawn: AppKit; native: Mac Catalyst)", "web": "Web (headless Chrome)"}


def med(values):
    values = [v for v in values if v is not None]
    return statistics.median(values) if values else None


def fmt(v, digits=0):
    return "–" if v is None else f"{v:,.{digits}f}"


def mb(v):
    return "–" if v is None else f"{v:,.1f} MB"


def spread(values):
    values = [v for v in values if v is not None]
    if not values:
        return "–"
    return f"{fmt(statistics.median(values))} ({fmt(min(values))}–{fmt(max(values))})"


def mark(run, name):
    return run.get("marks", {}).get(name)


def diff(run, a, b):
    x, y = mark(run, a), mark(run, b)
    return None if x is None or y is None else y - x


def load(folder):
    data = {}
    for f in sorted(glob.glob(os.path.join(folder, "*", "*.json"))):
        if f.endswith(".build.json"):
            continue
        with open(f) as h:
            r = json.load(h)
        data.setdefault(r["platform"], {})[r["head"]] = r
    return data


def section(platform, heads):
    out = [f"## {PLATFORMS.get(platform, platform)}", ""]
    order = [h for h in ORDER if h in heads]
    base = "native" if "native" in heads else "dom" if "dom" in heads else None
    first = {h: [mark(r, "first-frame") for r in heads[h]["startup"]] for h in order}
    best = min((med(v) for v in first.values() if med(v) is not None), default=None)

    out += ["### First frame", "",
            f"Cold start, OS process start to the main page's first frame, median ms (minimum–maximum) of the kept runs "
            f"({heads[order[0]]['runs']} runs × {heads[order[0]]['sets'] - 1} sets; the first set after the install is discarded).", "",
            "| Build | First frame | Against " + (NAMES[base] if base else "–") + " | Runs | Failed launches | Failed full runs |", "|---|---|---|---|---|---|"]
    for h in order:
        m = med(first[h])
        against = "–"
        if base and h != base and m is not None and med(first[base]):
            pct = (med(first[base]) - m) / med(first[base]) * 100
            against = f"{abs(pct):.0f}% {'less' if pct >= 0 else 'more'}"
        cell = spread(first[h])
        if m is not None and m == best:
            cell = f"**{cell}**"
        out.append(f"| {NAMES[h]} | {cell} | {against} | {len(first[h])} | {heads[h]['failures']} | {heads[h].get('fullFailures', 0)} |")
    if any("amTotalTime" in r for h in order for r in heads[h]["startup"]):
        out += ["", "`am start -W` TotalTime (the OS's own launch time), median ms: " +
                ", ".join(f"{NAMES[h]} {fmt(med([r.get('amTotalTime') for r in heads[h]['startup']]))}" for h in order) + "."]

    out += ["", "### Where the time goes", "", "Median ms from the OS process start.", "",
            "| Build | First managed code | MauiApp built | MainPage constructor | First frame | Builder (first code to MauiApp built) | Constructor to first frame |",
            "|---|---|---|---|---|---|---|"]
    for h in order:
        runs = heads[h]["startup"]
        out.append(f"| {NAMES[h]} | {fmt(med([mark(r, 'main') for r in runs]))} | {fmt(med([mark(r, 'maui-app-built') for r in runs]))} | "
                   f"{fmt(med([mark(r, 'mainpage-ctor') for r in runs]))} | {fmt(med(first[h]))} | "
                   f"{fmt(med([diff(r, 'main', 'maui-app-built') for r in runs]))} | {fmt(med([diff(r, 'mainpage-ctor', 'first-frame') for r in runs]))} |")

    out += ["", "### Size", "", "| Build | Size |" + (" Brotli |" if platform == "web" else ""), "|---|---|" + ("---|" if platform == "web" else "")]
    for h in order:
        s = heads[h]["size"]
        out.append(f"| {NAMES[h]} | {s['bytes'] / 1048576:.1f} MB |" + (f" {s.get('brotliBytes', 0) / 1048576:.1f} MB |" if platform == "web" else ""))
    what = {"ios-sim": "the simulator .app (Release, trimmed with MtouchLink=Full)", "android": "the signed APK", "macos": "the .app",
            "web": "_framework (WebAssembly, assemblies, runtime); Brotli is what a static host serves"}
    out += ["", f"Size of {what.get(platform, 'the build')}."]

    full = {h: heads[h]["full"] for h in order if heads[h]["full"]}
    if full:
        out += ["", "### Memory", "", "Median of the full runs. Process: the physical footprint on Apple platforms, the resident set on Android"
                + ("; in a browser, Chrome's JS heap" if platform == "web" else "") + ". Managed: GC.GetTotalMemory.", "",
                "| Build | Process at first frame | Managed at first frame | Process after the tests | Managed after the tests |", "|---|---|---|---|---|"]
        for h, runs in full.items():
            proc = [r["memory"].get("processMB") for r in runs]
            proc_after = [r.get("memoryAfter", {}).get("processMB") for r in runs]
            if platform == "web":
                proc = [r.get("browser", {}).get("jsHeapMB") for r in runs]
                proc_after = [None]
            out.append(f"| {NAMES[h]} | {mb(med(proc))} | {mb(med([r['memory'].get('managedMB') for r in runs]))} | "
                       f"{mb(med(proc_after))} | {mb(med([r.get('memoryAfter', {}).get('managedMB') for r in runs]))} |")

        out += ["", "### Navigation", "", "Warm push of a form page (entry, editor, switch, date picker, slider, six task rows) to its first sized "
                "layout plus a dispatcher turn: median ms of 10 pushes in each full run, then the median over the runs (minimum–maximum).", "",
                "| Build | Push to first frame |", "|---|---|"]
        for h, runs in full.items():
            out.append(f"| {NAMES[h]} | {spread([r.get('nav', {}).get('median') for r in runs])} |")

        out += ["", "### Scrolling", "", "Scrolled one step per display frame for 240 frames, timed with the platform's display clock "
                "(Choreographer, CADisplayLink, requestAnimationFrame): frame intervals in ms, median over the full runs. Dropped: frames "
                "longer than 1.5× the idle refresh interval.", "",
                "| Build | List | Refresh | p50 | p95 | p99 | Max | Dropped of 240 |", "|---|---|---|---|---|---|---|---|"]
        for h, runs in full.items():
            for key, label in (("scroll", "ScrollView, 200 rows"), ("collection", "CollectionView, 1000 items")):
                g = lambda k: med([r.get(key, {}).get(k) for r in runs])
                out.append(f"| {NAMES[h]} | {label} | {fmt(g('refresh'), 1)} | {fmt(g('p50'), 1)} | {fmt(g('p95'), 1)} | {fmt(g('p99'), 1)} | {fmt(g('max'), 1)} | {fmt(g('dropped'))} |")

        costed = {h: runs for h, runs in full.items() if any(r.get(k, {}).get("host") or r.get(k, {}).get("scene") for r in runs for k in ("scroll", "collection"))}
        if costed:
            out += ["", "### Frame cost while scrolling", "", "What each frame cost to make, from the drawn backend's own frame statistics "
                    "(the display clock above caps every build at the refresh rate; this shows how much of each frame was used): "
                    "Scene is the UI thread's render of the scene, Host the host's whole frame (render, GPU submit, present), "
                    "Work the host's frame without its present, and Present the wait in it (Android's eglSwapBuffers or "
                    "unlockCanvasAndPost block for a free buffer when the host is ahead of the display: idle time, not cost). "
                    "Median over the full runs of each run's p50 / p95, ms. The native build draws in the OS and has no entry.", "",
                    "| Build | List | Scene p50 | Scene p95 | Host p50 | Host p95 | Work p50 | Work p95 | Present p50 |", "|---|---|---|---|---|---|---|---|---|"]
            for h, runs in costed.items():
                for key, label in (("scroll", "ScrollView, 200 rows"), ("collection", "CollectionView, 1000 items")):
                    c = lambda part, k: med([r.get(key, {}).get(part, {}).get(k) for r in runs])
                    out.append(f"| {NAMES[h]} | {label} | {fmt(c('scene', 'p50'), 2)} | {fmt(c('scene', 'p95'), 2)} | {fmt(c('host', 'p50'), 2)} | {fmt(c('host', 'p95'), 2)} | {fmt(c('work', 'p50'), 2)} | {fmt(c('work', 'p95'), 2)} | {fmt(c('present', 'p50'), 2)} |")
    errors = [f"{NAMES[h]}: {r['error']}" for h in order for r in heads[h]["full"] if "error" in r]
    errors += [f"{NAMES[h]} {key}: {r[key]['error']}" for h in order for r in heads[h]["full"] for key in ("scroll", "collection") if "error" in r.get(key, {})]
    notes = [f"{NAMES[h]}: {heads[h]['note']}" for h in order if heads[h].get("note")]
    if notes:
        out += ["", "Notes: " + " ".join(notes)]
    if errors:
        out += ["", "Errors in full runs: " + "; ".join(sorted(set(errors)))]
    out.append("")
    return out


def main():
    folder = sys.argv[1]
    data = load(folder)
    lines = ["# Startup and runtime benchmark", "",
             f"Results of `tests/Benchmarks/bench.py` in `{os.path.relpath(folder)}`. Method and caveats: tests/Benchmarks/readme.md.", ""]
    dates = sorted(r["date"] for p in data.values() for r in p.values())
    if dates:
        lines += [f"Measured {dates[0][:16].replace('T', ' ')} to {dates[-1][:16].replace('T', ' ')} on this machine.", ""]
    for platform in ["ios-sim", "android", "macos", "web"]:
        if platform in data:
            lines += section(platform, data[platform])
    path = os.path.join(folder, "report.md")
    with open(path, "w") as f:
        f.write("\n".join(lines))
    print(path)


if __name__ == "__main__":
    main()
