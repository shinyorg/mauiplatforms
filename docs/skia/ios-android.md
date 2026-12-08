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
| Start | `IosSkiaApplication.Run<TApp>(args)`; `TApp : IosSkiaApplication` overrides `CreateMauiApp` with `UseMauiAppSkiaIos(_ => new App())`. UIKit's scene life cycle: the package merges a scene manifest declaring `SkiaSceneDelegate` into the app's Info.plist (`PartialAppManifest`; `SkiaIosSceneManifest=false` opts out), so apps don't write one; each connected `UIWindowScene` is one MAUI window (the first starts MAUI). |
| Splash screen | As in MAUI: a `MauiSplashScreen` becomes the launch screen (MAUI's Resizetizer makes the `MauiSplash` storyboard, or an asset catalog and `UILaunchScreen` with a `DarkColor` on iOS 14+, and its Info.plist keys). Without one, the package adds a blank `UILaunchScreen`; don't put `UILaunchScreen` in the app's own Info.plist if it has a `MauiSplashScreen`. |
| Surface | `MTKView` with Skia Ganesh on Metal (the macOS host's drawing code). A frame the scene asks for is drawn at the next display refresh by a paused `CADisplayLink`, not with `setNeedsDisplay`: a page that asks for frames while drawing (an animation) otherwise kept Core Animation's commit busy and starved the main queue (the first tour hung on the Scheduler page). UIKit's own redraws (resizes) still come through `setNeedsDisplay`. |
| Safe area, keyboard | The scene is laid out inside the safe area and above the docked keyboard (`UIKeyboardWillChangeFrame`); the strips outside it show the theme's background. Rotation and resizes relayout. |
| Touch | `touchesBegan/Moved/Ended/Cancelled`, one pointer id per `UITouch` (multi-touch on, so pinch works); Apple Pencil is `Pen`. An exception from a gesture handler is reported (`SkiaDiagnostics`) instead of being thrown back into UIKit, which ended the app. |
| Text | A hidden responder implementing `UIKeyInput` plus the `UITextInputTraits` (keyboard type from `Entry.Keyboard`, secure entry, return key, sentence capitalization for the default/chat/text keyboards as in MAUI) takes the on-screen keyboard: text goes to the focused field, backspace and return as keys. Done on a single-line field fires Completed and ends editing (the keyboard goes away) unless Completed moved focus; the number and phone pads get MAUI's Done bar. When the keyboard comes up, or a field gains focus under it, the field is scrolled into view (`SkiaRoot.RevealTextInput`). The edit menu (`UIEditMenuInteraction`, iOS 16+: Cut, Copy, Paste, Select All, run as the field's own shortcuts) opens on a long press in the focused field and when a touch leaves text selected (double tap, drag). Hardware keyboards: `pressesBegan` offers every key to the scene first (shortcuts, arrows, backspace), and UIKit types it only when nothing handled it, as on the Mac; keys the field didn't take aren't offered a second time by the view controller. |
| Other | `CADisplayLink` ticker, main-queue dispatcher, `UIPasteboard` clipboard, light/dark from the trait collection (status bar style follows the theme), scene foreground/background as MAUI's Resumed/Stopped, `WKWebView` WebView and HybridWebView over the canvas (the macOS implementation, ported). |

## Android host (`Platform.Maui.Skia.Android`)

| | |
|---|---|
| Start | The app's main activity derives from `SkiaActivity` and overrides `CreateMauiApp` with `UseMauiAppSkiaAndroid(_ => new App())`; declare `ConfigurationChanges = SkiaActivity.HandledConfigurationChanges` so rotation and theme changes resize instead of recreating the activity. The MAUI app lives as long as the process: a recreated activity adopts the window, and after the activity finished, the next one opens a new window (as MAUI does). |
| Splash screen | As in MAUI: give the main activity `Theme = "@style/Maui.SplashTheme"` and list a `MauiSplashScreen`. MAUI's Resizetizer (it comes with MAUI's packages, even without `UseMaui`) makes the splash image and color, and MAUI's theme resources are in the APK. `SkiaActivity` holds the window's first draw until Skia has drawn its first frame (5 s at most), so the system splash screen (Android 12+) or the theme's window background stays up instead of an empty surface; the window background then follows the app theme. |
| Surface | A `SurfaceView` with an EGL window surface and Skia Ganesh GL (ES 3, else 2), drawn on the UI thread (where MAUI and the scene live) at the next `Choreographer` frame after the scene asks. |
| Insets | Edge to edge (Android 15+ enforces it): the scene is laid out inside the system bars, display cutout and IME insets; status and navigation bar icons follow the theme. |
| Touch | `MotionEvent` pointers, each its own id (pinch works); mouse hover, wheel and pointer icons for desktop-mode and ChromeOS. Exceptions from gesture handlers are reported, not thrown into Android. |
| Text | `OnCreateInputConnection` returns an `InputConnection`: committed and composing (Gboard's preedit) text go to the field, `deleteSurroundingText`/key events become Backspace/Delete, the action key Enter; `EditorInfo` input type from `Entry.Keyboard`, password and multi-line, `IME_FLAG_NO_EXTRACT_UI`. Hardware keys go to the scene first, then type. When the IME inset grows, the focused field is scrolled into view. |
| Media | `AndroidMediaPlatform`: Shiny MediaElement and VideoText play through `MediaPlayer` into a `SurfaceTexture` on the window's GL context, drawn as a `GL_TEXTURE_EXTERNAL_OES` texture in the scene (the surface view is the `ISkiaGpuFrame`). Details: [media-camera-plan.md](media-camera-plan.md#android-host-2026-12-07-mediaelement-and-videotext). Rotated videos are shown upright (the SurfaceTexture transform's turn is applied). |
| Camera | `AndroidCamera` (Camera2, no CameraX): the Shiny CameraView previews through the same SurfaceTexture path (the sensor's turn comes from the transform, the display's rotation is undone on top), JPEG stills turned upright, `MediaRecorder` H.264/AAC `.mp4` recordings with an orientation hint, zoom (`CONTROL_ZOOM_RATIO` or a crop region), torch, and a YUV_420_888 `ImageReader` for frame analysis (barcodes). The app's manifest needs `CAMERA` (and `RECORD_AUDIO`). Details: [media-camera-plan.md](media-camera-plan.md#android-camera-and-frame-analysis-2026-12-07). |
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

Driving iOS input: `simctl` can't send touches or keys and idb isn't installed, so input was driven with a small
XCUITest bundle (an app target plus a UI-test target made with xcodegen, outside the repo) whose single test polls a
command file and runs each line as real XCUITest input against `org.shiny.skia.sample` through
`XCUIApplication(bundleIdentifier:)`: `tap x y`, `dtap`, `press x y secs`, `drag x1 y1 x2 y2 press velocity hold`
(slow drags and flicks), `pinch scale velocity`, `rotate landscapeLeft`, soft-keyboard keys by label
(`app.keyboards.keys["a"]`), hardware keys (`typeKey`), the edit menu (`app.menuItems`), screenshots. Coordinates
are points in the app's (rotated) frame. It goes through the system's real touch and keyboard paths, the way a finger
does. Since the UIAccessibility bridge ([accessibility.md](accessibility.md)) XCUITest can also find drawn controls by
label or identifier and `typeText` into a focused field (`tests/skia-ios-uitests`). Incremental iOS builds: the R2R step kept stale copies of changed
project-reference assemblies in the app (`obj/.../R2R`); delete that folder before building to be sure the app has
your change.

Android emulator:

```bash
dotnet build samples/SampleSkia/SampleSkia.Android -t:Install
adb shell am start -n org.shiny.skia.sample/sampleskia.MainActivity -e SKIA_TOUR tour
adb logcat | grep -E "\[tour\]|maui-skia"
adb exec-out run-as org.shiny.skia.sample ls files/Documents/tour
adb exec-out screencap -p > /tmp/android.png
adb shell input tap 70 200; adb shell input text hello # real touches and keyboard input
```

Camera on the emulator: `adb shell pm grant org.shiny.skia.sample android.permission.CAMERA` (and `RECORD_AUDIO`)
skips the runtime prompt; `SKIA_PAGE=CameraView` opens the page. An AVD with `hw.camera.back=emulated` shows a
pixel-art house (upright in the system Camera app, which makes it a good orientation reference); `virtualscene` shows
the 3D room whose wall poster can be replaced (`adb emu virtualscene-image wall <png>`), e.g. by a QR code for an
end-to-end barcode read. When several worktrees share one emulator, a Debug install uses fast deployment (assemblies
pushed beside the APK), so another checkout's install replaces yours: build with
`-p:EmbedAssembliesIntoApk=true` and `adb install -r` the APK right before checking.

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
- **iOS, with real input through XCUITest (2026-12-07, a dedicated iPhone 18 Pro simulator):** every scenario below
  passes after the fixes listed with it.

  | Scenario | Result |
  |---|---|
  | Buttons, Switch, CheckBox, RadioButton, Stepper taps; Slider thumb drags | Pass |
  | ScrollView / CollectionView drag scrolling; CollectionView item selection | Pass |
  | Momentum (flick) | **Fixed**: a fling's first animation frame had no elapsed time, so the offset didn't move and the fling stopped at once (`SkiaScrollView.Fling`, every platform's touch scrolling) |
  | Nested scrolling: a ScrollView inside a scrolling page, RefreshView pull | **Fixed**: the outer scroll view took every vertical drag (outermost ancestors intercept first), so an inner list never scrolled by touch and a RefreshView inside a scrolling page never pulled. A scroll view now takes a drag only if it can move that way and no scroll view under the finger inside it can. |
  | SwipeView swipe, RefreshView inside a page whose scroll view captured the press | **Fixed**: interception only asked the capturing view's ancestors; when a scroll view took the press because nothing under the finger did, the SwipeView/RefreshView inside it was never asked. Ancestors of the pressed view inside the capture are asked too. |
  | Swipe, pan, pinch gesture recognizers (gallery demos, Shiny Image Viewer, Zoom & Pan) | **Fixed**: (1) a pinch handler that adds a recognizer (Shiny's ZoomPanController adds its pan once zoomed) crashed the app with "Collection was modified" (recognizer lists are now snapshotted before raising); (2) after a pinch whose last lifted finger wasn't the first one, the press state stayed set and the next touch was taken for a second finger (pans and taps dead until relaunch). |
  | PointerGestureRecognizer Released on touch | **Fixed**: inside a scrolling page the scroll view captured the touch, so Released never came (`SkiaRoot.WatchPointerRelease`). |
  | Entry/Editor: soft keyboard shows, typing, digits, shift, backspace, caret placement by tap, double-tap word selection, return | Pass; Done now ends editing on single-line fields (was: the keyboard stayed up) |
  | Field hidden by the keyboard | **Fixed**: the scene shrank but the focused field stayed under the keyboard; it is now scrolled into view (also in landscape and when focus moves between fields under the keyboard) |
  | Numeric keyboard | DecimalPad shows; **added** the Done bar (the pad has no return key) |
  | Cut / copy / paste / select all by touch | **Added**: the edit menu (there was no way to copy or paste by touch) |
  | Autocorrection, marked text (CJK) | Not supported: needs `UITextInput` (open problem 1) |
  | Hardware keyboard: letters, arrows, ⌘A, accelerators (⌘⇧B on Menus & Shortcuts) | Pass; unhandled keys were offered to the scene twice (fixed). XCUITest's `typeKey` for Delete/Return delivered no event at all to the app, so those two weren't verified with a hardware keyboard. |
  | Picker, DatePicker (month navigation, day), TimePicker wheels + Done | Pass; **fixed**: lifting a finger after scrolling a picker list picked the row under it |
  | FlyoutPage and Shell flyouts: hamburger, scrim tap | Pass; **added** edge swipe to open and swipe to close (`FlyoutPage.IsGestureEnabled`; Shell with `FlyoutBehavior.Flyout`), as the native iOS flyouts do |
  | Shell bottom tabs, query navigation and back; modals (full window, dialog, tap outside); alerts, action sheet, prompt (keyboard over the dialog) | Pass |
  | Context menu by long press (Menus & Shortcuts) | Pass |
  | CarouselView swipe | Pass |
  | Rotation (landscape and back, with the keyboard up), safe areas | Pass |

  Screenshots of the key ones (tap, flick, swipe, pull, pinch, keyboard reveal, edit menu, landscape) were taken with
  `simctl io screenshot`; the web views' own input (WKWebView) and Apple Pencil weren't exercised.

Open problems and next steps:

1. **UITextInput** on iOS instead of `UIKeyInput`: marked text (CJK input methods), autocorrection, the caret
   magnifier, selection handles and automatic capitalization (UIKit doesn't shift for a plain `UIKeyInput`) need the
   text-position protocol; until then autocorrection is turned off.
2. **iOS input still unverified**: the HybridWebView bridge, Apple Pencil, hardware Delete/Return (see above), iPad
   pointer and keyboard; the drawn menu bar shows on iPhone too (MAUI's iOS backend ignores `MenuBarItems`; iPadOS 26
   has a system menu bar the host could fill instead).
3. **Multiple windows**: iPad scenes beyond the first and Android multi-window / `Application.OpenWindow` aren't wired
   up (each platform shows one MAUI window).
4. **Accessibility**: UIAccessibility and AccessibilityNodeProvider bridges are in ([accessibility.md](accessibility.md), [accessibility-android.md](accessibility-android.md)); see those pages for what's left.
5. **Rendering**: Vulkan or Graphite on Android, Graphite Metal on iOS; Release (trimmed / AOT) builds aren't tried yet.
6. **Text**: emoji with a variation selector (U+FE0F, e.g. the gallery's 🖥️ headers) draw a missing-glyph box on
   Android; the iOS monospaced fallback isn't monospaced. Both are the core's font fallback.
7. **Shared swap targets**: the three hosts' `SkiaPortablePackage` targets differ only in the platform name and the
   SDK's post-processing folders; one shared file could serve them.
