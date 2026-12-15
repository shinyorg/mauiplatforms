#!/usr/bin/env python3
"""
The startup benchmark runner (tests/Benchmarks/readme.md).

Builds each head of the bench app (Release), measures its size, installs it, launches it once to warm up, then launches
it cold SETS x RUNS times. The first set after the install is discarded, as in the telepathy startup benchmark. Each
launch reports its marks (ms from the OS process start) through BENCH_OUT, stdout, logcat or the browser console. Then
FULL launches with BENCH_MODE=full add warm navigation, scrolling and memory.

  python3 tests/Benchmarks/bench.py --platform ios-sim --heads native,skia,impeller,graphics
  python3 tests/Benchmarks/bench.py --platform android --runs 10 --sets 3 --full 3
  python3 tests/Benchmarks/bench.py --platform web --heads dom,skia,impeller,graphics
  python3 tests/Benchmarks/report.py tests/Benchmarks/results/<date>

Platforms: ios-sim (a dedicated simulator, booted headless, PosterBoard turned off), android (a dedicated AVD, booted
with -no-window, or a device with --device), macos (the AppKit drawn heads and the Mac Catalyst native head: windows
open), web (headless Chrome for Testing, a fresh profile per launch).
"""
import argparse, datetime, glob, json, os, re, shutil, signal, statistics, subprocess, sys, tempfile, time

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
DOTNET = os.environ.get("DOTNET", "/usr/local/share/dotnet/dotnet" if os.path.exists("/usr/local/share/dotnet/dotnet") else "dotnet")
SDK = os.path.expanduser("~/Library/Android/sdk")
ADB = os.path.join(SDK, "platform-tools", "adb")
EMULATOR = os.path.join(SDK, "emulator", "emulator")
SIM_NAME = "Bench iPhone 18 Pro"
AVD_NAME = "bench_phone"
AVD_IMAGE = "system-images;android-37.0;google_apis_playstore;arm64-v8a"
SIM_SERVICES_OFF = ["com.apple.PosterBoard", "com.apple.intelligencetasksd"]
SIM_INSTALL_CRASHER = "AppIntentsLiveEntityService-"
CRASH_DIR = os.path.expanduser("~/Library/Logs/DiagnosticReports")
BACKENDS = {"native": "Native", "dom": "Dom", "skia": "Skia", "impeller": "Impeller", "graphics": "Graphics"}
BUNDLE = {"native": "org.shiny.bench.maui", "skia": "org.shiny.bench.skia", "impeller": "org.shiny.bench.impeller", "graphics": "org.shiny.bench.graphics"}


def log(*args):
    print(time.strftime("%H:%M:%S"), *args, flush=True)


def run(cmd, timeout=None, env=None, check=True, quiet=False):
    if not quiet:
        log("$", " ".join(cmd) if isinstance(cmd, list) else cmd)
    p = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout, env=env)
    if check and p.returncode != 0:
        raise RuntimeError(f"{cmd[0]} exited {p.returncode}: {(p.stdout + p.stderr)[-3000:]}")
    return p


def du(path):
    if os.path.isfile(path):
        return os.path.getsize(path)
    return sum(os.path.getsize(os.path.join(d, f)) for d, _, files in os.walk(path) for f in files if not os.path.islink(os.path.join(d, f)))


def project(head, platform):
    if head == "native":
        return os.path.join(HERE, "Heads", "Bench.Native", "Bench.Native.csproj")
    plat = {"ios-sim": "iOS", "android": "Android", "macos": "MacOS", "web": "Web"}[platform]
    name = f"Bench.{BACKENDS[head]}.{plat}"
    return os.path.join(HERE, "Heads", name, f"{name}.csproj")


# ── Building ────────────────────────────────────────────────────────────────────────────────────────────────────────

def build(head, platform, work):
    proj = project(head, platform)
    if platform == "ios-sim":
        args = [DOTNET, "build", proj, "-c", "Release"] + (["-f", "net11.0-ios"] if head == "native" else [])
        run(args, timeout=3600)
        apps = glob.glob(os.path.join(os.path.dirname(proj), "bin", "Release", "net11.0-ios", "iossimulator-arm64", "*.app"))
        return apps[0]
    if platform == "android":
        out = os.path.join(work, "apk", head)
        args = [DOTNET, "publish", proj, "-c", "Release", "-p:AndroidPackageFormat=apk", "-o", out] + (["-f", "net11.0-android"] if head == "native" else [])
        run(args, timeout=3600)
        return [a for a in glob.glob(os.path.join(out, "*.apk")) if a.endswith("-Signed.apk")][0]
    if platform == "macos":
        if head == "native":
            # One architecture: the RID folder then holds the final, signed app (with two, it's an intermediate).
            run([DOTNET, "build", proj, "-c", "Release", "-f", "net11.0-maccatalyst", "-r", "maccatalyst-arm64"], timeout=3600)
            return glob.glob(os.path.join(os.path.dirname(proj), "bin", "Release", "net11.0-maccatalyst", "maccatalyst-arm64", "*.app"))[0]
        run([DOTNET, "build", proj, "-c", "Release", "-r", "osx-arm64"], timeout=3600)
        return glob.glob(os.path.join(os.path.dirname(proj), "bin", "Release", "net11.0-macos", "osx-arm64", "*.app"))[0]
    out = os.path.join(work, "web", head)
    run([DOTNET, "publish", proj, "-c", "Release", "-o", out], timeout=3600)
    return os.path.join(out, "wwwroot")


def size_of(path, platform):
    if platform != "web":
        return {"bytes": du(path)}
    framework = os.path.join(path, "_framework")
    files = [os.path.join(framework, f) for f in os.listdir(framework)]
    raw = sum(os.path.getsize(f) for f in files if not f.endswith((".br", ".gz")))
    br = sum(os.path.getsize(f) for f in files if f.endswith(".br"))
    return {"bytes": raw, "brotliBytes": br}


# ── Crash guard (simulator processes show macOS crash reports) ──────────────────────────────────────────────────────

def crash_reports(coalition):
    found = []
    for f in glob.glob(os.path.join(CRASH_DIR, "*.ips")):
        try:
            with open(f, errors="ignore") as h:
                text = h.read(4000)
            if coalition in text:
                found.append(f)
        except OSError:
            pass
    return set(found)


# ── iOS simulator ───────────────────────────────────────────────────────────────────────────────────────────────────

class IosSim:
    def __init__(self):
        devices = json.loads(run(["xcrun", "simctl", "list", "devices", "-j"], quiet=True).stdout)["devices"]
        matches = [d for runtime, ds in devices.items() if "iOS" in runtime for d in ds if d["name"] == SIM_NAME and d["isAvailable"]]
        if matches:
            self.udid = matches[0]["udid"]
        else:
            runtimes = [r["identifier"] for r in json.loads(run(["xcrun", "simctl", "list", "runtimes", "-j"], quiet=True).stdout)["runtimes"] if r["platform"] == "iOS" and r["isAvailable"]]
            self.udid = run(["xcrun", "simctl", "create", SIM_NAME, "com.apple.CoreSimulator.SimDeviceType.iPhone-18-Pro", runtimes[-1]]).stdout.strip()
        self.coalition = f"com.apple.CoreSimulator.SimDevice.{self.udid}"

    def start(self):
        run(["xcrun", "simctl", "boot", self.udid], check=False)
        # PosterBoard (the lock screen's posters) and intelligencetasksd (Apple Intelligence) crash over and over on a
        # headless iOS 27 simulator, each time with a macOS crash report. Nothing here needs them.
        for label in SIM_SERVICES_OFF:
            run(["xcrun", "simctl", "spawn", self.udid, "launchctl", "disable", f"system/{label}"], check=False)
            run(["xcrun", "simctl", "spawn", self.udid, "launchctl", "bootout", f"system/{label}"], check=False)
        run(["xcrun", "simctl", "bootstatus", self.udid, "-b"], timeout=600, check=False)
        # A booting iOS 27 simulator also crashes AppIntentsLiveEntityService two or three times (an on-demand service,
        # not a launchd job that can be turned off); let the boot settle before counting.
        time.sleep(60)
        self.crashes = crash_reports(self.coalition)
        self.installs = 0

    def new_crashes(self):
        # A few more reports are the boot's stragglers; more than that is something crashing over and over. Installing
        # an app also crashes AppIntentsLiveEntityService once (it indexes the new app's intents), so it gets one more
        # per install.
        found = sorted(crash_reports(self.coalition) - self.crashes)
        per_install = [f for f in found if os.path.basename(f).startswith(SIM_INSTALL_CRASHER)]
        others = [f for f in found if not os.path.basename(f).startswith(SIM_INSTALL_CRASHER)]
        storm = len(others) > 3 or len(per_install) > self.installs + 3
        return found if storm else []

    def stop(self):
        run(["xcrun", "simctl", "shutdown", self.udid], check=False)

    def install(self, head, app):
        run(["xcrun", "simctl", "uninstall", self.udid, BUNDLE[head]], check=False)
        run(["xcrun", "simctl", "install", self.udid, app])
        self.installs += 1

    def launch(self, head, mode, work):
        out = os.path.join(work, f"out-{head}.json")
        if os.path.exists(out):
            os.remove(out)
        run(["xcrun", "simctl", "terminate", self.udid, BUNDLE[head]], check=False, quiet=True)
        time.sleep(1.5)
        env = dict(os.environ, SIMCTL_CHILD_BENCH_EXIT="1", SIMCTL_CHILD_BENCH_OUT=out, SIMCTL_CHILD_BENCH_MODE=mode, **{"SIMCTL_CHILD_" + k: v for k, v in EXTRA_ENV.items()})
        run(["xcrun", "simctl", "launch", self.udid, BUNDLE[head]], env=env, quiet=True)
        result = wait_file(out, 120 if mode == "full" else 45)
        run(["xcrun", "simctl", "terminate", self.udid, BUNDLE[head]], check=False, quiet=True)
        return result


def wait_file(path, timeout):
    end = time.time() + timeout
    while time.time() < end:
        if os.path.exists(path):
            time.sleep(0.3)
            with open(path) as f:
                text = f.read()
            if text.strip().endswith("}"):
                return json.loads(text)
        time.sleep(0.25)
    return None


# ── Android ─────────────────────────────────────────────────────────────────────────────────────────────────────────

class Android:
    def __init__(self, serial):
        self.serial = serial
        self.emulator = None

    def adb(self, *args, **kw):
        return run([ADB] + (["-s", self.serial] if self.serial else []) + list(args), **kw)

    def start(self):
        if not self.serial:
            avds = run([EMULATOR, "-list-avds"], quiet=True).stdout.split()
            if AVD_NAME not in avds:
                avdmanager = sorted(glob.glob(os.path.join(SDK, "cmdline-tools", "*", "bin", "avdmanager")))[-1]
                subprocess.run([avdmanager, "create", "avd", "-n", AVD_NAME, "-k", AVD_IMAGE, "-d", "pixel_8"], input="no\n", text=True, capture_output=True, check=True)
            before = set(l.split()[0] for l in run([ADB, "devices"], quiet=True).stdout.splitlines()[1:] if l.strip())
            self.emulator = subprocess.Popen([EMULATOR, "-avd", AVD_NAME, "-no-window", "-no-audio", "-no-boot-anim", "-no-snapshot", "-gpu", "host"],
                                             stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            for _ in range(240):
                now = set(l.split()[0] for l in run([ADB, "devices"], quiet=True).stdout.splitlines()[1:] if l.strip() and "emulator" in l)
                new = sorted(now - before)
                if new:
                    self.serial = new[0]
                    break
                time.sleep(1)
            for _ in range(300):
                if self.adb("shell", "getprop", "sys.boot_completed", check=False, quiet=True).stdout.strip() == "1":
                    break
                time.sleep(2)
            time.sleep(20)
        self.adb("shell", "svc", "power", "stayon", "true", check=False)

    def stop(self):
        if self.emulator:
            self.adb("emu", "kill", check=False)
            try:
                self.emulator.wait(60)
            except subprocess.TimeoutExpired:
                self.emulator.kill()

    def awake(self):
        self.adb("shell", "input", "keyevent", "KEYCODE_WAKEUP", check=False, quiet=True)
        self.adb("shell", "wm", "dismiss-keyguard", check=False, quiet=True)

    def install(self, head, apk):
        self.adb("uninstall", BUNDLE[head], check=False)
        self.adb("install", "-r", apk, timeout=600)

    def launch(self, head, mode, work):
        self.awake()
        self.adb("shell", "am", "force-stop", BUNDLE[head], quiet=True)
        time.sleep(1.5)
        self.adb("logcat", "-c", check=False, quiet=True)
        extras = [x for k, v in EXTRA_ENV.items() for x in ("--es", k, v)]
        p = self.adb("shell", "am", "start", "-W", "-n", f"{BUNDLE[head]}/bench.MainActivity", "--es", "BENCH_EXIT", "1", "--es", "BENCH_MODE", mode, *extras, quiet=True, timeout=120)
        total = re.search(r"TotalTime:\s*(\d+)", p.stdout)
        end = time.time() + (120 if mode == "full" else 45)
        result = None
        while time.time() < end and result is None:
            out = self.adb("logcat", "-d", "-v", "raw", check=False, quiet=True).stdout
            hit = [l for l in out.splitlines() if "[bench-result] " in l]
            if hit and os.environ.get("BENCH_LOGCAT_GREP"):
                log("\n".join(l for l in out.splitlines() if os.environ["BENCH_LOGCAT_GREP"] in l))
            if hit:
                # Long results come in parts (logcat cuts lines): [bench-part] ... then [bench-result] with the end.
                parts = [l.split("[bench-part] ", 1)[1] for l in out.splitlines() if "[bench-part] " in l]
                result = json.loads("".join(parts) + hit[-1].split("[bench-result] ", 1)[1])
            else:
                time.sleep(0.5)
        self.adb("shell", "am", "force-stop", BUNDLE[head], quiet=True)
        if result is not None and total:
            result["amTotalTime"] = int(total.group(1))
        return result


# ── macOS ───────────────────────────────────────────────────────────────────────────────────────────────────────────

class Mac:
    crashes = set()

    def start(self):
        pass

    def stop(self):
        pass

    def install(self, head, app):
        self.app = getattr(self, "app", {})
        self.app[head] = app

    def launch(self, head, mode, work):
        app = self.app[head]
        exe = glob.glob(os.path.join(app, "Contents", "MacOS", "*"))[0]
        out = os.path.join(work, f"out-{head}.json")
        if os.path.exists(out):
            os.remove(out)
        env = dict(os.environ, BENCH_EXIT="1", BENCH_OUT=out, BENCH_MODE=mode, **EXTRA_ENV)
        p = subprocess.Popen([exe], env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        result = wait_file(out, 120 if mode == "full" else 45)
        try:
            p.wait(10)
        except subprocess.TimeoutExpired:
            p.kill()
        time.sleep(1.5)
        return result


# ── Web ─────────────────────────────────────────────────────────────────────────────────────────────────────────────

class Web:
    def start(self):
        pass

    def stop(self):
        pass

    def install(self, head, root):
        self.root = getattr(self, "root", {})
        self.root[head] = root

    def launch(self, head, mode, work):
        chrome = os.environ.get("CHROME") or next(iter(sorted(glob.glob(os.path.expanduser(
            "~/Library/Caches/ms-playwright/chromium-*/chrome-mac-arm64/Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing")))), None)
        p = run(["node", os.path.join(HERE, "web-launch.mjs"), self.root[head], mode], env=dict(os.environ, CHROME=chrome or ""), check=False, quiet=True, timeout=240)
        hit = [l for l in p.stdout.splitlines() if l.startswith("[bench-result] ")]
        return json.loads(hit[-1].split(" ", 1)[1]) if hit else None


# ── The run ─────────────────────────────────────────────────────────────────────────────────────────────────────────

def measure(target, head, record, a, work):
    """The kept and discarded cold launches, then the full runs."""
    for s in range(a.sets):
        for r in range(a.runs):
            res = target.launch(head, "startup", work)
            if res is None:
                record["failures"] += 1
                log(f"{head}: set {s + 1} run {r + 1}: no result")
            else:
                (record["discarded"] if s == 0 and a.sets > 1 else record["startup"]).append(res)
                log(f"{head}: set {s + 1} run {r + 1}: first frame {res['marks'].get('first-frame')}" + (f" (am {res['amTotalTime']})" if "amTotalTime" in res else ""))
            crashes = target.new_crashes() if hasattr(target, "new_crashes") else []
            if crashes:
                record["crashReports"] = [os.path.basename(c) for c in crashes]
                raise RuntimeError(f"the simulator wrote crash reports: {crashes}; stopping so they don't pile up")
    full_runs(target, head, record, a, work)


def full_runs(target, head, record, a, work):
    """BENCH_MODE=full launches: navigation, scrolling, memory."""
    for r in range(a.full):
        res = target.launch(head, "full", work)
        if res is None:
            record["fullFailures"] = record.get("fullFailures", 0) + 1
        else:
            record["full"].append(res)
            log(f"{head}: full {r + 1}: nav {res.get('nav', {}).get('median')} scroll p95 {res.get('scroll', {}).get('p95')} list p95 {res.get('collection', {}).get('p95')}")


EXTRA_ENV = {}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--platform", required=True, choices=["ios-sim", "android", "macos", "web"])
    ap.add_argument("--heads", default=None, help="comma-separated: native (dom on web), skia, impeller, graphics")
    ap.add_argument("--runs", type=int, default=10)
    ap.add_argument("--sets", type=int, default=3, help="sets of RUNS; the first is discarded")
    ap.add_argument("--full", type=int, default=3, help="BENCH_MODE=full launches (navigation, scrolling, memory)")
    ap.add_argument("--out", default=os.path.join(HERE, "results", datetime.date.today().isoformat()))
    ap.add_argument("--device", default=None, help="Android: an adb serial instead of the bench emulator")
    ap.add_argument("--no-build", action="store_true", help="reuse the last build (paths in the results)")
    ap.add_argument("--full-only", action="store_true", help="only the full runs, kept with the saved startup runs of each head")
    ap.add_argument("--env", action="append", default=[], metavar="NAME=VALUE",
                    help="a backend switch for the app (SKIA_PICTURE_CACHE=0, ...); repeat for more (not on the web)")
    a = ap.parse_args()
    EXTRA_ENV.update(e.split("=", 1) for e in a.env)

    heads = (a.heads or ("dom,skia,impeller,graphics" if a.platform == "web" else "native,skia,impeller,graphics")).split(",")
    out_dir = os.path.join(a.out, a.platform)
    os.makedirs(out_dir, exist_ok=True)
    work = os.path.join(HERE, "results", ".work", a.platform)
    os.makedirs(work, exist_ok=True)
    target = {"ios-sim": IosSim, "android": lambda: Android(a.device), "macos": Mac, "web": Web}[a.platform]()

    built = {}
    for head in heads:
        path_file = os.path.join(out_dir, f"{head}.build.json")
        if a.no_build and os.path.exists(path_file):
            with open(path_file) as f:
                built[head] = json.load(f)
        else:
            try:
                path = build(head, a.platform, work)
                built[head] = {"path": path, "size": size_of(path, a.platform)}
                with open(path_file, "w") as f:
                    json.dump(built[head], f, indent=1)
            except Exception as ex:
                log(f"build of {head} failed: {ex}")
        if head in built:
            log(f"{head}: {built[head]['size']}")

    target.start()
    try:
        for head in [h for h in heads if h in built]:
            record = {"head": head, "platform": a.platform, "size": built[head]["size"], "date": datetime.datetime.now().isoformat(timespec="seconds"),
                      "runs": a.runs, "sets": a.sets, "startup": [], "discarded": [], "full": [], "failures": 0}
            target.install(head, built[head]["path"])
            saved = os.path.join(out_dir, f"{head}.json")
            if a.full_only and os.path.exists(saved):
                with open(saved) as f:
                    record = json.load(f)
                record["full"] = []
                record.pop("error", None)
            warm = target.launch(head, "startup", work)
            log(f"{head}: warm-up", warm is not None)
            if warm is None and all(target.launch(head, "startup", work) is None for _ in range(3)):
                record["failures"] = 4
                record["error"] = "no result from the warm-up and three more launches: skipped"
                log(f"{head}: skipped, it doesn't start")
            elif a.full_only:
                full_runs(target, head, record, a, work)
            else:
                measure(target, head, record, a, work)
            with open(os.path.join(out_dir, f"{head}.json"), "w") as f:
                json.dump(record, f, indent=1)
    finally:
        target.stop()
    log("results in", out_dir)


if __name__ == "__main__":
    main()
