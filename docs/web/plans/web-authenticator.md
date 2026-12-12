# Plan: WebAuthenticator on every backend

**Goal:** `WebAuthenticator.Default.AuthenticateAsync(...)` works on every head of every backend: the DOM web backend,
the drawn ones (Skia, Impeller, Maui.Graphics) and their native hosts. An app shouldn't need more than a callback URL
that suits the platform.

> **Status (2026-12-11): implemented**, with the open questions settled as recommended (`Auto` mode, the callback page
> at the site root, a 10-minute timeout). Differences from the plan below:
> - Redirect mode needs no library initializer. The callback page sees the redirect marker in the tab's
>   `sessionStorage`, stores the result and returns to the app, so one callback URL serves both modes.
> - No `MauiWebAuthCallbackPage` opt-out: the page is a static asset of the library's own build, which an app property
>   can't remove, and it's a few hundred bytes.
> - macOS: one copy per backend's MacOS.Essentials (namespace only differs), following those projects' convention,
>   rather than one shared linked file.
> - Windows and Linux (all three backends' copies): a custom-scheme callback (`myapp://callback`) is accepted, and the
>   loopback address stands in for it (`http://127.0.0.1:<port>/callback`), so one `CallbackUrl` serves every native
>   head. A result in the fragment is sent back by a small page, and `ResponseDecoder` is honoured. The Linux hosts
>   now also rebind `WebAuthenticator.Default` captured before the app is built.
> - The native sign-in hook moved into the gallery (`GalleryAuth.StartFromEnvironment`): `SKIA_AUTH`, `IMPELLER_AUTH`
>   and `MG_AUTH` on every native head, calling back to `skiagallery://`, `impellergallery://` and `mggallery://`
>   (registered in each iOS Info.plist and Android head).
> - Verified (2026-12-11): `tests/browser/auth-tour.mjs` (six cases) passes on SampleWeb and the Skia, Maui.Graphics
>   and Impeller web heads. A sign-in against a fake provider returns its code on every native head of all three drawn
>   backends: iOS (simulator), Android (`-no-window` emulator), Linux (Docker, Xvfb) and Windows (Parallels, Edge).
>   The loopback flow's query and fragment cases also pass in headless Chrome. On the iOS simulator, the first launch
>   right after `simctl install` sometimes fails with "could not be started" (.NET MAUI's own session; later launches
>   sign in). Not verified: the macOS sheet (it needs a window on screen) and Safari's real popup blocker (Playwright's
>   WebKit doesn't block popups). The Windows custom-scheme registration follow-up isn't needed now that the loopback
>   address stands in for the scheme.

## Where things stand

| Head | Today | Plan |
|---|---|---|
| iOS (drawn hosts) | .NET MAUI's own `ASWebAuthenticationSession` modal. The hosts call `WindowStateManager.Default.Init`, which gives the modal its presentation anchor. | Keep. Verify only. |
| Android (drawn hosts) | .NET MAUI's own Custom Tabs flow. The hosts call `Platform.Init`, `OnResume` and `OnNewIntent`, which is what `WebAuthenticatorCallbackActivity` needs. | Keep. Verify only. |
| Windows (drawn hosts) | Default browser plus a loopback `http://127.0.0.1` listener (`AuthenticationImplementations.cs`). | Keep; accept custom-scheme callbacks and fragment results (done). |
| Linux (drawn hosts) | `xdg-open` plus a loopback listener (`LinuxWebAuthenticator.cs`). | Keep; accept custom-scheme callbacks and fragment results (done). |
| macOS AppKit (drawn hosts) | **Nothing registered**: the facade throws. | Copy .NET MAUI's AppKit implementation, which MAUI doesn't ship. See "Native platforms" below. |
| tvOS | No browser and no `ASWebAuthenticationSession`. | Out of scope; stays unsupported. |
| **Web (all four backends)** | **Not registered** (`docs/web/readme.md` lists it as unsupported). | **This plan.** |

The native rows come from reading the code: the hosts' lifecycle calls are what MAUI's implementations depend on.
Neither modal has been run on a drawn host yet. The verification pass (step 6) covers that.

## Why the web is different

On the other platforms the app hands the sign-in to a separate browser surface, and the identity provider redirects
back to a custom scheme (`myapp://`) or a loopback port that the app owns. The browser has neither:

- **No custom scheme and no listener.** The callback has to be an `https` page that the app's own origin serves.
- **The app is the page.** If the sign-in navigates the tab, the .NET runtime is torn down, along with the `Task`
  `AuthenticateAsync` returned.
- **No iframe.** Identity providers forbid framing (`X-Frame-Options` / `frame-ancestors`), and embedded sign-in is what
  OAuth guidance (RFC 8252) tells apps not to do.
- **Popups need a user gesture.** `window.open` without transient user activation is blocked.
- **`window.opener` can't be trusted.** Many identity providers (Google, Microsoft) send
  `Cross-Origin-Opener-Policy: same-origin`. That severs the popup from its opener, so `opener.postMessage` fails and
  `popup.closed` reads `true` while the popup is still open.

## Design

### 1. A popup by default: the browser's version of the native modal

`AuthenticateAsync` opens `options.Url` in a popup window: `window.open(url, 'maui-web-auth', 'popup,width=500,height=650')`,
centred over the app. The identity provider eventually redirects the popup to the **callback page**, an origin-local
static page that:

1. posts its full `location.href` (query **and** fragment) on a `BroadcastChannel('maui-web-auth')`;
2. writes the same URL to `localStorage['maui-web-auth']` as a fallback for browsers or modes where the channel doesn't
   connect, removing it once it has been read;
3. closes itself (`window.close()`), and shows "You can close this window" if the browser refuses.

A `BroadcastChannel` reaches every same-origin context, whatever COOP did to the opener relationship. That is why the
design doesn't depend on `window.opener`.

The app side listens on the channel (and for the `storage` event), takes the first message whose URL starts with the
expected callback URL, and completes the `Task` with `new WebAuthenticatorResult(uri, options.ResponseDecoder)`. That
is .NET MAUI's own parser, which reads both the query and the fragment, so implicit-flow `#access_token=` results work
too. The desktop loopback implementations read only the query.

### 2. The callback page

- **Shipped by Platform.Maui.Essentials.Web** and served from the **site root** as `maui-auth-callback.html`, with
  `BasePath="/"`, the way the backends already stage MAUI resources at the root. A
  `_content/Platform.Maui.Essentials.Web/...` URL would work too, but it's an awkward redirect URI to register with an
  identity provider.
- It's plain HTML with inline JS, a few hundred bytes, and doesn't load .NET.
- `WebAuthenticatorWeb.CallbackUrl` (a static `Uri`, resolved against `document.baseURI`, so a site deployed under
  `/myapp/` gets `/myapp/maui-auth-callback.html`) is what the app passes as `CallbackUrl` and registers with its
  identity provider or auth server.
- `<MauiWebAuthCallbackPage>false</MauiWebAuthCallbackPage>` leaves the page out. An app that wants its own page posts
  the URL on the same channel; the doc snippet is three lines.

**Callback URL rules on the web:** a `CallbackUrl` with a custom scheme (`myapp://`) is rejected with a clear
`ArgumentException` that names `WebAuthenticatorWeb.CallbackUrl`. A cross-origin `https` callback is rejected too, since
it could never reach the app. Shared code picks the URL per platform:

```csharp
var callback = OperatingSystem.IsBrowser() ? WebAuthenticatorWeb.CallbackUrl : new Uri("myapp://");
var result = await WebAuthenticator.Default.AuthenticateAsync(new Uri(authUrl), callback);
```

Unlike the loopback implementations, the web one **doesn't rewrite `redirect_uri`** in `options.Url`. The callback URL
is fixed, so the app (or its auth server, in the usual MAUI "server redirects to `myapp://`" setup) puts it there
itself.

### 3. Gestures, blocked popups and cancellation

- **Gesture:** the call usually comes from a `Button.Clicked`. On the DOM backend that runs inside the browser's click
  event. On the drawn backends it runs inside the canvas `pointerup` handler. Either way the page still has transient
  activation when `window.open` runs, even after a few awaits (Chromium allows about 5 s). If `window.open` returns
  `null`, the popup was blocked: the call throws `WebAuthenticatorPopupBlockedException`, a subclass of
  `TaskCanceledException`, so code that already handles cancellation keeps working, and the app can ask the user to tap
  again. Safari's window is shorter: to be measured in step 6.
- **Cancellation:** the `CancellationToken` and a timeout (`WebAuthenticatorWeb.Timeout`, 10 min by default) close the
  popup when the reference allows it, and cancel the `Task`. `popup.closed` is only believed **before** the popup leaves
  the app's origin, which catches an immediate close. After that, COOP makes it unreliable. Without a token, a user who
  closes the popup mid-sign-in leaves the call waiting until the timeout. MAUI on Windows and Linux behaves the same way
  today; the docs say so.
- **One at a time:** a second call cancels the first, as .NET MAUI does on iOS.
- `PrefersEphemeralWebBrowserSession` is ignored: a popup shares the browser's cookies, and there is no other kind.

### 4. Redirect mode, for where popups don't work

Installed iOS home-screen web apps open `window.open` in a separate Safari context with its own storage, so neither the
channel nor `localStorage` reaches the app. Some enterprise browsers block popups outright. For those cases:

- `WebAuthenticatorWeb.Mode = WebAuthenticatorMode.Redirect` (or `Auto`: redirect in standalone display mode, popup
  otherwise). `AuthenticateAsync` saves a marker in `sessionStorage` and navigates the tab to `options.Url`. The
  returned `Task` never completes, because the page is going away.
- The callback is the **app's own URL**, any route of `index.html`. On the next start, the Essentials initializer
  (`Platform.Maui.Essentials.Web.lib.module.js`, `onRuntimeConfigLoaded`) sees the marker, copies `location.href` aside,
  and cleans the address bar with `history.replaceState`. It does this before MAUI reads the URL for its first route.
- The app picks the result up with `WebAuthenticatorWeb.TryGetRedirectResult(out WebAuthenticatorResult result)`
  (single use) during startup, in `CreateWindow` or its first page's `OnAppearing`.

This mode puts a different shape on app code (start the sign-in, then read the result on the next launch), so it's
opt-in and documented as such. Popup mode is the default.

### 5. Where it lives

- `Platform.Maui.Essentials.Web` (shared by all four web backends; no backend reference, no reflection):
  - `Authentication/WebWebAuthenticator.cs : IWebAuthenticator`, plus `WebAuthenticatorWeb` (the `CallbackUrl`,
    `Mode`, `Timeout` and `TryGetRedirectResult` statics).
  - Registered in `UseWebEssentials` with a factory, and `Rebind(services, static () => WebAuthenticator.Default)` added
    to `WebEssentialsServiceProviderFactory`.
  - `wwwroot/maui-auth-callback.html` (staged at the root by `buildTransitive/Platform.Maui.Web.Essentials.targets`),
    `maui-web-essentials.js` exports (`authOpen`, `authListen`, `authClose`, `authNavigate`), and a new
    `Platform.Maui.Essentials.Web.lib.module.js` for redirect mode.
- `IAppleSignInAuthenticator` stays unregistered on the web. Sign in with Apple JS is a different API and should be its
  own plan if it's wanted.
- `docs/web/readme.md`: move WebAuthenticator to "Supported" and add a section covering the callback URL, popup vs
  redirect, and gestures.

### 6. Tests and verification (headless only)

- **Fake identity provider** in the test server (`tests/browser/`): `/authorize` redirects to the `redirect_uri` with
  `?code=...&state=...`. One variant sends `Cross-Origin-Opener-Policy: same-origin` and redirects through a second
  origin, the case that breaks `window.opener`, and another returns `#access_token=...`.
- **Gallery:** a "Sign in (demo)" row on the Essentials page that runs against the fake provider. The tour clicks it
  with CDP `Input.dispatchMouseEvent`, which carries user activation, and checks the returned properties. A
  `?maui-gallery-auth=popup|redirect|blocked|cancel` switch covers each path.
- Run on SampleWeb (DOM) and the three drawn heads, in headless Chromium, plus Playwright WebKit for the Safari gesture
  window.
- **Native verification pass** (no code expected): the Skia iOS host on a simulator via `xcrun simctl`, and the Android
  host on a `-no-window` emulator, each against the same fake provider over the host's LAN address. If either fails,
  the fix goes in the host's lifecycle wiring, not in the app.

### 7. Native platforms: .NET MAUI's own code, used or copied

The drawn hosts already run .NET MAUI's own implementation wherever MAUI ships one for their target framework. A copy
is only needed where MAUI's code exists but never ships.

| Head | .NET MAUI's implementation | What we do |
|---|---|---|
| iOS | `WebAuthenticator.ios.tvos.cs`, compiled into `Microsoft.Maui.Essentials` for `net11.0-ios` | **Already used as is.** The drawn iOS heads reference MAUI's packages, so `WebAuthenticator.Default` is MAUI's compiled `ASWebAuthenticationSession` code. Nothing to copy. |
| Android | `WebAuthenticator.android.cs` and the callback activities, compiled for `net11.0-android` | **Already used as is.** The same applies; apps declare their `WebAuthenticatorCallbackActivity` subclass as on any MAUI app. |
| macOS (AppKit) | `WebAuthenticator.macos.cs` is in dotnet/maui, but **never built**: the `*.macos.cs` include in `Essentials.csproj` is commented out, and the file wouldn't compile anyway (`return await tcsResponse.Task` lacks its `;`). MAUI ships no `net11.0-macos` Essentials. | **Copy it** (MIT, with the attribution header the Linux files carry). |
| Windows | `WebAuthenticator.windows.cs`, compiled for `net11.0-windows10.0.x`, built on the Windows App SDK (`AppInstance` protocol activation and activation redirection between instances) | **Can't be used.** The drawn Windows hosts are plain Win32 on `net11.0-windows` with no Windows App SDK. Keep the loopback implementation. Optionally port the approach later (see below). |
| Linux | None in .NET MAUI | Keep `LinuxWebAuthenticator`, which already comes from dotnet/maui-labs. |

**The macOS copy.** It's one file, shared by the three MacOS.Essentials projects (`<Compile Include Link>`), so it isn't
pasted three times:

- `ASWebAuthenticationSession` with the callback's custom scheme, `PrefersEphemeralWebBrowserSession`, the
  canceled-login error mapped to `TaskCanceledException`, and a second call cancelling the first. All of this is kept
  from MAUI's file.
- **Dropped:** the pre-10.15 `NSWorkspace` fallback and the `kAEGetURL` Apple-event handler that served only it. The hosts
  require macOS 14, where the session always exists and delivers the callback itself, so the app doesn't need to
  register the scheme in Info.plist for the session to work.
- **Replaced:** MAUI's internal helpers. `Platform.GetCurrentWindow()` becomes the host's key `NSWindow`, or the main
  window. `WebUtils.GetNativeUrl` and `CanHandleCallback` become small local copies. Results come from
  `new WebAuthenticatorResult(uri, options.ResponseDecoder)` (public). `AppInfo.VerifyHasUrlScheme` becomes a debug-only
  warning rather than a throw, since the session doesn't need the scheme registered.
- No reflection: `IASWebAuthenticationPresentationContextProviding` is an ordinary binding protocol.
- Registered in each `UseSkiaMacOSEssentials` / `UseImpellerMacOSEssentials` / `UseMgMacOSEssentials`, and rebound in each
  `MacEssentialsServiceProviderFactory`, as Windows does.

**Optional, Windows custom schemes.** MAUI's Windows code makes `myapp://` callbacks work, so the same `CallbackUrl` serves
mobile and desktop. The same idea works without the Windows App SDK: register the scheme under
`HKCU\Software\Classes\myapp` pointing at the app's exe; a second instance started with the callback URL forwards it
to the running one over a named pipe and exits. That costs about a day, adds a single-instance mechanism to the host, and
has no current request behind it, so it's listed only as a follow-up. Loopback stays the default either way.

## Order of work

1. Callback page, JS channel, `WebWebAuthenticator` in popup mode, registration and rebind.
2. Fake provider and gallery row, then the headless tour on all four web heads.
3. Blocked-popup and cancellation handling, plus WebKit measurements.
4. Redirect mode and its initializer.
5. Docs.
6. Native verification pass (iOS and Android drawn hosts).
7. macOS: copy and adapt .NET MAUI's `WebAuthenticator.macos.cs`.
8. (Optional) Windows custom-scheme callbacks.

## Open questions

- **Default mode:** popup everywhere, or `Auto` (redirect in standalone display mode)? Recommended: `Auto`. Installed
  PWAs are the one place the popup fails silently.
- **Callback page name and location:** `/maui-auth-callback.html` at the site root (recommended), or under `_content/`?
- **Timeout default:** 10 minutes (recommended), or no timeout, so only the token cancels?
