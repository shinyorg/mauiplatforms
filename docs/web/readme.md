# Platform.Maui.Web

A .NET MAUI backend for the browser. Your MAUI app runs on WebAssembly and renders **real DOM
elements** — no Blazor, no Razor components, no canvas-drawn UI. It follows the structure and
lessons of the backends in [dotnet/maui-labs](https://github.com/dotnet/maui-labs/tree/main/platforms)
(Linux GTK4, macOS AppKit, WPF). Part of [shinyorg/mauiplatforms](../../readme.md).

> **Status:** experimental.

![The SampleWeb gallery](images/home.png)

| | | |
|---|---|---|
| ![Controls](images/controls.png) | ![Pickers in the dark theme](images/pickers-dark.png) | ![Shapes as SVG](images/shapes.png) |
| ![CollectionView](images/collectionview.png) | ![GraphicsView](images/graphics.png) | ![DisplayAlert](images/dialog.png) |

| Package | Purpose |
|---|---|
| `Platform.Maui.Web` | Handlers, hosting, dispatcher, fonts, dialogs, theming, build targets |
| `Platform.Maui.Web.Essentials` | MAUI Essentials implemented with browser APIs |
| `Platform.Maui.Web.SkiaSharp` | SkiaSharp's `SKCanvasView`, drawn by Skia on WebAssembly (`UseSkiaSharpWeb()`; needs the `wasm-tools` workload). See the [main readme](../../readme.md#skiasharp) |
| `Platform.Maui.Web.Maps` | MAUI's `Map` control (`Microsoft.Maui.Controls.Maps`), drawn by Leaflet with OpenStreetMap tiles; no API key (`UseMauiMapsWeb()`). See the [main readme](../../readme.md#maps) |
| `Platform.Maui.Web.WebOS` | LG webOS TV apps (webOS 6+, 2021 TVs): the remote (arrows move focus, OK presses, Back goes back, colour and media keys) and `dotnet publish` writing the `.ipk`. See [webOS](webos.md) |
| `Platform.Maui.Web.Sdk` | MSBuild SDK for a MAUI single project that also targets `net11.0-browser`. See [Single project](#single-project-the-browser-as-another-target-framework) |

Everything targets **`net11.0-browser`**, the .NET SDK's browser platform, from 0.8.0 on. See
[Migrating to 0.8.0](#migrating-to-080).

## Getting started

A web-only app is a `Microsoft.NET.Sdk.WebAssembly` project. To add the browser to an existing MAUI
app instead, see [Single project](#single-project-the-browser-as-another-target-framework).

```xml
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0-browser</TargetFramework>
    <OutputType>Exe</OutputType>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <ApplicationId>com.example.myapp</ApplicationId>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationDisplayVersion>1.0.0</ApplicationDisplayVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Web" Version="..." />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="..." />
  </ItemGroup>
</Project>
```

```csharp
// Program.cs
public class MyWebApp : WebMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
    public static Task Main() => new MyWebApp().RunAsync();
}

// MauiProgram.cs
var builder = MauiApp.CreateBuilder();
builder
    .UseMauiAppWeb(_ => new App())          // instead of UseMauiApp<App>()
    .UseWebEssentials()
    .ConfigureFonts(f => f.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));
return builder.Build();
```

`wwwroot/index.html` loads `main.js`, which starts the runtime:

```js
import { dotnet } from './_framework/dotnet.js';
const { runMain } = await dotnet.create();
await runMain();
```

Then `dotnet run` (dev server with debugging) or `dotnet publish -c Release` (static files —
host `wwwroot/` anywhere). See [`samples/SampleWeb`](../../samples/SampleWeb): a 32-page gallery whose
pages are ported from the maui-labs [Linux GTK4 sample](https://github.com/dotnet/maui-labs/tree/main/platforms/Linux.Gtk4/samples),
in the same `FlyoutPage` + `CollectionView` menu structure (with emoji icon tiles), plus a live
GraphicsView hero, a docked sidebar on wide windows, an overlay menu on phones, and live
light/dark switching. It is themed with MAUI implicit styles and dynamic resources.

`MauiImage`, `MauiFont`, `MauiAsset` and `MauiIcon` items (default globs under `Resources/`) are
served from the site root. SVG images are served as SVG, and `Source="dotnet_bot.png"` resolves
to `dotnet_bot.svg` exactly as on the other platforms.

They are served by name, not by their path under `Resources/`:

| Item | Default glob | Served at |
|---|---|---|
| `MauiImage` | `Resources/Images/**` | `/{name}.{ext}` (a `Link` sets the name) |
| `MauiFont` | `Resources/Fonts/**` | `/{file}` |
| `MauiAsset` | `Resources/Raw/**` | `/{LogicalName}`, or its path under `Raw/` |
| `MauiIcon` | `Resources/AppIcon/appicon.svg` (or `.png`) | `/favicon.{ext}` and `/appicon.{ext}` |
| `MauiSplashScreen` | `Resources/Splash/splash.svg` (or `.png`) | `/maui-splash.{ext}` (see [Splash screen](#splash-screen)) |

So `Resources/AppIcon/appicon.svg` is linked from `index.html` as `<link rel="icon" href="favicon.svg" />`,
not `Resources/AppIcon/appicon.svg`. Any other file you want served as-is goes in `Resources/Raw/`
(or `wwwroot/`).

### Splash screen

The app's `MauiSplashScreen` is its web splash screen too: the image, centred on its `Color` at its
`BaseSize`, as on the other platforms. `DarkColor` is the background when the browser prefers a dark color
scheme (`prefers-color-scheme: dark`).

```xml
<MauiSplashScreen Include="Resources\Splash\splash.svg" Color="#512BD4" DarkColor="#1B1033" BaseSize="128,128" />
```

In a web-only project with `EnableDefaultMauiResourceItems` on (the default), `Resources/Splash/splash.svg`
(or `.png`) is picked up without the item; add the item to set its color and size.

It's on screen before .NET downloads and fades out once the first window is displayed:

- **Before .NET loads:** the image and its settings go into the runtime config, which the WebAssembly
  runtime loads first. `Platform.Maui.Web`'s library initializer then adds a `#maui-splash` element to
  whatever `index.html` you have, before any assembly downloads. Platform.Maui.Web.Sdk's default page
  renders the element in the HTML itself, so it's there on the first paint. A page that has its own
  `#maui-splash` element keeps it.
- **Your own `index.html`:** the splash screen appears once the runtime config has loaded, a moment
  after the first paint. Give `<body>` the splash `Color` as its background so the page doesn't flash
  another color first, and drop any "Loading…" placeholder: the splash screen covers it. To have it
  on the first paint, put the element in the page yourself:
  `<div id="maui-splash" aria-hidden="true" style="--maui-splash-color: #512BD4"><img src="maui-splash.svg" alt="" style="width: 128px; height: 128px"></div>`.
- **Fonts:** the app's `MauiFont` files are fetched while the runtime loads, and the splash screen waits for them to
  load (at most 3 s), so the first screen doesn't redraw in its fonts a moment after it appears.
- **Hiding:** by default the splash screen fades out after MAUI's first frame. Control it from code
  with `WebSplashScreen` (`Microsoft.Maui.Platform.Web`):

```csharp
// MauiProgram.cs (inside #if BROWSER in a single project)
WebSplashScreen.KeepVisibleUntil(catalog.LoadAsync());   // also wait for this task

WebSplashScreen.AutoHide = false;                        // or hide it yourself...
WebSplashScreen.Hide();                                  // ...whenever the app is ready
```

- **Styling:** its rules have zero specificity, so any `#maui-splash` rule of your own wins. The
  background is the `--maui-splash-color` custom property (`--maui-splash-dark-color` in dark mode), the
  image is `#maui-splash img`, and the fade
  is the `opacity` transition to `#maui-splash.maui-splash-hidden` (none under `prefers-reduced-motion`).
- **Turning it off:** `<MauiWebSplashScreen>false</MauiWebSplashScreen>`, or no `MauiSplashScreen` item.

`Color` and `DarkColor` take a CSS color name or hex (`#RGB`, `#RRGGBB`, or MAUI's `#AARRGGBB`).
`TintColor`, `DarkFile` and `DarkTintColor` aren't applied on the web: the same image is shown in both
color schemes.

## How it works

- **Zero reflection, AOT and trim safe.** Like every backend in this repo ([AGENTS.md](../../AGENTS.md)), the web
  packages use no reflection at all, and the build enforces it ([`eng/NoReflection.props`](../../eng/NoReflection.props):
  banned reflection APIs and the trim/AOT warnings are errors). Handlers and services are registered with
  factories, the app with one too (`UseMauiAppWeb(_ => new App())`), dialogs go through MAUI's keyed delegates, taps
  and pointers through MAUI 11's public `Send*` methods, the app's identity through `runtimeconfig.json`, and an
  assembly's SVG images are registered by a module initializer the build generates. `IsAotCompatible` is set.
- **A locked public API.** `PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt` in each package's project
  ([`eng/PublicApi.props`](../../eng/PublicApi.props)): adding or removing public API without listing it fails the build.
- **One DOM element per handler.** Every platform view is a `WebElement` wrapping a `JSObject`.
  All DOM access goes through one JS module (`wwwroot/maui-web.js`) bound with `[JSImport]`
  ([`Interop/Dom.cs`](../../src/Platform.Maui.Web/Interop/Dom.cs)).
- **MAUI does the layout.** Elements are absolutely positioned; MAUI's cross-platform layout
  managers compute every frame, so Grid, FlexLayout, AbsoluteLayout and custom layouts behave as
  they do on other platforms. Leaf controls are measured synchronously in the DOM (the browser
  runtime is single-threaded, so that's safe), with results cached per handler and invalidated
  on property changes and font loads.
- **One layout pass per frame.** Measure invalidations are coalesced into a single
  `requestAnimationFrame` pass per window (`WebLayoutScheduler`); the window is driven by a
  `ResizeObserver`.
- **The JS event loop is the UI thread.** `WebDispatcher` queues with a `MessageChannel`,
  timers map to `setTimeout`/`setInterval`, and animations tick on `requestAnimationFrame`
  (honoring `prefers-reduced-motion`).
- **Native where the browser has it.** Inputs are `<input>`/`<textarea>`/`<select>`, dialogs are
  `<dialog>`, WebView is an `<iframe>`, shapes and Border strokes are SVG, GraphicsView is a 2D
  canvas fed by a recorded command buffer (one interop call per draw).
- **Fonts.** `ConfigureFonts` registrations load through the CSS Font Loading API. Variable fonts
  are detected (by their `fvar` table) and registered with their full weight range, and
  `FontImageSource` glyphs wait for pending fonts before rasterizing.
- **Measurement ignores transforms.** Sizes come from the element's used (computed) size, so
  text measured inside an animating or scaled container isn't measured short.
- **Theme.** Light/dark follows `prefers-color-scheme`; `Application.UserAppTheme` overrides it.
  Colors are CSS custom properties in `maui-web.css`, so the default look is easy to restyle.

## Lessons from maui-labs, applied

| Lesson (maui-labs) | Here |
|---|---|
| Essentials static `Default` facades need the internal `SetDefault` ([#34100](https://github.com/dotnet/maui/issues/34100), labs #573) | Fixed in .NET MAUI ([#35068](https://github.com/dotnet/maui/pull/35068)): services registered in DI are bridged to the facades at `Build()`. The backend only registers them, as maui-labs' GTK and AppKit backends do on net11; a registration that captured the platform-neutral implementation before `Build()` is pointed at the web one |
| `AppInfo` is read by Controls even without Essentials | Core registers `WebAppInfo` in `UseMauiAppWeb`; .NET MAUI bridges it to `AppInfo.Current` |
| `IAlertManagerSubscription` is internal and moved in MAUI 10.0.70 ([#34104](https://github.com/dotnet/maui/issues/34104), labs #575) | Not used: the dialogs are the keyed `Microsoft.Maui.Controls.DisplayAlert` / `DisplayActionSheet` / `DisplayPrompt` delegates MAUI's AlertManager looks up (its public backend convention, as on the drawn backends). Nothing internal, no reflection, nothing that can fail at startup; a unit test fails if MAUI changes the keys |
| AlertManager subscribes when the window's page gets a handler | `WindowHandler.MapContent` converts the page after the window has its context, so the subscription finds the keyed dialogs (the context's service provider passes keyed lookups through) |
| Controls registers concrete Shape types | Each shape type is registered, not the `Shape` base |
| Don't fake security (labs #717) | `SecureStorage` throws `PlatformNotSupportedException`; unsupported features throw `FeatureNotSupportedException` |
| Version tracking must not consume first-launch state at startup (labs #573) | Deferred until first use |
| Async UI continuations must stay on the UI thread (labs #577) | Single-threaded runtime: continuations run on the JS event loop |
| Window titles are owned by `Window.Title` (labs #583) | `document.title` follows `Window.Title` only |
| Template/package versions drift (labs #534, #536) | MAUI version pinned in `Directory.Build.props` |
| Resizetizer has no extension points ([#34222](https://github.com/dotnet/maui/issues/34222)) | `buildTransitive` targets deploy resources as static web assets; SVG needs no rasterizing |
| Layout views re-measure at their arranged size before arranging children (iOS `MauiView.LayoutSubviews`) | `LayoutHandler`/`ContentViewHandler` re-measure when the frame differs from the last measure; otherwise max-width or re-aligned layouts arrange children at stale sizes |
| Controls registers stub handlers for many types, interfaces included | A unit test resolves every registered type after `UseMauiAppWeb` and fails if any still maps to a MAUI stub (it caught `IContentView`/`ContentPresenter`, plain `Page`, `HybridWebView` and menu items) |
| FlyoutPage decides split mode and rejects `IsPresented` changes that disagree | The handler follows `ShouldShowSplitMode`; apps choose `Split`/`Popover` for responsiveness |
| Async navigation failures vanish inside MAUI tasks | NavigationPage navigation errors are written to the console before rethrowing |
| Gesture events are raised through `Send*` methods | MAUI 11's public `TapGestureRecognizer.SendTapped` and `PointerGestureRecognizer.SendPointer*`; public controller interfaces for Pan |

## What's supported

**Pages & navigation:** ContentPage, NavigationPage (toolbar items, back button, bar colors),
TabbedPage (top tabs on wide viewports, bottom on phones), FlyoutPage (docked when split, otherwise
an overlay with a dismissing backdrop), Shell (flyout with header/footer/content, items, routes, `GoToAsync`, pushed pages, top
and bottom tabs, back button behavior), modal pages (full-window, or centered dialogs sized explicitly or to their content via
`WebPage.SetModalPresentationStyle`, mirroring the GTK backend's `GtkPage`), DisplayAlert /
DisplayActionSheet / DisplayPromptAsync.

**Page transitions:** navigation animates as on iOS and Android. A page pushed on a NavigationPage or
a Shell section slides in from the right over the previous page, which shifts a little to the left and
fades; a pop slides the top page back out to the right. Full-window modal pages slide up from the bottom
and back down when popped, and dialog modals fade in and out over their backdrop. Right-to-left windows
(`FlowDirection.RightToLeft`) mirror the slide. `PushAsync`, `PopAsync`, `PushModalAsync` and
`PopModalAsync` complete once the animation has ended; pass `animated: false`, or turn on the
operating system's reduce-motion setting (`prefers-reduced-motion`), and pages change at once. The page
leaving takes no input while it animates, and neither does the navigation bar. Switching tabs, flyout
items or Shell items doesn't animate.

**Browser Back and Forward:** the browser's Back button (and the back gesture of mobile browsers)
steps back through the app the way Android's Back button does. An open popover flyout closes, and
otherwise `IWindow.BackButtonClicked` runs, so the top modal pops, NavigationPage and Shell pop,
and pages that override `OnBackButtonPressed` handle it first. The backend keeps one history entry
per step Back can take (modals, pushed pages, an open popover flyout); in-app back removes the
matching entries, and Back on the root page leaves the site. Set `WebHistory.IsEnabled = false`
before the window is created to manage browser history yourself.

**Page URLs:** in a Shell app the URL hash is the Shell's location (`//main/settings` is
`#/main/settings`) and follows navigation, so every page can be linked to, bookmarked and reloaded.
Opening the site with such a hash, or typing one into the address bar, navigates the Shell there.
Set `WebHistory.SyncsShellRoute = false` to keep the URL to yourself.

**Multiple windows:** the page's first window fills the viewport; each window opened with
`Application.OpenWindow` floats above it in a frame with its title, a close button and a resize
handle. The frame follows `X`, `Y`, `Width`, `Height` and the minimum and maximum sizes, reports
moves and resizes back to the `Window`, and raises `Activated`/`Deactivated` as focus moves between
windows and `Destroying` when it closes (`Application.CloseWindow`, or its close button).
`Application.ActivateWindow` brings a window to the front.

**HybridWebView:** the page (`HybridRoot`/`DefaultFile`, from `Resources/Raw`) runs in a same-origin
iframe, with .NET MAUI's `window.HybridWebView` API: `InvokeDotNet` (through
`SetInvokeJavaScriptTarget`), `SendRawMessage` both ways and the `HybridWebViewMessageReceived`
event, `InvokeJavaScriptAsync` and `EvaluateJavaScriptAsync`. Pages written for the native
platforms run unchanged; their `_framework/hybridwebview.js` script is served by the backend.

**Handler customizations:** the web handlers for Entry, Editor, SearchBar, Label, Slider, Switch,
CheckBox, Picker, DatePicker and TimePicker implement .NET MAUI's handler interfaces and chain its
mappers, so `Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("MyKey", …)` runs in the
browser too, with `handler.PlatformView` being the `WebElement` (style it under `#if WEB`).
Changes to a built-in key (`ModifyMapping(nameof(ISlider.Value), …)`) don't reach the web mapping.
A custom handler derives from `WebElementHandler<TView, WebElement>`: on plain `net11.0`,
`ViewHandler<TView, TPlatformView>` measures nothing and positions nothing.

**Keys:** MAUI has no portable key-down event, so a handler that needs physical keys subscribes on its
element with `WebElement.OnKeyDown(Func<WebKeyEvent, bool>)`. A `WebKeyEvent` carries the DOM `key` and
`code`, the modifiers (`Command` is ⌘ or Ctrl, but not Ctrl+Alt, which is AltGr), auto-repeat, and whether
the input held no text. Return true when the key was handled: the browser's default action (deleting,
moving the caret, moving focus on Tab) is cancelled and the press goes no further. Keys an IME is composing
never arrive. A handler deriving from a built-in one (`EntryHandler`) adds its subscription in
`ConnectHandler` through `Track(...)`. `src/Shiny.Maui.Controls.Office.Web` is an example: it routes
Backspace, the arrows and shortcuts from the Shiny Office editors' hidden entry into the editors.

**Menus:** `Page.MenuBarItems` (merged with the Shell's by .NET MAUI) appear in a menu bar along the
top of the window, as on Windows; it's hidden on phone-sized viewports, as phones have none. Menus
hold MenuFlyoutItems (with icons), MenuFlyoutSubItems and separators, built when they open, so
`Text` and `IsEnabled` changes show. `FlyoutBase.ContextFlyout` opens the same menus on right-click
(or a long press on touch screens). `KeyboardAccelerators` on the menu bar's items run them from the
keyboard and show next to them; on a Mac, a `Ctrl` shortcut is pressed with ⌘ and shown as ⌘.

**Unhandled exceptions** (an `async void` event handler, a dispatched action, a timer) are written to
the console with their .NET stack and raised through `WebMauiApplication.UnhandledException`; the
app keeps running, since on WebAssembly letting one through ends the .NET runtime for the page. Entries are added as the app
navigates, normally right after a tap. Browsers skip entries a page adds without a user gesture,
so pages an app pushes on its own long after a tap may be skipped by Back.

**Controls:** Label (FormattedText, HTML, line breaks, MaxLines, decorations, transforms),
Button, ImageButton, Entry, Editor (auto-size), SearchBar, CheckBox, Switch, RadioButton, Slider, Stepper, ProgressBar, ActivityIndicator, Picker, DatePicker, TimePicker,
Image (file, URI, stream, font glyph), BoxView, Rectangle/Ellipse/Line/Path/Polygon/Polyline,
Border, Frame, ScrollView (ScrollToAsync, Scrolled), CollectionView (templates, selectors,
grouping, header/footer, empty view, linear/grid, selection + `Selected` visual state, scroll
events, RemainingItemsThreshold, ScrollTo), CarouselView + IndicatorView, GraphicsView,
WebView, RefreshView (pull to refresh), SwipeView (drag or `Open`/`Close` reveals its items; `SwipeTransitionMode`
Reveal and Drag), ContentView/ControlTemplate, all layouts.

**Common view properties:** background (solid/gradient), opacity, visibility, IsEnabled,
shadow, clip (any geometry via `clip-path`), transforms and anchors, z-index, flow direction,
input transparency, tooltips, semantics (`aria-*`), AutomationId (`data-automation-id`),
focus, VisualStateManager (PointerOver, Focused, Disabled, Selected), Tab order
(`WebSemanticProperties.TabIndex` / `IsTabStop` set `tabindex`: .NET MAUI 11 has no TabIndex of its own; a positive
TabIndex comes before the rest, lowest first, as HTML orders it).

**Text input:** `Keyboard` sets `inputmode`, `ReturnType` sets `enterkeyhint`; Return raises `Completed` (and so
`ReturnCommand`), and on a Next field focuses the next text field in Tab order, as MAUI's Entry does natively.

**Gestures:** Tap (taps required, primary/secondary), Pan, Swipe, Pointer, Pinch, Drag and Drop.

- **Pinch:** two touches on the view, a trackpad pinch (Ctrl + wheel in Chromium and Firefox, gesture events in
  Safari) or Ctrl + mouse wheel. `PinchGestureUpdatedEventArgs.Scale` is the change since the last update, as on the
  native platforms, and `ScaleOrigin` is the center as a fraction of the view. A pinch cancels a pan in progress on the
  same view. A view with a pinch (or pan) takes every touch on it: the page doesn't scroll or zoom under it.
- **Drag and drop:** a mouse or pen drag starts once the pointer moves a few pixels; a touch drag after the finger is
  held still for half a second (a quicker move scrolls the list instead). A translucent copy of the view follows the
  pointer. `DragOver`/`DragLeave`/`Drop` go to the nearest view under the pointer whose `DropGestureRecognizer` has
  `AllowDrop`, and `DropCompleted` to the source; Escape cancels. `DragOver`'s `AcceptedOperation = None` refuses
  the drop.
- **Dropping from outside the page:** a view with a `DropGestureRecognizer` also takes files from the desktop and text
  or links from other apps. The text is in `e.Data.GetTextAsync()`; files are in
  `e.Data.Properties["Files"]` (`WebDroppedFile.PropertyKey`) as a list of `WebDroppedFile` (`FileName`,
  `ContentType`, `Size`, `OpenReadAsync()`, and `FullPath`, always null: a browser gives a dropped file no path).
  The drawn backends' dropped files (`SkiaDroppedFile`, `ImpellerDroppedFile`, `MgDroppedFile`) have the same members
  under the same key, so a drop handler reads the same on every backend; their web heads take drops on the canvas the
  same way (the page keeps each File and copies its bytes into .NET when the app opens it). `Release()` lets the page
  forget a file once the app is done with it.
- **Pull to refresh:** a downward drag that starts while the content under it is scrolled to its top pulls the
  content down; let go past the threshold and `IsRefreshing` turns true (which runs `Command` and raises
  `Refreshing`). Works with touch, pen and mouse; `IsEnabled` and `IsRefreshEnabled` turn it off.
- **SwipeView's `SwipeTransitionMode`:** MAUI only reads it on iOS and Android (as a platform-specific), so the web
  backend honors those: `ios:SwipeView.SwipeTransitionMode="Drag"` (or the Android one) slides the items in with the
  content instead of uncovering them in place.

**Essentials** (`UseWebEssentials()`):

| Supported | Unsupported (throws / `IsSupported == false`) |
|---|---|
| AppInfo, DeviceInfo, DeviceDisplay (incl. KeepScreenOn via Wake Lock), Preferences (localStorage), FileSystem (in-memory VFS + package files over HTTP), VersionTracking, Connectivity, Battery, Clipboard, Browser, Launcher, Share (Web Share API, with fallbacks), Map, Email/PhoneDialer/Sms (URI schemes), Geolocation, Accelerometer, Gyroscope, Compass, OrientationSensor, Magnetometer (Generic Sensor API), TextToSpeech, Vibration, HapticFeedback, FilePicker, MediaPicker, Contacts.PickContactAsync (Contact Picker API), SemanticScreenReader, WebAuthenticator (popup or redirect, see below) | SecureStorage, Barometer, Screenshot, Flashlight, Geocoding, AppActions, Contacts.GetAllAsync, AppleSignInAuthenticator (not registered) |

Browser rules apply: file/media pickers, clipboard reads, sharing and motion-sensor permission
prompts (iOS) must start from a user gesture. FileSystem directories live in memory and are lost
on reload. Filter FilePicker with an `<input accept>` string: `FilePicker.Default.PickAsync("image/*")`
(`WebFilePickerExtensions`). MAUI's `FilePickerFileType` can't be created on `net11.0` (its type
initializer throws), so `PickOptions.FileTypes` can't carry a filter there.

### WebAuthenticator

`WebAuthenticator.Default.AuthenticateAsync` works in every browser backend (DOM, Skia, Impeller, Maui.Graphics). A
browser has no custom URL schemes and nothing to listen on, so the identity provider redirects to a page on the app's
own origin: `maui-auth-callback.html`, which `Platform.Maui.Web.Essentials` serves from the site root.
`WebAuthenticatorWeb.CallbackUrl` resolves it against the page's base URI (`https://example.com/maui-auth-callback.html`,
or `/myapp/maui-auth-callback.html` under a sub-path). Pass it as the callback and register it with the identity
provider, or have your auth server redirect there instead of to `myapp://`:

```csharp
var callback = OperatingSystem.IsBrowser() ? WebAuthenticatorWeb.CallbackUrl : new Uri("myapp://");
var result = await WebAuthenticator.Default.AuthenticateAsync(new Uri(authUrl), callback);
var code = result.Properties["code"];   // query and fragment values both land in Properties
```

- **Popup (the default).** The sign-in opens in a popup window, the browser's version of the native sign-in sheet.
  The callback page hands its URL back on a `BroadcastChannel` (with `localStorage` as a fallback) and closes. That
  works even when the provider sends `Cross-Origin-Opener-Policy: same-origin`, which cuts the popup off from
  `window.opener`, as Google and Microsoft do. **Call it from a tap or click.** Without a recent user gesture the
  browser blocks the popup, and the call throws `WebAuthenticatorPopupBlockedException` (a `TaskCanceledException`).
- **Redirect.** Set `WebAuthenticatorWeb.Mode = WebAuthenticatorMode.Redirect` and the tab itself goes to the provider
  and comes back. The app starts again, so the task `AuthenticateAsync` returned never completes: read the result as
  the app starts with `WebAuthenticatorWeb.TryGetRedirectResult(out var result)`, which returns it once. The default
  mode, `Auto`, uses a popup everywhere except a web app added to an iOS home screen, where popups open in a separate
  Safari context that can't hand the result back.
- **Cancelling.** Pass a `CancellationToken`. Once the popup reaches most identity providers the browser no longer
  says whether it's still open, so closing it isn't noticed. A sign-in left that way ends after
  `WebAuthenticatorWeb.Timeout` (10 minutes; `Timeout.InfiniteTimeSpan` turns it off). A second call cancels the first.
- The authentication URL is used as given (unlike the Windows and Linux loopback implementations, nothing is added
  to `redirect_uri`), and `PrefersEphemeralWebBrowserSession` is ignored. A callback with a custom scheme, or on
  another origin, throws `ArgumentException` naming `WebAuthenticatorWeb.CallbackUrl`.
- The gallery's Essentials page (Location, Sensors & Speech) signs in against a demo provider (`webauth/demo-signin.html`), and
  `tests/browser/auth-tour.mjs` covers popup, fragment, COOP, blocked, cancelled and redirect sign-ins on any
  published head.

## Single project: the browser as another target framework

A MAUI single project can build for the browser the way it builds for Android or iOS: add
`net11.0-browser` to `TargetFrameworks` and use the `Platform.Maui.Web.Sdk` MSBuild SDK.

To start a new one, use the template:

```bash
dotnet new install Platform.Maui.Web.Templates
dotnet new maui-browser -n MyApp
```

To convert an existing app, change its project like this:

```xml
<Project Sdk="Platform.Maui.Web.Sdk/0.8.0">
  <PropertyGroup>
    <TargetFrameworks>net11.0-android;net11.0-ios;net11.0-maccatalyst;net11.0-browser</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <UseMaui>true</UseMaui>
    <SingleProject>true</SingleProject>
    <ApplicationTitle>My App</ApplicationTitle>
    ...
  </PropertyGroup>
  <ItemGroup Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'browser'">
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="0.8.0" />
  </ItemGroup>
</Project>
```

```csharp
// Platforms/Browser/Program.cs: compiled for net11.0-browser only, like Platforms/Android for Android
public class MyWebApp : WebMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
    public static Task Main() => new MyWebApp().RunAsync();
}

// MauiProgram.cs: shared, with the browser as one more platform
var builder = MauiApp.CreateBuilder();
#if BROWSER
builder.UseMauiAppWeb(_ => new App()).UseWebEssentials();
#else
builder.UseMauiApp<App>();
#endif
```

`dotnet build -f net11.0-browser`, `dotnet run -f net11.0-browser` (the WebAssembly dev server) and
`dotnet publish -f net11.0-browser -c Release` work as for any other target framework.

What the SDK does:

- **Builds the browser target framework with the WebAssembly SDK** (`Microsoft.NET.Sdk.WebAssembly`)
  and every other target framework with `Microsoft.NET.Sdk`. A NuGet package can't make that choice,
  because its build files are imported too late, so it takes an MSBuild SDK, as `Uno.Sdk` does.
- **References `Platform.Maui.Web`** for the browser target framework, at the SDK's own version. Set
  `MauiWebImplicitPackageReference` to `false` to reference it yourself.
- **Supplies `index.html` and `main.js`** when the web root has no `index.html`. The page is
  titled with `ApplicationTitle`, uses the `MauiIcon` as its favicon, and shows the `MauiSplashScreen`
  from its first paint. Add your own `index.html` to the web root to replace it.
- **Gives the browser its own web root** when `Platforms/Browser/wwwroot/` exists: its files are served
  from the site root, and the project's `wwwroot/` is left out of the browser build. Use it when
  `wwwroot/` belongs to the other platforms, such as BlazorWebView's content. `MauiWebRoot` names a
  different folder.
- **Keeps `Platforms/Browser/` out of the other builds**, XAML included. MAUI's single project leaves
  other platforms' C# out of each build but compiles every platform folder's XAML, so a browser page
  that replaces a shared one would otherwise clash with it on Android or iOS.
- **Turns on `AllowUnsafeBlocks`** for the browser target framework, which `[JSImport]` interop needs.

`Platform.Maui.Web` registers `Platforms/Browser/` with MAUI's single project, through MAUI's
`MauiPlatformSpecificFolder` extension point. `MauiImage`, `MauiFont`, `MauiAsset` and `MauiIcon`
items are the project's own; MAUI's processing leaves the browser build alone, and they are served
from the site root as in a web-only app.

Things to know:

- **Use `<TargetFrameworks>` (plural)**, even for one target framework. The SDK picks the WebAssembly
  SDK from the target framework of each inner build, which a single `<TargetFramework>` doesn't have
  yet when the SDK is chosen. The build stops with `MAUIWEB001` if you use the singular.
- **Conditions in the project body** can't test `$(TargetPlatformIdentifier)`, because the SDK sets
  it after the body is read. Test `$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)'))`,
  as MAUI's template does.
- **Pin the SDK version** in the `Sdk` attribute or in `global.json`'s `msbuild-sdks`.
- **Need the Razor SDK** (BlazorWebView's `.razor` components) on the other platforms? List both SDKs,
  this one first: `<Project Sdk="Platform.Maui.Web.Sdk;Microsoft.NET.Sdk.Razor">`, with the version
  in `global.json`. Each .NET SDK skips the base SDK another has already imported. BlazorWebView has
  no browser build, so leave the components and its package out of the browser target framework:

```xml
<ItemGroup Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'browser'">
  <Compile Remove="Features\Blazor\**" />
  <MauiXaml Remove="Features\Blazor\**" />
  <RazorComponent Remove="**\*.razor" />
  <Content Remove="**\*.razor" />
</ItemGroup>
```

  A page that stands in for a removed one goes in `Platforms/Browser/`, with the same class name.
- **`Microsoft.Maui.Controls` must be at least the version `Platform.Maui.Web` needs** (11.0.10 for
  0.8.0). MAUI's template references `$(MauiVersion)`, the installed workload's version, which can be
  older. NuGet then reports a downgrade (`NU1605`). Reference the newer version explicitly.

[`samples/SampleSingle`](../../samples/SampleSingle) is a Mac Catalyst and browser app built this way.
It uses [`samples/SampleLibrary`](../../samples/SampleLibrary), a multi-targeted library that ships
web assets.

## Shipping web assets from a library

A library ships JavaScript, TypeScript, CSS, images and other files to web apps the way a Blazor
library does: **everything under its `wwwroot/` is a static web asset.** The app serves those files at
`_content/{PackageId}/`, publishes them to its `wwwroot`, and fingerprints and compresses them. This
works whether the library is a project reference or a package, including transitive references.
Nothing is embedded in the assembly. Blazor libraries don't embed these files either; the SDK
explicitly removes `wwwroot/**` from embedded resources.

Use the static web assets SDK. It's the SDK Blazor libraries build on, without Razor:

```xml
<Project Sdk="Microsoft.NET.Sdk.StaticWebAssets">
  <PropertyGroup>
    <TargetFrameworks>net11.0-android;net11.0-ios;net11.0-browser</TargetFrameworks>
    <UseMaui>true</UseMaui>
    <SingleProject>true</SingleProject>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
  </PropertyGroup>
  <ItemGroup Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'browser'">
    <PackageReference Include="Platform.Maui.Web" Version="0.8.0" />
  </ItemGroup>
</Project>
```

`Microsoft.NET.Sdk.Razor` works too. The files are packed once for all target frameworks, and apps
on other platforms ignore them.

**Loading a module.** `Platform.Maui.Web` generates an internal `MauiWebAssets` class in the
library's root namespace. It holds the path of each file under `wwwroot/`, named after the file
(`wwwroot/lib/chart.min.js` is `LibChartMinJs`). `WebAssets.ImportModuleAsync` imports a module
once, resolved against the document's base URI:

```csharp
// Platforms/Browser/ChartJs.cs
internal static partial class ChartJs
{
    const string Module = "my-chart";

    public static Task EnsureLoadedAsync() => WebAssets.ImportModuleAsync(Module, MauiWebAssets.MyChartJs);

    [JSImport("draw", Module)]
    public static partial void Draw(JSObject canvas, string json);
}
```

Set `MauiWebGenerateAssetPaths` to `false` to turn the class off.

**TypeScript.** Add `Microsoft.TypeScript.MSBuild` and a `tsconfig.json`, as in a Blazor library. Each
`wwwroot/**/*.ts` compiles to `.js` when the library builds, and the SDK serves the output. Apps
never need Node or TypeScript. `MauiWebAssets` lists each TypeScript file under its `.js` name.

```xml
<PackageReference Include="Microsoft.TypeScript.MSBuild" Version="7.0.1" PrivateAssets="all" />
<!-- Otherwise tsconfig.json is copied into every app that references the library. -->
<Content Update="tsconfig.json" CopyToOutputDirectory="Never" CopyToPublishDirectory="Never" />
```

**Initializers and stylesheets.** A file named `{PackageId}.lib.module.js` in `wwwroot/` is a
library initializer. The WebAssembly runtime finds it in every library and calls its exports, with no
`<script>` tag, like a Blazor library's JS initializer. The plain WebAssembly runtime calls
`onRuntimeConfigLoaded(config)`, before assemblies download, and `onRuntimeReady(api)`. Blazor's
`beforeStart`/`afterStarted` don't run. Use it to add a stylesheet before the first frame:

```js
// wwwroot/My.Library.lib.module.js
export function onRuntimeConfigLoaded() {
    const link = document.createElement('link');
    link.rel = 'stylesheet';
    link.href = new URL('./my-library.css', import.meta.url).href;
    document.head.appendChild(link);
}
```

**MAUI resources.** A library's own `MauiImage`, `MauiFont` and `MauiAsset` items are served from
the app's root rather than `_content/`, so `Source="badge.png"` finds a library's image as it does
on the other platforms. A library's SVG images also answer to their `.png` name. Two files at the same
path (the app's and a library's, or two libraries') stop the build with a static web assets conflict
error. Rename one of them.

## Migrating to 1.0

- **`UseMauiAppWeb` takes the app's factory:** `UseMauiAppWeb(_ => new App())` (or `sp => new App(sp.GetRequiredService<...>())`).
  The parameterless `UseMauiAppWeb<App>()` activated the app by reflection and is gone.
- **Essentials implementation classes are internal** (`WebGeolocation`, `WebPreferences`...): use MAUI's interfaces
  (`Geolocation.Default`, or `IGeolocation` from DI). Still public: `UseWebEssentials`, `WebClipboard`,
  `WebDevicePlatform`, `WebFilePickerExtensions` and the WebAuthenticator types. Internal in the backend too:
  the dispatcher, ticker, font manager and registrar, `WebCss`, `WebHistory`, `WebSemantics` and `WebNavigationBar`.
- **`WebMauiApplication.ContentPath`** is a static property (it was a constant).
- **Fonts a library embeds** (`ExportFont`, `AddEmbeddedResourceFont`) aren't read from the assembly (that took
  reflection). The library hands the backend its stream, `WebFonts.AddEmbeddedFont("MyFont.ttf", () => MyLib.OpenFont())`
  in its builder extension (Platform.Maui.Themes.Web does), or ships the font as a `MauiFont`, which the build serves
  next to `index.html`.

## Migrating to 0.8.0

The packages target `net11.0-browser` instead of `net11.0`, so a project on plain `net11.0` can no
longer reference them.

- **Web app:** change `<TargetFramework>net11.0</TargetFramework>` to `net11.0-browser`.
- **`BROWSER`** now comes from the target framework, with `BROWSER1_0_OR_GREATER`; `WEB` is still
  defined. Code that used `#if BROWSER` keeps working.
- **`[assembly: SupportedOSPlatform("browser")]`** and `<SupportedPlatform Include="browser" />` aren't
  needed: the target framework declares the platform. Remove them.
- **Libraries** on `Microsoft.NET.Sdk.Razor` just for static web assets can switch to
  `Microsoft.NET.Sdk.StaticWebAssets`, and replace hand-written `_content/...` paths with
  `MauiWebAssets` and `WebAssets.ImportModuleAsync`.
- **A MAUI project (`UseMaui`) that also builds for the web** no longer gets the default
  `Resources/**` globs, since MAUI projects list their resources themselves. Set
  `EnableDefaultMauiResourceItems` to `true` to keep them.

## XAML and existing MAUI apps

XAML needs nothing web-specific. The `Microsoft.Maui.Controls` package's build assets collect
`*.xaml` as `MauiXaml`, compile it, and add MAUI's implicit usings to any project with
`ImplicitUsings` enabled, `UseMaui` or not. This is the same arrangement the
[maui-labs](https://github.com/dotnet/maui-labs) GTK4 backend documents. Verified with both compiled
inflators, in Debug and in trimmed Release publishes: `SourceGen` (the MAUI 10 template default,
recommended) and `XamlC`. The `Runtime` inflator hasn't been tested.

Verified on the stock `dotnet new maui` template (`App.xaml` with merged `Colors.xaml` and
`Styles.xaml`, `AppShell.xaml`, `MainPage.xaml`). Also verified with a page that uses compiled
`x:DataType` bindings with `StringFormat` and converters, commands and `ObservableCollection`,
`CollectionView` templates and selection, `AppThemeBinding`, `OnPlatform` and `OnIdiom`, property
triggers and `DataTrigger`, `VisualStateManager` with `StateTrigger`, a XAML `ContentView` with
bindable properties, and pages and resource dictionaries from a referenced class library.

### Adding a web head to an existing app

The simplest route is to add `net11.0-browser` to the app itself (see
[Single project](#single-project-the-browser-as-another-target-framework)). If you'd rather keep the app
project unchanged, add a web project beside it that links the shared XAML and C#.
The platform folders and the app's `MauiProgram.cs` stay behind. Shiny's `Sample.Linux` and the
maui-labs Linux heads follow the same pattern.

```xml
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0-browser</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <RootNamespace>MyApp</RootNamespace>
    <MauiXamlInflator>SourceGen</MauiXamlInflator>
    <!-- Resources come from the app project, below. -->
    <EnableDefaultMauiResourceItems>false</EnableDefaultMauiResourceItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="..\MyApp\**\*.cs" Exclude="..\MyApp\Platforms\**;..\MyApp\MauiProgram.cs;..\MyApp\obj\**;..\MyApp\bin\**" Link="%(RecursiveDir)%(Filename)%(Extension)" />
    <MauiXaml Include="..\MyApp\**\*.xaml" Exclude="..\MyApp\Platforms\**;..\MyApp\obj\**;..\MyApp\bin\**" Link="%(RecursiveDir)%(Filename)%(Extension)" />
    <MauiImage Include="..\MyApp\Resources\Images\*" />
    <MauiFont Include="..\MyApp\Resources\Fonts\*" />
    <MauiAsset Include="..\MyApp\Resources\Raw\**" LogicalName="%(RecursiveDir)%(Filename)%(Extension)" />
    <MauiIcon Include="..\MyApp\Resources\AppIcon\appicon.svg" />
    <!-- Copy Color, DarkColor and BaseSize from the app's own MauiSplashScreen item. -->
    <MauiSplashScreen Include="..\MyApp\Resources\Splash\splash.svg" Color="#512BD4" BaseSize="128,128" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Web" Version="*-*" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
  </ItemGroup>
</Project>
```

Then add the web project's own `wwwroot/index.html`, `wwwroot/main.js`, `Program.cs` and
`MauiProgram.cs` (steps 2–5 of the [setup](../../readme.md#setting-up-a-web-app)), with
`UseMauiAppWeb(_ => new App())` and the same `ConfigureFonts` as the app. If the app code uses
`#if ANDROID`/`#if IOS` blocks, the web head builds with neither defined; `WEB` and `BROWSER` are
defined instead.

**Alternative: a shared UI library.** Move pages, views, view models and resource dictionaries
into a class library with `UseMaui` that also targets the browser, for example
`<TargetFrameworks>net11.0-android;net11.0-ios;net11.0-browser</TargetFrameworks>`. Both the app and the
web head reference it; the web head consumes the `net11.0-browser` build. Reference XAML types from
another assembly with `xmlns:ui="clr-namespace:MyApp.UI;assembly=MyApp.UI"`. Use `$(MauiVersion)`
for its `Microsoft.Maui.Controls` reference, so the app doesn't see a package downgrade.

**Things to know:**
- `OnPlatform` matches `Web`. The markup-extension form only has fixed platform properties, so use
  the element form: `<OnPlatform x:TypeArguments="x:String"><On Platform="Web" Value="…" /></OnPlatform>`.
- `OnIdiom` follows `DeviceInfo.Idiom`: `Desktop` with a fine pointer (mouse), otherwise `Phone` or
  `Tablet` by the screen's short side (600 px).
- Trimming: prefer compiled bindings (`x:DataType`). MAUI warns that the `{OnIdiom}` markup
  extension isn't trim-safe (use `OnIdiom<T>`), and turns `[QueryProperty]` off in trimmed builds
  (use `IQueryAttributable`). Both are MAUI rules that apply on every platform.

## Known limitations

- **CollectionView and CarouselView virtualize**: only rows near the viewport are in the DOM, so
  the browser's find-in-page doesn't see the rest. Rows that haven't been scrolled to have an
  estimated height until they are measured.
- **ListView and TableView** (obsolete) render a placeholder.
- **Not yet:** BlazorWebView.
- **Keyboard accelerators** the browser keeps for itself (new window, new tab, close tab, switching
  tabs) never reach the page.
- **.NET MAUI's platform-neutral Essentials:** `Permissions.*` throws `NotImplementedInReferenceAssemblyException`,
  and `FilePickerFileType`'s type initializer throws, which also breaks `PickOptions`. Neither can be
  replaced by a backend. Pick files with an accept string (`FilePicker.Default.PickAsync("image/*")`
  from `WebFilePickerExtensions`).
- **Essentials facades before `Build()`:** .NET MAUI connects them when the app is built. A facade
  read while configuring services gets the platform-neutral implementation, which throws.
- **GraphicsView images** draw (the browser decodes them), but MAUI's `net11.0` `PlatformImage`
  can't decode, so its `Width`/`Height` are wrong; code that sizes drawing from them misplaces it.
- **`Loaded` fires before the first layout pass** (sizes are still -1). That's MAUI Controls' own
  behaviour on platform-agnostic targets (GTK4 matches); use `SizeChanged` for size-dependent work.
- **WebView** script evaluation and history only work for same-origin content.
- **Threads:** the backend targets the default single-threaded WebAssembly runtime.

## Building and testing

From the repository root:

```bash
dotnet build "MAUI Platforms.slnx"
dotnet test tests/Platform.Maui.Web.Tests                      # unit tests (CSS conversion, canvas encoding, ...)
dotnet run --project samples/SampleSingle -f net11.0-browser   # the single-project sample (or -f net11.0-maccatalyst)

dotnet publish samples/SampleWeb -c Release -o artifacts/SampleWeb
node tests/browser/smoke.mjs artifacts/SampleWeb/wwwroot   # quick end-to-end check, no npm (CHROME=path to override)
node tests/browser/auth-tour.mjs artifacts/SampleWeb/wwwroot   # WebAuthenticator against a fake identity provider

cd tests/playwright                                     # full end-to-end suite (Chromium, WebKit, phone)
npm ci && npx playwright install chromium webkit
npx playwright test                                     # --project=chromium, --ui, -g "Shell" ...
npm run screenshots                                     # regenerate docs/web/images for the READMEs
```

The Playwright suite drives the published, trimmed sample (trimming is where the backend most often
breaks), serves it itself (also under `/sub/` to cover subpath hosting), and fails any test whose
page logged a console error. `SAMPLE_WWWROOT` points it at another publish folder. Specs cover
startup and static assets, every gallery page, control input, dialogs, NavigationPage / TabbedPage /
FlyoutPage / Shell / modals, CollectionView, graphics, theming, narrow screens, Essentials (with
geolocation, offline and the clipboard faked by Playwright) and accessibility roles.

```
Project (package id = project name)    Namespace
src/Platform.Maui.Web/                 Microsoft.Maui.Platform.Web
  Handlers/              one handler (or family) per file; WebElementHandler is the base
  Platform/              application, window, dispatcher, ticker, fonts, dialogs, theme, canvas
  Hosting/               UseMauiAppWeb(createApp)
  Interop/               [JSImport] bindings
  wwwroot/               maui-web.js / maui-web.css (static web assets)
  buildTransitive/       Platform.Maui.Web.targets: MAUI resources, app metadata, Platforms/Browser, MauiWebAssets
src/Platform.Maui.Essentials.Web/      Microsoft.Maui.Essentials.Web (package Platform.Maui.Web.Essentials)
src/Platform.Maui.Web.Maps/            Microsoft.Maui.Platform.Web.Maps
src/Platform.Maui.Web.SkiaSharp/       Microsoft.Maui.Platform.Web.Skia
src/Platform.Maui.Web.WebOS/           Microsoft.Maui.Platform.Web.WebOS (LG webOS TV: remote, .ipk packaging)
templates/Platform.Maui.Web.Templates/ dotnet new mauiweb, maui-browser
src/Platform.Maui.Web.Sdk/             MSBuild SDK for single projects (Sdk/Sdk.props, Sdk/Sdk.targets)
samples/SampleWeb/      Shell gallery app
samples/SampleSingle/   Mac Catalyst + browser single project
samples/SampleLibrary/  multi-targeted library with web assets (TypeScript, CSS, initializer, image)
samples/SampleWebOS/    LG webOS TV app (the remote, the .ipk)
tests/Platform.Maui.Web.Tests/         xUnit
tests/browser/           CDP smoke test (no dependencies)
tests/templates/         dotnet new + build of each template against a local feed (CI runs it)
tests/playwright/        Playwright end-to-end suite
```

The library projects use `Microsoft.NET.Sdk.StaticWebAssets`, the static web asset pipeline Blazor
libraries are built on, without Razor. That's how `maui-web.js` reaches consuming apps under
`_content/`. No Razor or Blazor code is compiled or referenced. See
[Shipping web assets from a library](#shipping-web-assets-from-a-library).
