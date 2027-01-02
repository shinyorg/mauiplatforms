# iOS and Android hosts

`Platform.Maui.Skia`'s `net11.0-ios` and `net11.0-android` builds (from `src/Platform.Maui.Skia/Platforms/iOS` and
`Platforms/Android`) run the drawn backend on phones and tablets, with
`samples/SampleSkia/SampleSkia`'s `net11.0-ios` and `net11.0-android` targets running the shared gallery.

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
Essentials project to write (unlike macOS and the web, where MAUI has no implementation). What
the native Essentials need from a host is the same as from MAUI's own backend, and the hosts do it:

- iOS: `WindowStateManager.Default.Init(() => rootViewController)` so pickers and sheets have a presenter.
- Android: `Platform.Init(Application)`, `Platform.Init(activity, bundle)`, `Platform.OnResume`,
  `Platform.OnNewIntent` and `Platform.OnRequestPermissionsResult` from `SkiaActivity`.

Both hosts also register those implementations in the container (`IDeviceInfo` → `DeviceInfo.Current`,
`IPreferences` → `Preferences.Default`, and so on, with `TryAdd` so an app's own registration wins), as the macOS and
web Essentials projects do: code that resolves Essentials from DI (the gallery's Device & App Info page) gets the same
objects as the static facades. Platform requirements stay the app's, as in any MAUI app (Android's `BATTERY_STATS`
permission for Battery, iOS `LSApplicationQueriesSchemes` for `CanOpen`).

### The swap (`src/Platform.Maui.Skia/buildTransitive/Platform.Maui.Skia.{iOS,Android}.{props,targets}`)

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

## iOS host (`Platform.Maui.Skia`, `net11.0-ios`)

| | |
|---|---|
| Start | `IosSkiaApplication.Run<TApp>(args)`; `TApp : IosSkiaApplication` overrides `CreateMauiApp` with `UseMauiAppSkiaIos(_ => new App())`. UIKit's scene life cycle: the package merges a scene manifest declaring `SkiaSceneDelegate` into the app's Info.plist (`PartialAppManifest`; `SkiaIosSceneManifest=false` opts out), so apps don't write one; each connected `UIWindowScene` is one MAUI window (the first starts MAUI). |
| Windows | Every MAUI window is a scene of its own. `Application.OpenWindow` asks UIKit for a new scene (`ActivateSceneSession`, iOS 17+; `RequestSceneSessionActivation` before) with an `NSUserActivity` carrying the request's state, and the window opens when the scene connects; a scene the user opens from the system (the dock, App Exposé, a drag) opens a new window too. `Application.CloseWindow` destroys the scene's session, `ActivateWindow` brings its scene to the front. Each scene reports its own Activated / Deactivated (active / inactive) and Stopped / Resumed (background / foreground). State restoration: the scene's `stateRestorationActivity` holds what MAUI's `Window.Backgrounding` saved, and it comes back as the window's activation state when the scene reconnects. As on MAUI's iOS backend, more than one scene needs `UIApplicationSupportsMultipleScenes` (off by default): set `<SkiaIosMultipleWindows>true</SkiaIosMultipleWindows>` in the project, or the key in the app's own `UIApplicationSceneManifest` (its keys win over the package's manifest). Without it, and on an iPhone, `OpenWindow` does nothing and logs why. Essentials' sheets and pickers open over the active window. Verified on an iPad simulator with `SKIA_WINDOWS` (below). |
| Splash screen | As in MAUI: a `MauiSplashScreen` becomes the launch screen (MAUI's Resizetizer makes the `MauiSplash` storyboard, or an asset catalog and `UILaunchScreen` with a `DarkColor` on iOS 14+, and its Info.plist keys). Without one, the package adds a blank `UILaunchScreen`; don't put `UILaunchScreen` in the app's own Info.plist if it has a `MauiSplashScreen`. |
| Surface | `MTKView` with Skia Ganesh on Metal (the macOS host's drawing code). A frame the scene asks for is drawn at the next display refresh by a paused `CADisplayLink`, not with `setNeedsDisplay`: a page that asks for frames while drawing (an animation) otherwise kept Core Animation's commit busy and starved the main queue (the first tour hung on the Scheduler page). UIKit's own redraws (resizes) still come through `setNeedsDisplay`. |
| Safe area, keyboard | The scene covers the whole view above the docked keyboard (`UIKeyboardWillChangeFrame`); the view's `SafeAreaInsets` (status bar, notch or Dynamic Island, home indicator, landscape side rails) are reported as `ISkiaWindowHost.SafeAreaInsets` and applied per element as .NET MAUI's `SafeAreaEdges` ask (see [Safe area](#safe-area-safeareaedges)); the home indicator's inset is dropped while the keyboard covers it. Rotation and resizes relayout. |
| Touch | `touchesBegan/Moved/Ended/Cancelled`, one pointer id per `UITouch` (multi-touch on, so pinch works); Apple Pencil is `Pen`. An exception from a gesture handler is reported (`SkiaDiagnostics`) instead of being thrown back into UIKit, which ended the app. |
| Drag and drop from other apps | Files, text and links dragged in from the Files app and other apps (iPad split view and Slide Over, and the iPhone) reach the `DropGestureRecognizer` of the view under the drag: a `UIDropInteraction` on the Metal view (`src/Shared/Apple/IosExternalDrop.cs`, shared by the three drawn backends' iOS hosts) maps `sessionDidUpdate` to `SkiaExternalDrag.Over` (points through the same `ToScene` as touches; the accepted operation becomes the `UIDropProposal`, Move only when the session allows it) and `sessionDidExit` / `sessionDidEnd` to `Leave`. iOS gives the data only on release: `performDrop` loads each item, a link or a plain-text selection (no suggested name) with `LoadObject` as text, anything else with `LoadFileRepresentation` in its first type, copied into a new folder under the app's temporary folder before the callback returns and named as the source suggests. The files are `SkiaDroppedFile`s (`e.Data.Properties["Files"]`) with a `FullPath` and the type's MIME type. See [readme.md](readme.md#drops-from-outside-the-app). |
| Text | A hidden responder implementing **`UITextInput`** (`IosTextInput.cs`) plus the `UITextInputTraits` takes the on-screen keyboard. It reads the focused field live through the core's `ISkiaTextEditingClient` (the field's text with the input method's composition in place of the selection, as UTF-16 offsets), so UIKit can read the text around the caret and edit it: **autocorrection and predictive text** (corrections arrive as `replaceRange:withText:`), **automatic capitalization** (the keyboard shifts at the start of a sentence), smart quotes and dashes, **marked text** for the input methods that compose (Japanese, Chinese, Korean: `setMarkedText:selectedRange:`, drawn underlined in place with the candidate bar above the keyboard; `unmarkText` or a picked candidate commits it), **dictation**, and the caret, first-rect and selection rects UIKit asks for (in the Metal view's coordinates, `textInputView`). Changes UIKit didn't make (a tap moving the caret, a hardware key, the app setting `Text`) are reported to its input delegate (`textWillChange:`/`selectionDidChange:`), so the keyboard drops stale suggestions; a touch commits a composition first, as in a native text view. Traits as in MAUI's iOS Entry: keyboard type from `Entry.Keyboard`, secure entry, return key, capitalization (sentences for the default/chat/text keyboards, a custom keyboard's flags), and autocorrection / spell checking unless `IsTextPredictionEnabled` / `IsSpellCheckEnabled` is false or the keyboard is a password, email, URL, numeric, telephone or plain one. Text goes to the focused field, backspace and return as keys. Done on a single-line field fires Completed and ends editing (the keyboard goes away) unless Completed moved focus; the number and phone pads get MAUI's Done bar. When the keyboard comes up, or a field gains focus under it, the field is scrolled into view (`SkiaRoot.RevealTextInput`). The edit menu (`UIEditMenuInteraction`, iOS 16+: Cut, Copy, Paste, Select All, run as the field's own shortcuts) opens on a long press in the focused field and when a touch leaves text selected (double tap, drag). Hardware keyboards: `pressesBegan` offers every key to the scene first (shortcuts, arrows, backspace), and UIKit types it only when nothing handled it, as on the Mac; keys the field didn't take aren't offered a second time by the view controller. |
| Other | `CADisplayLink` ticker, main-queue dispatcher, `UIPasteboard` clipboard, light/dark from the trait collection (status bar style follows the theme), scene foreground/background as MAUI's Resumed/Stopped, `WKWebView` WebView and HybridWebView over the canvas (the macOS implementation, ported). |

## Android host (`Platform.Maui.Skia`, `net11.0-android`)

| | |
|---|---|
| Start | The app's main activity derives from `SkiaActivity` and overrides `CreateMauiApp` with `UseMauiAppSkiaAndroid(_ => new App())`; declare `ConfigurationChanges = SkiaActivity.HandledConfigurationChanges` so rotation and theme changes resize instead of recreating the activity. The MAUI app lives as long as the process: a recreated activity adopts its window (found by an id in its saved instance state, else the window whose activity Android destroyed), and after the activity finished, the next one opens a new window (as MAUI does). |
| Windows | Every MAUI window is an activity in a task of its own, as on MAUI's Android backend: `Application.OpenWindow` starts the main activity again with `FLAG_ACTIVITY_NEW_TASK | NEW_DOCUMENT | MULTIPLE_TASK` (and `LAUNCH_ADJACENT` on Android 7+, so it opens beside the current window in split screen or desktop windowing) and the request's state as an intent extra (`SkiaActivity.WindowStateExtra`); the window opens in that activity. Each window is its own entry in recents, labelled with its title (Android 13+). `Application.CloseWindow` finishes the window's activity. Each activity reports its own window's Activated / Deactivated (resumed / paused) and Resumed / Stopped (started / stopped). State restoration: `OnSaveInstanceState` keeps what MAUI's `Window.Backgrounding` saved, which becomes the window's activation state if the process was ended meanwhile. Verified on an emulator with `SKIA_WINDOWS` (below): the second window opens in split screen and closes again. |
| Splash screen | As in MAUI: give the main activity `Theme = "@style/Maui.SplashTheme"` and list a `MauiSplashScreen`. MAUI's Resizetizer (it comes with MAUI's packages, even without `UseMaui`) makes the splash image and color, and MAUI's theme resources are in the APK. `SkiaActivity` holds the window's first draw until Skia has drawn its first frame (5 s at most), so the system splash screen (Android 12+) or the theme's window background stays up instead of an empty surface; the window background then follows the app theme. |
| Surface | A `SurfaceView` with an EGL window surface and Skia Ganesh GL (ES 3, else 2), drawn on the UI thread (where MAUI and the scene live) at the next `Choreographer` frame after the scene asks. |
| Insets | Edge to edge (Android 15+ enforces it): the scene covers the surface above the IME; the system bars and display cutout are `ISkiaWindowHost.SafeAreaInsets`, applied per element as `SafeAreaEdges` ask (see [Safe area](#safe-area-safeareaedges)); the bottom one is dropped while the IME covers it. Status and navigation bar icons follow the theme, also when the app forces one (`UserAppTheme`) after launch. On Android 11–14 the bars are made transparent (a vendor theme such as Samsung's DeviceDefault gives them a solid color and re-applies its light-bar flag when the window attaches, so the appearance is set again after attach). Status bar color as in a native MAUI app: when the activity's theme is a MAUI theme (`Maui.MainTheme`, `Maui.SplashTheme` or one derived from them), the strip under the status bar is drawn in the theme's `colorPrimaryDark` (the app sets it in `Platforms/Android/Resources/values/colors.xml`, MAUI's default is `#1B3147`) and the status bar icons follow that color; other themes show the scene under the bar. |
| Touch | `MotionEvent` pointers, each its own id (pinch works); mouse hover, wheel and pointer icons for desktop-mode and ChromeOS. Exceptions from gesture handlers are reported, not thrown into Android. |
| Drag and drop from other apps | Files and text dragged in from another app (split screen, freeform windows in desktop mode, ChromeOS, Samsung DeX) reach the `DropGestureRecognizer` of the view under the drag: the surface view's `OnDragEvent` takes a drag whose clip description has any MIME type but an intent's, `ACTION_DRAG_ENTERED`/`LOCATION` raise `DragOver` (pixels to units as touch does), `ACTION_DRAG_EXITED`/`ENDED` `DragLeave`, and `ACTION_DROP` answers the system with whether the view there accepts, then asks for `RequestDragAndDropPermissions` and raises `Drop`. Text is the clip items' text (or a link that isn't content); each `content:` (or `file:`) URI is a `SkiaDroppedFile` (`e.Data.Properties["Files"]`) named and sized from `OpenableColumns`, typed by `ContentResolver.GetType`, read by `OpenReadAsync` through `OpenInputStream`, with no `FullPath`. The Impeller and Maui.Graphics Android hosts do the same (shared code in `src/Shared/Android/AndroidExternalDrop.cs`). |
| Text | `OnCreateInputConnection` returns an `InputConnection`: committed and composing (Gboard's preedit) text go to the field, `deleteSurroundingText`/key events become Backspace/Delete, the action key Enter; `EditorInfo` input type from `Entry.Keyboard`, password and multi-line, `IME_FLAG_NO_EXTRACT_UI`. Hardware keys go to the scene first, then type. When the IME inset grows, the focused field is scrolled into view. |
| Media | `AndroidMediaPlatform`: Shiny MediaElement and VideoText play through `MediaPlayer` into a `SurfaceTexture` on the window's GL context, drawn as a `GL_TEXTURE_EXTERNAL_OES` texture in the scene (the surface view is the `ISkiaGpuFrame`). Details: [media-camera-plan.md](media-camera-plan.md#android-host-2026-12-07-mediaelement-and-videotext). Rotated videos are shown upright (the SurfaceTexture transform's turn is applied). |
| Camera | `AndroidCamera` (Camera2, no CameraX): the Shiny CameraView previews through the same SurfaceTexture path (the sensor's turn comes from the transform, the display's rotation is undone on top), JPEG stills turned upright, `MediaRecorder` H.264/AAC `.mp4` recordings with an orientation hint, zoom (`CONTROL_ZOOM_RATIO` or a crop region), torch, and a YUV_420_888 `ImageReader` for frame analysis (barcodes). The app's manifest needs `CAMERA` (and `RECORD_AUDIO`). Details: [media-camera-plan.md](media-camera-plan.md#android-camera-and-frame-analysis-2026-12-07). |
| Other | `Choreographer` ticker, main-`Handler` dispatcher and timers, `ClipboardManager`, light/dark from the configuration, back (also Android 13+'s `OnBackInvokedCallback`, the only path with predictive back) to the scene (Escape: dialogs, popups) then `Window.BackButtonClicked` (navigation, closing the flyout), else the task goes to the background. |
| Web views | Android `WebView`s over the canvas, placed and clipped like the Apple hosts' WKWebViews. HybridWebView serves the page from the app's Android assets at `https://0.0.0.1/` (MAUI's own Android origin) through `WebViewClient.ShouldInterceptRequest`, which puts .NET MAUI's `window.HybridWebView` bridge at the top of every HTML page's head and answers `_framework/hybridwebview.js`; the page's messages come back as `fetch` requests to `https://0.0.0.1/__mauihybrid?...` that the client takes itself (no `addJavascriptInterface`, whose `[Export]` binding the no-reflection rule rules out), and .NET calls into the page with `evaluateJavascript` (an awaited `InvokeJavaScriptAsync` reports back through the same channel). |

## Release builds (iOS: trimmed, ReadyToRun, NativeAOT)

Tried on 2026-12-29 with `SampleSkia` on `net11.0-ios` (the whole gallery, 163 pages) on .NET 11.0.100, iOS SDK 27.2.11039.
.NET 11 builds iOS apps on CoreCLR only: `UseMonoRuntime=true` is refused (`NETSDK1242`), so Mono's full AOT is gone.
An App Store build is either the default CoreCLR Release build (trimmed, composite ReadyToRun, with the interpreter
for code that wasn't precompiled, so nothing is JIT compiled on the device) or NativeAOT (`PublishAot=true`).

| Build | Result |
|---|---|
| Default Release (`TrimMode=partial`, ReadyToRun), `ios-arm64` | Builds with 0 warnings; 125 MB `.app`. Tour 163/163 on an iPhone 15 Pro (iOS 27.2.1) and the simulator, no backend errors. |
| Full trimming (`TrimMode=full`, `SuppressTrimAnalysisWarnings=false`) | No trim or AOT warning from the backend's assemblies. The only errors are in `UXDivers.Popups` (the sample's dialogs, through `Shiny.Maui.Shell.UxDiversDialogs`): IL2026 for `OnIdiomExtension` in its XAML and IL2072 for an `Activator.CreateInstance`. The sample's `NoReflection.props` makes them errors; built past them, the tour passes 163/163 on the simulator. |
| NativeAOT (`PublishAot=true`), `ios-arm64` publish | Builds; an 88 MB `.app` with no managed assemblies left (`.ipa` 125 MB). Tour 163/163 on the iPhone 15 Pro and the simulator, no backend errors. |

ILC reports two methods that "will always throw", both expected:

- `EssentialsInitializer.TrackAndSetAppInfoSecureStorage` in MAUI: the host uses MAUI's portable `Microsoft.Maui` with
  MAUI's own iOS `Microsoft.Maui.Essentials`, and the portable Core calls an `AppInfoSecureStorage(string,
  ISecureStorage)` constructor that the iOS Essentials build has with one more parameter. MAUI only takes that path when
  an app puts its own `IAppInfo` in the container without an `ISecureStorage`. `IosEssentials` always registers
  `ISecureStorage`, so the path never runs. The CoreCLR builds have the same mismatch; it's never reached there either.
- `UXDivers.Popups.Maui.NativePopupManager.ShowPlatformNativeViewAsync`: it calls MAUI's UIKit `ToPlatform`, which
  the portable Core doesn't have. That's the popups' native UIKit presenter; the drawn host doesn't use it.

Recipe:

```bash
# Default CoreCLR Release, device
dotnet build samples/SampleSkia/SampleSkia -f net11.0-ios -c Release -r ios-arm64 -p:CodesignKey="Apple Development: ..." -p:CodesignProvision="..."
xcrun devicectl device install app --device <udid> samples/SampleSkia/SampleSkia/bin/Release/net11.0-ios/ios-arm64/SampleSkia.app
xcrun devicectl device process launch --device <udid> --console --environment-variables '{"SKIA_TOUR":"tour"}' org.shiny.skia.sample
xcrun devicectl device copy from --device <udid> --domain-type appDataContainer --domain-identifier org.shiny.skia.sample \
  --source Documents/tour/000-Home.png --destination /tmp/000-Home.png

# Release on the simulator (same SKIA_TOUR hook through SIMCTL_CHILD_)
dotnet build samples/SampleSkia/SampleSkia -f net11.0-ios -c Release -r iossimulator-arm64
SIMCTL_CHILD_SKIA_TOUR=tour xcrun simctl launch --console-pty <udid> org.shiny.skia.sample
```

NativeAOT: put `<PublishAot>true</PublishAot>` in the **app's** project. Passing `-p:PublishAot=true` on the command
line reaches the backend's portable `net11.0` libraries as well, and the build fails (`NETSDK1203`). `dotnet publish`
needs a device RID; to run NativeAOT on the simulator, build with `-p:_IsPublishing=true -r iossimulator-arm64`.
Delete the RID's `obj` and `bin` folders when switching between trim modes or runtimes. Stale trimmed assemblies
made crossgen2 fail (`TypeLoadException` for `IExternalScopeProvider`), and the app bundle keeps files left over
from the earlier mode.

## Startup (Android, CoreCLR Release)

A device benchmark (telepathy app: Skia ctor-to-first-frame 476–559 ms on Android against 119 ms on iOS, and "MauiApp
built" 60–90 ms behind native Android) led to a measured pass over the Android host's startup, on 2026-12-08. Setup:
`SampleSkia` (`net11.0-android`) in Release with `UseMonoRuntime=false` (composite ReadyToRun), an arm64 API 37 emulator, temporary
compile-time timing marks (ms since `Process.StartElapsedRealtime`, plus `JitInfo` method counts) and `am start -W`,
medians of 15 cold starts with the variants installed side by side under different application ids and launched in
turn. The emulator is a fast arm64 host, so absolute times are well below a phone's; the shares are what count.

**Where the time went (before):** ~60 ms before managed code, ~30 ms host setup in `OnCreate`, ~130 ms `CreateMauiApp`
(mostly the gallery's own XAML resources), ~80 ms building the window and page, then the first frame: EGL and the
GRContext ~5–10 ms, first layout ~55 ms, drawing ~15 ms, flush and swap ~30 ms. Across all of it **3,575 methods were
JIT compiled before the first frame (~210–260 ms of JIT time)**: CoreCLR Release builds are composite ReadyToRun, but
MAUI's targets make it *partial* (`crossgen2 --partial` with MAUI's own `.mibc` profiles, unless
`MauiEnableFullReadyToRun=true`), and those profiles were recorded from MAUI's native Android backend. The drawn
backend, SkiaSharp and the portable MAUI code paths it takes are in none of them, so they ran on the JIT.

**Fix: the backend is ReadyToRun compiled in full.** `buildTransitive/Platform.Maui.Skia.Android.targets` writes a
profile naming every method of each `SkiaReadyToRunAssembly` (the Android SDK's own `GenerateMibcProfile` task, the one
it uses for the app's main assembly) and hands them to crossgen2 with `PublishReadyToRunPgoFiles`. The default list
(`.props`): `Platform.Maui.Skia`, `SkiaSharp`, `HarfBuzzSharp`, `SkiaSharp.HarfBuzz`,
`Microsoft.Maui.Graphics.Skia`, `Microsoft.Maui`, `Microsoft.Maui.Controls` and `Microsoft.Maui.Essentials` (MAUI
resolves every registered Essentials service at startup to bridge DI and the static facades). Apps add their own
assemblies with `<SkiaReadyToRunAssembly Include="MyApp.Shared" />`, or turn it off with
`SkiaReadyToRunBackend=false`. Only CoreCLR Release builds in partial mode are affected (not Debug, Mono, or
`MauiEnableFullReadyToRun`).

| Variant (medians, ms from process start) | JIT'd methods at first swap | First swap | `am start -W` TotalTime | APK |
|---|---|---|---|---|
| Before (MAUI's partial R2R only) | 3,575 | 430 | 480 | 64.4 MB |
| + backend and SkiaSharp assemblies | 2,001 | 374 | 428 | 65.7 MB |
| + `Microsoft.Maui`, `Microsoft.Maui.Controls` | 1,601 | 347 | 403 | 66.7 MB |
| Full ReadyToRun (`MauiEnableFullReadyToRun=true`), 10 runs | 256 | 470 | 536 | 107 MB |

A second run with Essentials added and the font change below, on a busier host: before 476 / 537 ms, after 395 /
468 ms (first swap / TotalTime), 1,404 methods JIT'd. Full ReadyToRun is worse: it takes the JIT down to 256 methods but
loading the 96 MB composite image (per ABI) adds ~170 ms before `OnCreate`, more than the JIT it saves.

**Fix: the system font manager warms up off the UI thread.** `SKFontManager.Default` (it parses the system font
configuration) was created synchronously in `SkiaActivity.OnCreate` to check that `sans-serif` exists; now
`sans-serif` is the default family outright (every Android has it) and the font manager is created on a worker thread
while MAUI starts: 13 → 4 ms on the UI thread, and `CreateMauiApp` (whose app fonts need the font manager) did not
get slower.

**Ruled out (on the emulator):** EGL setup (`eglInitialize`, config, context: ~2–4 ms) and `GRContext.CreateGl`
(~1–5 ms, mostly JIT before the fix) are too small here to be worth a background-thread GL context; a phone's driver
may cost more, unmeasured. The second frame right after the first is real work (the gallery animates), not a duplicate.
Layout runs once per frame (from the code: the second `UpdateLayout` returns at once unless the first asked for more).

**The "first frame" mark.** A page's first `SizeChanged` fires inside the first frame's layout pass (the host lays out
and draws in the same `DrawFrame`), so "SizeChanged plus one dispatcher turn" lands after `eglSwapBuffers` of the first
frame, ~20–25 ms later here (a second, animation frame may run first). The splash screen hold releases on that swap
(`AfterNextFrame`), after which the window draws once more and Android reports it displayed: `am start -W` TotalTime
is ~45–70 ms after the swap. A precise signal is available internally (`AndroidSkiaWindowHost.AfterNextFrame` /
`OnFrameSwapped`); exposing it (or calling `Activity.ReportFullyDrawn()` from it) would be a few lines.

**Still on the JIT** (1,400 methods, ~160 ms of JIT time on the emulator): generic instantiations over framework types
(`Dictionary<(int, int), T>`, `List<(…)>`), `Mono.Android` binding methods, Shiny controls and the app's own assemblies.
The next step would be a real startup profile of a Skia app (`dotnet-pgo` from a trace), shipped like MAUI's.

## Safe area (SafeAreaEdges)

The hosts don't shrink the scene to the safe area any more: the scene gets the whole surface (less the keyboard) and
the thickness of the unsafe band along each edge (`ISkiaWindowHost.SafeAreaInsets`, a default interface member that
is zero on the desktop and web hosts). The core (`SkiaSafeArea`) applies it the way MAUI 10/11's own iOS `MauiView`
and Android `SafeAreaExtensions` do:

- **Regions come from MAUI**, through the public `SafeAreaElementExtensions.GetEffectiveSafeAreaEdges` (no
  reflection): ContentPage, ContentView and Border default to `None`, a Layout to `Container`, a ScrollView to
  `Default`; pages without `SafeAreaEdges` (NavigationPage, TabbedPage, FlyoutPage, Shell) use the legacy
  `ISafeAreaView.IgnoreSafeArea` (`ios:Page.UseSafeArea`, off by default, so `None`). On iOS an unset ContentPage
  also honours `ios:Page.UseSafeArea`, as MAUI's iOS build does (the portable Controls build skips that branch).
- **Per edge**: `None` isn't padded; `Container`, `All` and `Default` are; `SoftInput` alone pads nothing, because the
  hosts keep the keyboard out of the scene for every page (the behaviour from before, which `RevealTextInput`
  relies on).
- **Geometric**: a layout, content view, page or border pads its content by how far its frame (by layout, ignoring
  scrolling and render transforms) reaches into a band. On Android the view's margins are added to its rectangle
  first, as MAUI's Android code does (margin and inset add up); on iOS they aren't (UIKit's view safe area).
- **Once per edge**: an edge an ancestor already padded isn't padded again, and nothing inside a scroll view pads.
- **ScrollView** insets its content instead (`SkiaScrollView.ContentInset`): the content starts clear of the bar
  and the extent leaves room past the trailing band. On iOS it scrolls under the bar (UIKit's content inset); on
  Android it's clipped to the inset (MAUI pads the NestedScrollView, which clips to its padding). An edge left at
  `Default` is inset only along the axis that scrolls, as UIKit's automatic content inset adjustment does on iOS: a
  vertical scroll view gets the top and bottom bands, not the side rails (a horizontal one the reverse; `Both` and
  `Neither` all four). Edges set explicitly (`Container`, `All`) are inset on every side. Android keeps all four.
- A padding that changed during a layout pass asks for another pass (`SkiaRoot.RequestSafeAreaLayout`; a frame
  already runs layout twice), so sizes measured with the old padding settle.

So a default page (page `None`, root layout `Container`) puts its content exactly where it was before, while the
page's and layout's backgrounds now run under the status bar and home indicator as on native MAUI; `None` on the page
and its layout draws edge to edge (the Telepathic MainPage case), and a nested layout left at `Container` (a floating
button stack at the bottom) still clears the home indicator / gesture bar.

Chrome the backend draws runs under the system bars with its content clear of them, as UIKit's and Material's bars
do: the NavigationPage and Shell navigation bar and Shell's top tabs take the top band (and the side rails) into
their height (`SkiaNavigationBar.SafeInsets`), TabbedPage and Shell bottom tabs the bottom band
(`SkiaTabBar.SafeInsets`); the page under them is then clear of that band by geometry. Shell's drawn flyout item
list stays inside the safe area (a header or footer, being MAUI views, pads itself). Drawn popups (dialogs' cards,
picker and menu popups) are placed inside `SkiaRoot.SafeBounds`; a dialog's scrim covers the whole window. A drawn
menu bar sits below the top band. iOS fullscreen (MediaElement) still paints the bands black.

The gallery's **Safe Area** and **Safe Area: edge to edge** pages (Layout section) show it: a teal page with a violet
root layout whose `SafeAreaEdges` the buttons switch, corner labels and a floating button in its own stack. Unit
tests: `tests/Platform.Maui.Skia.Tests/Layout/SafeAreaTests.cs` (a 400x800 window with a 59/34 status bar and home
indicator).

## Running and verifying

The heads share the verification hooks of `samples/SampleSkia/SampleSkia/SkiaVerification.cs`: `SKIA_SNAPSHOT` (first window to
a PNG), `SKIA_PAGE` (open a gallery page), `SKIA_TOUR` (every page to a PNG, then quit), `SKIA_WINDOWS` (Application.OpenWindow opens a second window, both are
written to PNGs in the given folder, the first is activated again and the second closed, each window's lifecycle logged as
`[windows]` lines, then quit; on iOS it needs an iPad). Relative paths go to the app's own folder. `SKIA_AUTH` (`IMPELLER_AUTH`, `MG_AUTH` on the other backends) is the gallery's own
(`SampleGallery/GalleryAuth.cs`, on every native head): a WebAuthenticator sign-in against the given provider URL,
calling back to `skiagallery://callback` (`impellergallery://`, `mggallery://`), logged as an `[auth]` line.

WebAuthenticator is .NET MAUI's own on both hosts (the system sheet on iOS, a Custom Tab on Android): the hosts make
the lifecycle calls it needs. The app registers its callback scheme as any MAUI app does, in Info.plist's
`CFBundleURLTypes` and with a `WebAuthenticatorCallbackActivity` subclass (both in the sample heads). `SKIA_AUTH` uses
an ephemeral session, so iOS shows no "wants to use … to sign in" prompt. Point it at a provider that answers with a
server redirect: Chrome on Android won't follow a script redirect to a custom scheme. On a fresh emulator, Chrome's
first-run screen comes up once before the Custom Tab.

iOS simulator:

```bash
dotnet build samples/SampleSkia/SampleSkia -f net11.0-ios -r iossimulator-arm64
xcrun simctl install booted samples/SampleSkia/SampleSkia/bin/Debug/net11.0-ios/iossimulator-arm64/SampleSkia.app
SIMCTL_CHILD_SKIA_SNAPSHOT=/tmp/ios.png xcrun simctl launch --console booted org.shiny.skia.sample
xcrun simctl io booted screenshot /tmp/sim.png        # the simulator's screen only
xcrun simctl ui booted appearance dark                # live theme switch
SIMCTL_CHILD_SKIA_START_PAGE=shell xcrun simctl launch booted org.shiny.skia.sample  # the Shell demo, flyout open
```

`SKIA_START_PAGE=shell` (`-e SKIA_START_PAGE shell` on Android) opens the Shell demo with its flyout open, for
comparing the flyout with native MAUI's defaults (row height, icon column, selection bar, pane width; see the
readme's "Shell flyout items") without scripting taps.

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
dotnet build samples/SampleSkia/SampleSkia -f net11.0-android -t:Install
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

- **SafeAreaEdges (2026-12-08):** before/after screenshots on the iPhone 18 Pro simulator and a folded Pixel 10
  Pro Fold emulator (API 37): the default pages (gallery home, TabbedPage, Shell) keep every control where it was
  (only the page background now fills the bands, and on iOS a ScrollView's content scrolls under the home
  indicator); the edge-to-edge page draws under the status bar and home indicator / gesture bar with the floating
  button stack still clear of it. Not checked on a device: landscape side rails and the keyboard with `None` pages.
- **Both:** the gallery opens and draws (Metal / GLES), honouring the safe area / system bars; the MAUI ticker animates;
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
  | Autocorrection, capitalization, marked text (CJK) | **Added** with `UITextInput` (2026-12-22): see the text input tests below |
  | Hardware keyboard: letters, arrows, ⌘A, accelerators (⌘⇧B on Menus & Shortcuts) | Pass; unhandled keys were offered to the scene twice (fixed). XCUITest's `typeKey` for Delete/Return delivered no event at all to the app, so those two weren't verified with a hardware keyboard. |
  | Picker, DatePicker (month navigation, day), TimePicker wheels + Done | Pass; **fixed**: lifting a finger after scrolling a picker list picked the row under it |
  | FlyoutPage and Shell flyouts: hamburger, scrim tap | Pass; **added** edge swipe to open and swipe to close (`FlyoutPage.IsGestureEnabled`; Shell with `FlyoutBehavior.Flyout`), as the native iOS flyouts do |
  | Shell bottom tabs, query navigation and back; modals (full window, dialog, tap outside); alerts, action sheet, prompt (keyboard over the dialog) | Pass |
  | Context menu by long press (Menus & Shortcuts) | Pass |
  | CarouselView swipe | Pass |
  | Rotation (landscape and back, with the keyboard up), safe areas | Pass |

  **Text input (UITextInput), 2026-12-22**: `tests/skia-ios-uitests/UITests/TextInputTests.swift`, run on throwaway
  iPhone 17 Pro simulators (iOS 27.2), tapping the soft keyboard's own keys (XCUITest's `typeText` goes around the
  input method):

  | Test | Shows |
  |---|---|
  | `testCapitalizesStartOfSentence` | the keyboard comes up shifted in an empty field; "h", "i" give "Hi" |
  | `testAutocorrectsMisspelledWord` | "theyre" + space becomes "They’re " (a correction and a smart apostrophe) |
  | `testTypingReplacesSelection` | Select All from the edit menu, then typing replaces the selection |
  | `testComposesJapaneseAsMarkedText` | with only the Japanese Romaji keyboard: n-i-h-o-n-n composes にほん as marked text (the field's value stays empty, the composition is drawn underlined with the caret, candidates show); the confirm key commits にほん |
  | `testPicksKanjiCandidate` | the same composition, then tapping 日本 in the candidate bar commits 日本 |

  The Japanese pair runs with `TEST_RUNNER_SKIA_KEYBOARD=ja` on a simulator set up with
  `xcrun simctl spawn <udid> defaults write -g AppleKeyboards -array 'ja_JP-Romaji@sw=QWERTY-Japanese;hw=Automatic'`
  (and `AppleLanguages` `(ja, en)`, then a reboot of the simulator); the others skip there. The rest of the suite
  (bridge, conformance, controls) still passes.

  Screenshots of the key ones (tap, flick, swipe, pull, pinch, keyboard reveal, edit menu, landscape) were taken with
  `simctl io screenshot`; the web views' own input (WKWebView) and Apple Pencil weren't exercised.

Open problems and next steps:

1. **Text input after UITextInput**: the system's own selection UI (`UITextInteraction`: native selection handles and
   the loupe) isn't attached; the drawn field keeps its own caret, selection, double tap and edit menu. Dictation and
   the space bar's caret trackpad go through the protocol but weren't exercised (no microphone in the simulator, and
   XCUITest can't drive the trackpad gesture). Impeller's iOS host is still on `UIKeyInput` (same port to make).
2. **iOS input still unverified**: the HybridWebView bridge, Apple Pencil, hardware Delete/Return (see above), iPad
   pointer and keyboard; the drawn menu bar shows on iPhone too (MAUI's iOS backend ignores `MenuBarItems`; iPadOS 26
   has a system menu bar the host could fill instead).
3. **Multiple windows**: done (see the iOS and Android tables). Not yet: multiple windows on an iPhone (UIKit allows
   one scene there), Stage Manager's per-window size and position (`Window.X` / `Y` / `Width` / `Height` aren't
   applied; UIKit owns the scene's geometry), and a separate activity class for secondary windows on Android (they're
   instances of the main activity).
4. **Accessibility**: UIAccessibility and AccessibilityNodeProvider bridges are in ([accessibility.md](accessibility.md), [accessibility-android.md](accessibility-android.md)); see those pages for what's left.
5. **Rendering**: Vulkan or Graphite on Android, Graphite Metal on iOS. iOS Release builds (trimmed, ReadyToRun and
   NativeAOT) pass the tour on the simulator and a device: [Release builds (iOS)](#release-builds-ios-trimmed-readytorun-nativeaot).
6. **Text**: emoji with a variation selector (U+FE0F, e.g. the gallery's 🖥️ headers) draw a missing-glyph box on
   Android; the iOS monospaced fallback isn't monospaced. Both are the core's font fallback.
7. **Shared swap targets**: the three hosts' `SkiaPortablePackage` targets differ only in the platform name and the
   SDK's post-processing folders; one shared file could serve them.
