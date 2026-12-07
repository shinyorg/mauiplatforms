# iOS and Android hosts

`Platform.Maui.Skia.iOS` and `Platform.Maui.Skia.Android` run the drawn backend on phones and tablets, with
`samples/SampleSkia/SampleSkia.iOS` and `SampleSkia.Android` running the shared gallery.

## The spike: MAUI's portable assemblies on iOS and Android

**Question.** MAUI ships `net11.0-ios` and `net11.0-android` builds of Core, Controls, Xaml and Maps, written for its
native backends (UIView/Android View handlers, `MauiUIApplicationDelegate`, `MauiAppCompatActivity`). macOS never had
this problem: MAUI has no AppKit build, so NuGet picks the portable `net11.0` one. Does the portable build load and run
under an iOS or Android app, and what else breaks?

**Answer: yes.** Swap the resolved assets after restore (the same `SkiaPortablePackage` mechanism the macOS host uses
for Shiny's packages, see below), don't set `UseMaui`, and the portable Core and Controls run unchanged on both:
CoreCLR on the iOS simulator, Mono on Android. The whole gallery opens on both.

What was checked, and how:

- **What the app actually contains.** In the built `.app` / `.apk`, `Microsoft.Maui.dll` is the portable build (about
  550 KB against 1 MB for the iOS one), Controls, Xaml and Maps likewise; `Microsoft.Maui.Essentials.dll` and
  `Microsoft.Maui.Graphics.dll` are the platform builds.
- **Binding between portable and native assemblies.** A small metadata checker (System.Reflection.Metadata over the
  NuGet assemblies, run on the dev machine, not part of the repo) lists every type and member reference the portable
  `Microsoft.Maui.dll` and `Microsoft.Maui.Controls.dll` make into Essentials and Graphics that the platform builds
  don't define:

  | Portable assembly → platform assembly | iOS | Android |
  |---|---|---|
  | Core → Essentials | 1 missing: `AppInfoSecureStorage..ctor(string, ISecureStorage)` | 0 |
  | Controls → Essentials | 0 | 0 |
  | Core → Graphics | 0 | 0 |

  The one gap is internal (MAUI's Core sees Essentials' internals): iOS's `AppInfoSecureStorage` constructor has an
  extra `SecAccessible?` parameter. MAUI 11 calls it from `EssentialsInitializer` while building the app, and only when
  `IAppInfo` is registered in the container and `ISecureStorage` isn't. It crashed the first launch
  (`MissingMethodException` in `MauiAppBuilder.Build()`); the iOS host now registers iOS's own secure storage
  (`SecureStorage.Default`) as `ISecureStorage`, which skips that path for good. Re-run the checker when MAUI is
  updated.
- **Build steps.** Without `UseMaui`, MAUI's package targets (Core's, Controls' XAML source generator, Resizetizer)
  still import and run but do nothing platform-specific: no `MauiImage`/`MauiFont` items exist in the heads. The heads
  ship assets as plain `BundleResource` (iOS) and `AndroidAsset` (Android) items.

### Essentials: MAUI's own platform builds are kept

Essentials doesn't depend on MAUI's handlers, so both hosts keep `Microsoft.Maui.Essentials` (and
`Microsoft.Maui.Graphics`, which it's compiled against) in their native form: Preferences, SecureStorage, DeviceInfo,
AppInfo, Connectivity, Clipboard, Launcher, pickers, sensors and the rest work as in any MAUI app, with no
`Platform.Maui.Skia.*.Essentials` project to write (unlike macOS and the web, where MAUI has no implementation). What
the native Essentials need from a host is the same as from MAUI's own backend, and the hosts do it:

- iOS: `WindowStateManager.Default.Init(() => rootViewController)` so pickers and sheets have a presenter.
- Android: `Platform.Init(Application)`, `Platform.Init(activity, bundle)`, `Platform.OnResume`,
  `Platform.OnNewIntent` and `Platform.OnRequestPermissionsResult` from `SkiaActivity`.

Both hosts also register those implementations in the container (`IDeviceInfo` → `DeviceInfo.Current`,
`IPreferences` → `Preferences.Default`, and so on, with `TryAdd` so an app's own registration wins), as the macOS and
web Essentials projects do: code that resolves Essentials from DI (the gallery's Device & App Info page) gets the same
objects as the static facades. Platform requirements stay the app's, as in any MAUI app (Android's `BATTERY_STATS`
permission for Battery, iOS `LSApplicationQueriesSchemes` for `CanOpen`).

### The swap (`buildTransitive/Platform.Maui.Skia.{iOS,Android}.{props,targets}`)

- A target after `ResolvePackageAssets` replaces each `SkiaPortablePackage`'s `lib/netX-ios*` (or `-android*`)
  compile, runtime **and satellite** assemblies with the same package's `lib/netX` ones; a file with no portable
  counterpart is dropped (MAUI's `maui.aar` and `Microsoft.Maui.resources.zip`, so none of the native backend's Java
  code, Android resources or iOS resources ship).
- Default list: `Microsoft.Maui.Core`, `.Controls.Core`, `.Controls.Xaml`, `.Controls.Maps`, `.Maps`,
  `.Graphics.Skia`, `SkiaSharp.Views.Maui.Core`/`.Controls`, and the Shiny packages with handler-based platform
  builds (`Shiny.Maui.Shell`, `Shiny.Maui.Controls*`, `Shiny.Gamepad`). Apps change it with
  `<SkiaPortablePackage Include/Remove>`. Not on it on purpose: Essentials and Graphics (above), SkiaSharp and
  HarfBuzzSharp (their platform builds load the native library linked into the app).
- The host libraries import the same props and targets, so they compile against the portable MAUI the app runs with.
- Incremental builds: as on macOS, a marker file records the swapped set; when it changes, iOS's
  `postprocessed-assemblies`, codesign stamps and the bundle's copies are deleted, and on Android `obj/.../android/assets`,
  because both SDKs copy only when the source is newer and a swapped assembly is usually the older file.
- The regex is the macOS one with the platform changed; the three hosts each have their own copy (the macOS one was left
  as it is). Folding them into one shared targets file with the platform as a parameter is a possible clean-up.
- The heads don't set `UseMaui`: they reference the host and the shared gallery, which brings MAUI's packages.

## iOS host (`Platform.Maui.Skia.iOS`)

| | |
|---|---|
| Start | `IosSkiaApplication.Run<TApp>(args)`; `TApp : IosSkiaApplication` overrides `CreateMauiApp` with `UseMauiAppSkiaIos(_ => new App())`. UIKit's scene life cycle: the head's Info.plist declares `SkiaSceneDelegate` in `UIApplicationSceneManifest`; each connected `UIWindowScene` is one MAUI window (the first starts MAUI). |
| Surface | `MTKView` with Skia Ganesh on Metal (the macOS host's drawing code). A frame the scene asks for is drawn at the next display refresh by a paused `CADisplayLink`, not with `setNeedsDisplay`: a page that asks for frames while drawing (an animation) otherwise kept Core Animation's commit busy and starved the main queue (the first tour hung on the Scheduler page). UIKit's own redraws (resizes) still come through `setNeedsDisplay`. |
| Safe area, keyboard | The scene is laid out inside the safe area and above the docked keyboard (`UIKeyboardWillChangeFrame`); the strips outside it show the theme's background. Rotation and resizes relayout. |
| Touch | `touchesBegan/Moved/Ended/Cancelled`, one pointer id per `UITouch` (multi-touch on, so pinch works); Apple Pencil is `Pen`. |
| Text | A hidden responder implementing `UIKeyInput` plus the `UITextInputTraits` (keyboard type from `Entry.Keyboard`, secure entry, return key) takes the on-screen keyboard: text goes to the focused field, backspace and return as keys. Hardware keyboards: `pressesBegan` offers every key to the scene first (shortcuts, arrows, backspace), and UIKit types it only when nothing handled it, as on the Mac. |
| Other | `CADisplayLink` ticker, main-queue dispatcher, `UIPasteboard` clipboard, light/dark from the trait collection (status bar style follows the theme), scene foreground/background as MAUI's Resumed/Stopped, `WKWebView` WebView and HybridWebView over the canvas (the macOS implementation, ported). |

## Android host (`Platform.Maui.Skia.Android`)

| | |
|---|---|
| Start | The app's main activity derives from `SkiaActivity` and overrides `CreateMauiApp` with `UseMauiAppSkiaAndroid(_ => new App())`; declare `ConfigurationChanges = SkiaActivity.HandledConfigurationChanges` so rotation and theme changes resize instead of recreating the activity. The MAUI app lives as long as the process: a recreated activity adopts the window, and after the activity finished, the next one opens a new window (as MAUI does). |
| Surface | A `SurfaceView` with an EGL window surface and Skia Ganesh GL (ES 3, else 2), drawn on the UI thread (where MAUI and the scene live) at the next `Choreographer` frame after the scene asks. |
| Insets | Edge to edge (Android 15+ enforces it): the scene is laid out inside the system bars, display cutout and IME insets; status and navigation bar icons follow the theme. |
| Touch | `MotionEvent` pointers, each its own id (pinch works); mouse hover, wheel and pointer icons for desktop-mode and ChromeOS. |
| Text | `OnCreateInputConnection` returns an `InputConnection`: committed and composing (Gboard's preedit) text go to the field, `deleteSurroundingText`/key events become Backspace/Delete, the action key Enter; `EditorInfo` input type from `Entry.Keyboard`, password and multi-line, `IME_FLAG_NO_EXTRACT_UI`. Hardware keys go to the scene first, then type. |
| Other | `Choreographer` ticker, main-`Handler` dispatcher and timers, `ClipboardManager`, light/dark from the configuration, back (also Android 13+'s `OnBackInvokedCallback`, the only path with predictive back) to the scene (Escape: dialogs, popups) then `Window.BackButtonClicked` (navigation, closing the flyout), else the task goes to the background. |
| Web views | Android `WebView`s over the canvas, placed and clipped like the Apple hosts' WKWebViews. HybridWebView serves the page from the app's Android assets at `https://0.0.0.1/` (MAUI's own Android origin) through `WebViewClient.ShouldInterceptRequest`, which puts .NET MAUI's `window.HybridWebView` bridge at the top of every HTML page's head and answers `_framework/hybridwebview.js`; the page's messages come back as `fetch` requests to `https://0.0.0.1/__mauihybrid?...` that the client takes itself (no `addJavascriptInterface`, whose `[Export]` binding the no-reflection rule rules out), and .NET calls into the page with `evaluateJavascript` (an awaited `InvokeJavaScriptAsync` reports back through the same channel). |

## Running and verifying

The heads share the verification hooks of `SampleSkia.Shared/SkiaVerification.cs`: `SKIA_SNAPSHOT` (first window to
a PNG), `SKIA_PAGE` (open a gallery page) and `SKIA_TOUR` (every page to a PNG, then quit). Relative paths go to the
app's own folder.

iOS simulator:

```bash
dotnet build samples/SampleSkia/SampleSkia.iOS -r iossimulator-arm64
xcrun simctl install booted samples/SampleSkia/SampleSkia.iOS/bin/Debug/net11.0-ios/iossimulator-arm64/SampleSkia.iOS.app
SIMCTL_CHILD_SKIA_SNAPSHOT=/tmp/ios.png xcrun simctl launch --console booted org.shiny.skia.sample
xcrun simctl io booted screenshot /tmp/sim.png        # the simulator's screen only
xcrun simctl ui booted appearance dark                # live theme switch
```

Android emulator:

```bash
dotnet build samples/SampleSkia/SampleSkia.Android -t:Install
adb shell am start -n org.shiny.skia.sample/sampleskia.MainActivity -e SKIA_TOUR tour
adb logcat | grep -E "\[tour\]|maui-skia"
adb exec-out run-as org.shiny.skia.sample ls files/Documents/tour
adb exec-out screencap -p > /tmp/android.png
adb shell input tap 70 200; adb shell input text hello # real touches and keyboard input
```

## Status

Verified on the iPhone 18 Pro simulator (iOS 27.2) and an arm64 Android 17 (API 37) emulator:

- **Both:** the gallery opens and draws (Metal / GLES), inside the safe area / system bars; the MAUI ticker animates;
  `SKIA_TOUR` opens all 153 gallery pages and writes each to a PNG with no backend errors (the only report: the
  Android sensors page needed the `BATTERY_STATS` permission, now in the sample's manifest); live light/dark switching
  (`simctl ui appearance`, `cmd uimode night`) redraws and recolours the system bars; MAUI's native Essentials answer
  from DI (Device & App Info shows the device, app, display and folders); HybridWebView and WebView show over the
  canvas, placed and clipped.
- **Android, with real input through `adb shell input`:** tapping (the Shell flyout, list items), typing with the
  on-screen keyboard (Gboard, including its composing text) and its backspace key, the scene shrinking above the
  keyboard, rotation to landscape (cutout inset), back closing the flyout then backgrounding the task, a recreated
  activity reopening the window, and the HybridWebView bridge in all three directions (JavaScript's `InvokeDotNet`,
  .NET's `InvokeJavaScriptAsync` and raw messages).
- **iOS:** the simulator has no command-line way to inject touches or keys (`simctl` can't, and idb isn't installed),
  so the touch, keyboard and web view input paths are built but not yet exercised by a run.

Open problems and next steps:

1. **Exercise iOS input**: touches, the on-screen and hardware keyboards and the HybridWebView bridge on iOS, by hand
   or with idb / XCUITest.
2. **UITextInput** on iOS instead of `UIKeyInput`: marked text (CJK input methods), autocorrection and the caret
   magnifier need the text-position protocol; until then autocorrection is turned off.
3. **Multiple windows**: iPad scenes beyond the first and Android multi-window / `Application.OpenWindow` aren't wired
   up (each platform shows one MAUI window).
4. **Accessibility** bridges (UIAccessibility, AccessibilityNodeProvider) over `SkiaAccessibility`.
5. **Rendering**: Vulkan or Graphite on Android, Graphite Metal on iOS; Release (trimmed / AOT) builds aren't tried yet.
6. **Text**: emoji with a variation selector (U+FE0F, e.g. the gallery's 🖥️ headers) draw a missing-glyph box on
   Android; the iOS monospaced fallback isn't monospaced. Both are the core's font fallback.
7. **Shared swap targets**: the three hosts' `SkiaPortablePackage` targets differ only in the platform name and the
   SDK's post-processing folders; one shared file could serve them.
