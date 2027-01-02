# LG webOS TV

`Platform.Maui.Web.WebOS` makes a Platform.Maui.Web app an LG webOS TV app:

- **The remote.** Arrows move focus to the nearest control that way, OK presses it and Back goes back. The colour and
  media keys reach .NET, and the Magic Remote's pointer works as a mouse.
- **The package.** `dotnet publish` writes the app's `appinfo.json`, adds the launcher icons and packs the `.ipk`
  with LG's webOS CLI. It can also install the app on a TV and start it there.
- **TV web engines.** It runs on **webOS 6 (2021 TVs) and later**, whose web engines .NET's standard WebAssembly
  build doesn't start in ([below](#which-tvs)).

It's for the DOM backend (Platform.Maui.Web). The drawn backends' web heads don't use it.

## An app

```xml
<Project Sdk="Platform.Maui.Web.Sdk/x.y.z">
  <PropertyGroup>
    <TargetFrameworks>net11.0-browser</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <ApplicationId>com.example.tvapp</ApplicationId>   <!-- the webOS app id -->
    <ApplicationTitle>My TV App</ApplicationTitle>       <!-- the name on the launcher -->
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <WebOSVendor>Example</WebOSVendor>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Web.WebOS" Version="x.y.z" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="x.y.z" />
  </ItemGroup>
</Project>
```

The app itself needs nothing webOS-specific (`UseMauiAppWeb`, as any MAUI Web app). Install LG's CLI once
(`npm install -g @webos-tools/cli`), then:

```bash
dotnet publish -f net11.0-browser -c Release
# -> bin/Release/net11.0-browser/publish/webos/com.example.tvapp_1.0.0_all.ipk
```

`samples/SampleWebOS` is *MAUI TV*, a streaming-style app written with plain MAUI controls:
- **Home:** a featured title, and rows of titles that scroll sideways as focus moves along them.
- **Title page:** the artwork across the screen, with Play, My List, an options sheet and "More like this".
- **Player:** driven by the media keys.
- **Search and Settings.**

The colour keys are shortcuts. Cards are ImageButtons with JPEG art (see [Fast on a TV](#fast-on-a-tv)). Focus shows
as a white ring, and the `Focused` event makes the card larger. Focus returns to the card you came from when you go
back. The titles are made up.

## On a TV

1. Create a free account at [webostv.developer.lge.com](https://webostv.developer.lge.com).
2. On the TV, install **Developer Mode** from the LG Content Store and sign in to it with that account. Turn
   **Dev Mode Status** on (the TV restarts), then turn **Key Server** on. The app shows the TV's IP address and a
   passphrase.
3. On the computer, add the TV and fetch its key:

   ```bash
   ares-setup-device --add tv --info "{'host': '192.168.1.50', 'port': '9922', 'username': 'prisoner'}"
   ares-novacom --device tv --getkey      # asks for the passphrase
   ```

4. Publish straight to it: `dotnet publish -f net11.0-browser -c Release -p:WebOSDevice=tv` installs the `.ipk`
   (`ares-install`) and starts the app (`ares-launch`). `ares-inspect --device tv --app <id> --open` opens DevTools
   on the running app.

A Developer Mode session lasts 50 hours. The Developer Mode app's **Extend** button resets it.

## The remote

| Key | What it does |
|---|---|
| Arrows | The focused control gets the key first: a slider takes left and right, a text field its caret, a picker up and down. Otherwise focus moves to the nearest focusable control that way. Controls in line with the focused one come first, as with Android's focus finder. Reversing a move returns to where focus came from (Down then Up comes back to the same card). Inside an open alert or action sheet, focus stays in it. With nothing focused, the first arrow focuses the first control on screen. |
| OK | Presses the focused control. Buttons do this anyway; OK also toggles check boxes, switches and radio buttons, and presses elements with a button-like role. |
| Back | Closes the top alert, action sheet or prompt (as Cancel), else a menu or popup (what Escape closes). Otherwise it goes back in the app: a pushed page, a modal, an open flyout, one step per press (MAUI Web's browser history). From the first page it leaves the app for the TV's home screen. |
| Red, Green, Yellow, Blue, Play, Pause, Stop, Rewind, Fast forward, Channel up/down, Info | `WebOSRemote.KeyPressed` |
| Magic Remote pointer | A mouse: hover, click, scroll. |

```csharp
using Microsoft.Maui.Platform.Web.WebOS;

WebOSRemote.KeyPressed += (_, e) =>
{
    if (e.Key == WebOSKey.Red)
    {
        e.Handled = true;
        // ...
    }
};

if (WebOSRemote.IsWebOS) { /* on a TV */ }
await WebOSRemote.ExitAsync();   // back to the TV's home screen
await WebOSRemote.SetFocusRingAsync(Colors.White, 4);   // the focus ring's colour and width
```

The focused control gets a 4px blue focus ring. On a TV all focus comes from the remote, so the ring is drawn on
`:focus`, including focus an app sets with `Focus()` when a page opens. `WebOSRemote.SetFocusRingAsync(Colors.White, 4)`
changes its colour and width. `SetFocusRingAsync(null)` turns it off, for an app that shows focus itself with
VisualStateManager's `Focused` state. An app's own `:focus` CSS rule also wins.

Alerts, action sheets and prompts are zoomed for a TV (`--maui-webos-dialog-zoom`, default 1.75), since MAUI Web sizes
them for a desktop. `DeviceInfo.Idiom` is `TV` and `DeviceInfo.Name` is `webOS`; browser Essentials reports TVs this way
for any TV browser.

A page can focus a control when it opens, with `Focus()` in `OnAppearing`. While the page transition runs, which is
slower on a TV, that can fail, so try again until `IsFocused` (the sample's `Theme.FocusSoon`).

What the remote can reach is what the browser can focus: buttons, entries, pickers, switches, sliders, check boxes
and the Shell's tabs. A view with only a `TapGestureRecognizer`, and the items of a CollectionView, aren't focusable
yet, so on a TV use Buttons for things to press. The Magic Remote's pointer can still tap them.

## Fast on a TV

A TV's processor and GPU are far slower than a phone's. These numbers come from an LG C1 (webOS 6, 4 cores, 2 GB)
running the sample.

- **Pictures:** use bitmaps (JPEG) at the size they're shown, not SVG with blur filters. The sample's art was SVG at
  first, and moving to a new row took up to 700 ms while the GPU redrew it. With JPEG it takes 50 ms at 60 fps. The
  sample has a full-screen copy of each picture and a card-sized one.
- **Focus effects:** avoid `ScaleToAsync`, `FadeToAsync` and `Shadow` on focus. An animation runs through .NET each
  frame, and the TV redraws the view every frame, as it does for a blurred shadow. Set `Scale` (or a colour) directly,
  or use a `Focused` visual state.
- **Scroll views** get their own compositor layer on webOS (`will-change: transform`), so scrolling moves what's
  already drawn rather than repainting it.
- **Build less up front:** .NET builds views slowly on a TV, at about half a second per row of cards. Make what's on
  the first screen, and add the rest a moment after the page appears. The sample's `Theme.BuildLater` does this for the
  rows below the fold.
- **`<InvariantGlobalization>true</InvariantGlobalization>`:** a TV compiles `dotnet.native.wasm` at every start. It
  doesn't cache it for an app's own files, and a 3 MB runtime takes 5.6 s to compile. Leaving ICU out halves the
  runtime and drops the ICU data, and the sample starts in 9.6 s rather than 12.2 s. Dates and numbers then format the
  invariant way.
- **Not AOT:** `RunAOTCompilation` opens pages about twice as fast, but it makes the runtime 15 MB. The TV then takes
  32 s to start.

### The splash screen

A TV takes several seconds to start .NET, so the app's `MauiSplashScreen` shows straight away, with a loading bar
below it. What's different from a browser:

- **Styles old engines can parse.** The SDK's splash styles use `:where()` and `inset`. Chromium 79 and 87 (webOS 6 and
  22) drop those rules, so the package adds its own at the top of `<head>`.
- **The bar steps, it doesn't loop.** It fills as loading gets further: when the configuration loads and when the
  runtime is ready. Any animation that runs while .NET starts, even a compositor-only one, made the C1 start 2–3 s
  later. `WebOSSplashProgress=false` leaves the bar out, and `WebOSSplashProgressColor` sets its colour.
- **Fonts are ready when it fades.** MAUI Web fetches the app's `MauiFont` files while the runtime loads, and the splash
  waits for them (at most 3 s), so the first screen doesn't redraw in the right font a moment later. This happens in
  every browser, not only on webOS.

## Which TVs

| webOS | TVs | Web engine | |
|---|---|---|---|
| 25, 24, 23 | 2025, 2024, 2023 | Chromium 120, 108, 94 | With WebAssembly SIMD |
| 22 | 2022 | Chromium 87 | Without SIMD, the default |
| 6 | 2021 (C1, G1, ...) | Chromium 79 | `WebOSMinimumVersion` `6`: also without BigInt integration, and JavaScript and CSS rewritten for Chromium 79 |
| 5 and older | 2020 and before | Chromium 68 and older | Not supported |

`WebOSMinimumVersion` (default `22`) is the oldest webOS the package runs on. .NET's standard WebAssembly build doesn't
start on any webOS TV, so a Release build or publish changes it:

- **No WebAssembly exception handling.** .NET's runtime uses exception handling with exnref (Chromium 137), so it's
  relinked with JavaScript exceptions, which needs the `wasm-tools` workload.
- **No WebAssembly SIMD below 23.** SIMD arrived in Chromium 91, so a build for webOS 22 is relinked without it too and
  runs somewhat slower. Set `WebOSMinimumVersion` to `23` if no 2022 TV needs it. The remote's initializer also keeps
  the interpreter's JIT from emitting SIMD or exception handling where the engine has neither.
- **webOS 6** (`WebOSMinimumVersion` `6`). Chromium 79 has no WebAssembly BigInt integration (Chromium 85), so the
  runtime is linked without it (`WASM_BIGINT=0`, with the 64-bit heap views .NET's runtime uses supplied by
  `maui-webos-heap64.pre.js`). The `.ipk`'s JavaScript and CSS are rewritten for Chromium 79 with esbuild, run
  through `npx` (Node.js, which LG's CLI needs anyway; `WebOSEsbuild` changes the command), and `:focus-visible`
  (Chromium 86) becomes `:focus`. The loader fills in `replaceChildren`, canvas `roundRect` and `Intl.DisplayNames`.
  Some styling is plainer there: no `color-mix()` tints, no `accent-color`, no flex `gap`.
- **A module loader** (`maui-webos-boot.js`, only in the `.ipk`). A webOS app loads from `file://`, and TV engines
  won't run a module script from `file://` or `fetch()` a `file://` URL. So the package's `index.html` starts the app
  through the loader instead of `<script type="module">`. The loader reads each module, points its imports at the
  modules it has already loaded, and imports it from a `blob:` URL; `fetch()` of the app's own files becomes a file
  read. An app's `index.html` must therefore start with a `<script type="module" src="...">`, as
  Platform.Maui.Web.Sdk's does. A custom `main.js` must not use top-level `await` (Chromium 89).

A webOS app needs the Mono WebAssembly runtime (the default). The CoreCLR one needs exception handling with exnref
(`WEBOS002`).

webOS 5 and older aren't supported; a build for them stops with `WEBOS007`.

## Properties

| Property | Default | |
|---|---|---|
| `WebOSMinimumVersion` | `22` | The oldest webOS the app runs on: 6, 22, or 23 and later for SIMD |
| `WebOSEsbuild` | `npx -y esbuild@0.25.9` | For webOS 6: the command that runs esbuild |
| `WebOSPackage` | `true` | `false` publishes without the `.ipk` |
| `WebOSAppId` | `ApplicationId` | Lower case letters, digits, `.`, `-`, `+` |
| `WebOSAppVersion` | `ApplicationDisplayVersion` | Padded to `x.y.z` |
| `WebOSTitle` | `ApplicationTitle` | The name on the launcher |
| `WebOSVendor` | `Company`, else `Authors`, else the title | |
| `WebOSIcon`, `WebOSLargeIcon` | the package's | 80×80 and 130×130 PNGs |
| `WebOSBackgroundColor` | | `#RRGGBB`, the launcher tile and splash background |
| `WebOSSplashProgress` | `true` | `false` shows the splash without a loading bar |
| `WebOSSplashProgressColor` | grey | The loading bar's CSS colour |
| `WebOSDevice` | | An `ares-setup-device` name: install and start the app there after publishing |
| `WebOSAresPath` | `PATH` | Where the webOS CLI is |
| `WebOSLegacyBuild` | `false` | `true` also uses the webOS build in Debug (to try it in a desktop browser) |

The `.ipk` holds the published site without its `.br`/`.gz` copies, plus `appinfo.json` (with `disableBackHistoryAPI`,
so Back reaches the app) and the icons. The app folder is left in `obj/.../webos/app`.

## Testing

`tests/browser/webos-remote.mjs` opens the `.ipk`'s app folder from `file://` in headless Chromium, with a webOS user
agent and a stand-in `PalmSystem`. It walks the sample with the remote's keys, checking:
- focus moving along and between rows, and coming back after Back,
- the title page and its options sheet,
- the player's Play and Pause keys,
- Settings and its slider,
- the colour keys, and leaving the app.

It saves screenshots of each screen. Point `CHROME` at an old Chromium to test a webOS version's engine: it passes in Chromium 79
(webOS 6), 87 (webOS 22), 94 (webOS 23), 108 (webOS 24) and current Chromium. The sample also runs on an LG C1
(webOS 6).

```bash
dotnet publish samples/SampleWebOS -f net11.0-browser -c Release
node tests/browser/webos-remote.mjs samples/SampleWebOS/obj/Release/net11.0-browser/webos/app
```
