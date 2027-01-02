# .NET MAUI Backends for Apple TV, the Web & Skia

[![NuGet](https://img.shields.io/nuget/v/Platform.Maui.TvOS.svg?label=Platform.Maui.TvOS)](https://www.nuget.org/packages/Platform.Maui.TvOS/)
[![NuGet](https://img.shields.io/nuget/v/Platform.Maui.Essentials.TvOS.svg?label=Platform.Maui.Essentials.TvOS)](https://www.nuget.org/packages/Platform.Maui.Essentials.TvOS/)
[![NuGet](https://img.shields.io/nuget/v/Platform.Maui.Web.svg?label=Platform.Maui.Web)](https://www.nuget.org/packages/Platform.Maui.Web/)
[![NuGet](https://img.shields.io/nuget/v/Platform.Maui.Web.Essentials.svg?label=Platform.Maui.Web.Essentials)](https://www.nuget.org/packages/Platform.Maui.Web.Essentials/)
[![NuGet](https://img.shields.io/nuget/vpre/Platform.Maui.Skia.svg?label=Platform.Maui.Skia)](https://www.nuget.org/packages/Platform.Maui.Skia/)

Custom .NET MAUI backends for platforms MAUI doesn't officially support: **Apple TV** (tvOS via UIKit) and
the **web** (WebAssembly, rendering real DOM elements, without Blazor). A third backend, **Skia**, draws the whole UI
itself on macOS, iOS, Android and the web: the same pixels everywhere ([beta](#skia-drawn-backend-macos-ios-android-web)).

**▶ Try the web sample live: [shinyorg.github.io/mauiplatforms](https://shinyorg.github.io/mauiplatforms/)**: the MAUI
gallery plus a Shiny Controls tab, running entirely in your browser. The
[.NET MAUI Gallery](https://gallery.dotnetmaui.com/) also runs on the web with `Platform.Maui.Web`.

**▶ Run your own app in the browser: [shinyorg.github.io/mauiplatforms/runner](https://shinyorg.github.io/mauiplatforms/runner/)**:
the [MAUI Web Runner](#maui-web-runner-your-apk-or-ipa-in-the-browser) takes an Android APK or iOS IPA and runs it on
the web backends, as HTML, drawn by Skia, or both side by side. Nothing is uploaded.

Both backends use the platform-agnostic MAUI NuGet packages (`net11.0` fallback assemblies) and provide custom
handler implementations that bridge MAUI's layout/rendering system to the native UI of each platform.

**Getting started:** [new app from the template](#quick-start-the-template) · [set up a web app](#setting-up-a-web-app) · [add the browser to a MAUI app](docs/web/readme.md#single-project-the-browser-as-another-target-framework) · [ship web assets from a library](docs/web/readme.md#shipping-web-assets-from-a-library) · [set up an Apple TV app](#setting-up-an-apple-tv-app) · [set up a Skia app](#setting-up-a-skia-app)

> **macOS has moved.** The macOS (AppKit) backend that started here was merged into
> [dotnet/maui-labs](https://github.com/dotnet/maui-labs) and continues there as
> [`platforms/MacOS`](https://github.com/dotnet/maui-labs/tree/main/platforms/MacOS). Use that for new macOS work.
> The original code has been removed from this repository; it's in the git history.

https://github.com/user-attachments/assets/035de5fa-bda6-49d1-98f6-41cd4d6ff559

## Web (WebAssembly)

`Platform.Maui.Web` runs a MAUI app in the browser on WebAssembly. Every control is a real DOM element
(`<button>`, `<input>`, `<dialog>`, SVG for shapes, a 2D canvas for GraphicsView), positioned by MAUI's own
cross-platform layout engine. No Blazor, no Razor components, no canvas-drawn UI.

![The SampleWeb gallery running in the browser](docs/web/images/home.png)

| Controls | Dark theme | Dialogs |
|---|---|---|
| ![Controls](docs/web/images/controls.png) | ![Dark theme](docs/web/images/home-dark.png) | ![DisplayAlert as an HTML dialog](docs/web/images/dialog.png) |
| **CollectionView** | **GraphicsView** | **Essentials** |
| ![CollectionView](docs/web/images/collectionview.png) | ![GraphicsView](docs/web/images/graphics.png) | ![Essentials](docs/web/images/essentials.png) |

On a phone the flyout becomes a popover and tabs move to the bottom:

<p>
  <img src="docs/web/images/phone-home.png" width="200" alt="Home on a phone" />
  <img src="docs/web/images/phone-menu.png" width="200" alt="Flyout menu on a phone" />
  <img src="docs/web/images/phone-tabs.png" width="200" alt="TabbedPage on a phone" />
</p>

### Quick start: the template

```bash
dotnet new install Platform.Maui.Web.Templates
dotnet new maui-browser -n MyApp
cd MyApp
dotnet run -f net11.0-browser
```

`maui-browser` is MAUI's app template with the browser as one more target framework: Android, iOS, Mac Catalyst
and `net11.0-browser` in one project, on the `Platform.Maui.Web.Sdk` MSBuild SDK. Its app icon is the browser
favicon and its `MauiSplashScreen` shows while .NET loads, with no `index.html` to write. Remove the target
frameworks you don't need. How it works:
[Single project](docs/web/readme.md#single-project-the-browser-as-another-target-framework).

The steps below build a web-only app by hand instead.

### Setting up a web app

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). No workload is required
(`wasm-tools` is only needed if you opt into AOT compilation). Any modern browser runs the result.

#### 1. Create the project

Create a folder with this project file (`MyApp.csproj`). For an existing MAUI app, add
`net11.0-browser` to its `TargetFrameworks` instead: see
[Single project](docs/web/readme.md#single-project-the-browser-as-another-target-framework).

```xml
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <!-- The .NET SDK's browser platform (from 0.8.0; earlier versions used plain net11.0). -->
    <TargetFramework>net11.0-browser</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- Required by the [JSImport] interop the backend generates. -->
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>

    <!-- Read at runtime by AppInfo (Name, PackageName, VersionString, BuildString). -->
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <ApplicationVersion>1</ApplicationVersion>
  </PropertyGroup>

  <ItemGroup>
    <!-- The packages are prereleases, so float on prerelease versions (or pin an exact one). -->
    <PackageReference Include="Platform.Maui.Web" Version="*-*" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
  </ItemGroup>
</Project>
```

The SDK is `Microsoft.NET.Sdk.WebAssembly`, not `Microsoft.NET.Sdk.BlazorWebAssembly`: there is no Blazor.
`Microsoft.Maui.Controls` comes in through the `Platform.Maui.Web` package.

> **Building from this repository instead of NuGet?** Replace the two package references with project
> references, and import the backend's build targets yourself (packages do this automatically):
>
> ```xml
> <ItemGroup>
>   <ProjectReference Include="path/to/mauiplatforms/src/Platform.Maui.Web/Platform.Maui.Web.csproj" />
>   <ProjectReference Include="path/to/mauiplatforms/src/Platform.Maui.Essentials.Web/Platform.Maui.Essentials.Web.csproj" />
> </ItemGroup>
> <Import Project="path/to/mauiplatforms/src/Platform.Maui.Web/buildTransitive/Platform.Maui.Web.targets" />
> ```

#### 2. Add the host page (`wwwroot/index.html`)

```html
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
    <title>My App</title>
    <link rel="icon" href="favicon.svg" />
    <script type="module" src="./main.js"></script>
</head>
<body>
    <div id="maui-loading">Loading…</div>
</body>
</html>
```

With a `MauiSplashScreen` (step 7) the splash screen covers the page while .NET loads, so the placeholder text
can go; give `<body>` the splash color as its background so there's no flash before it appears. The app fills
the whole page. To host it inside part of an existing page instead, override
`HostElementSelector` in your `WebMauiApplication` (step 4) with a CSS selector such as `"#app"`.

#### 3. Start .NET from JavaScript (`wwwroot/main.js`)

```js
import { dotnet } from './_framework/dotnet.js';

const { runMain } = await dotnet.create();
await runMain();
document.getElementById('maui-loading')?.remove();
```

Use `runMain()`, not `dotnet.run()`: `run()` exits the runtime when `Main` returns, which would stop the app.

#### 4. Add the entry point (`Program.cs`)

```csharp
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web;

namespace MyApp;

public class MyWebApp : WebMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
    public static Task Main() => new MyWebApp().RunAsync();
}
```

#### 5. Configure MAUI (`MauiProgram.cs`)

```csharp
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web.Hosting;

namespace MyApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiAppWeb(_ => new App())       // instead of UseMauiApp<App>()
            .UseWebEssentials()         // optional: AppInfo, Preferences, Geolocation, ...
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular")); // file in Resources/Fonts
        return builder.Build();
    }
}
```

#### 6. Write the app as usual (`App.cs`)

```csharp
using Microsoft.Maui.Controls;

namespace MyApp;

public class App : Application
{
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
        => new(new ContentPage
        {
            Content = new VerticalStackLayout
            {
                Padding = 24,
                Spacing = 12,
                Children =
                {
                    new Label { Text = "Hello from .NET MAUI on the web!", FontSize = 24 },
                    new Image { Source = "dotnet_bot.png", HeightRequest = 160 },
                    new Button { Text = "Click me" },
                },
            },
        });
}
```

Everything else is standard MAUI: XAML or C# pages, `Shell`, `NavigationPage`, bindings, styles, `DisplayAlertAsync`.

> **Already have a MAUI app?** Add `net11.0-browser` to its `TargetFrameworks` with the
> `Platform.Maui.Web.Sdk` MSBuild SDK, and put the entry point in `Platforms/Browser/`. See
> [Single project](docs/web/readme.md#single-project-the-browser-as-another-target-framework). Or keep a
> separate web project that links the app's XAML and C#: see
> [XAML and existing MAUI apps](docs/web/readme.md#xaml-and-existing-maui-apps).

#### 7. Add resources (optional)

The same folders as a MAUI single project are picked up automatically and served from the site root:

| Folder | Item | Notes |
|---|---|---|
| `Resources/Images/` | `MauiImage` | SVGs are served as SVG; `Source="name.png"` finds `name.svg` |
| `Resources/Fonts/` | `MauiFont` | Register with `ConfigureFonts`; variable fonts get their full weight range |
| `Resources/Raw/` | `MauiAsset` | Read with `FileSystem.OpenAppPackageFileAsync("file.txt")` |
| `Resources/AppIcon/appicon.svg` | `MauiIcon` | Served as `favicon.svg` (linked in step 2) |
| `Resources/Splash/splash.svg` | `MauiSplashScreen` | Shown while .NET loads, until the first page is up; `Color`, `DarkColor` and `BaseSize` apply. See [Splash screen](docs/web/readme.md#splash-screen) |

Set `<EnableDefaultMauiResourceItems>false</EnableDefaultMauiResourceItems>` to declare these items yourself.
Give the splash screen its color and size as on the other platforms:
`<MauiSplashScreen Include="Resources\Splash\splash.svg" Color="#512BD4" DarkColor="#1B1033" BaseSize="128,128" />`.
To keep it up until your app has loaded its data, call `WebSplashScreen.KeepVisibleUntil(task)` in `MauiProgram`.

#### 8. Run it

```bash
dotnet run
```

Open the `App url` it prints. The dev server also prints a debugging URL for browser-based .NET debugging.

#### 9. Publish and host

```bash
dotnet publish -c Release -o publish
```

Upload `publish/wwwroot` to any static host: GitHub Pages, Azure Static Web Apps, Netlify, S3/CloudFront, nginx.
Things to check on the host:

- **`.wasm` must be served as `application/wasm`.** Most hosts already do this.
- **Compression:** the publish output includes `.br` and `.gz` copies of every file. Serve them with the
  matching `Content-Encoding` when your host supports it; otherwise the uncompressed files are used.
- **Hosting under a subpath** (for example `https://example.com/myapp/`): add `<base href="/myapp/" />` to
  `<head>` in `index.html`. The backend resolves its scripts and your resources against the document's base URL.
- **Trimming:** Release builds are trimmed. String-path bindings (`SetBinding(..., "Name")`) and
  `QueryPropertyAttribute` rely on reflection; prefer compiled bindings (`SetBinding(..., static (Item i) => i.Name)`),
  or keep your app assembly whole with `<ItemGroup><TrimmerRootAssembly Include="MyApp" /></ItemGroup>`.

#### Theming the built-in chrome

Your MAUI styles style your views. The pieces the backend draws itself (navigation bar, tab bar, flyout,
dialogs, native inputs) use CSS custom properties you can override in `index.html`:

```html
<style>
    html:root { --maui-accent: #0E7C66; --maui-font: "Inter", system-ui, sans-serif; }
</style>
```

See `--maui-*` in [`maui-web.css`](src/Platform.Maui.Web/wwwroot/maui-web.css) for the full list, including
dark-mode values.

For how the backend works (rendering, layout and measurement, threading), the lessons carried over from the
maui-labs backends, and known limitations, see **[docs/web](docs/web/readme.md)**.

[`samples/SampleWeb`](samples/SampleWeb) is the gallery on the web backend. Its pages, ported from the maui-labs
[Linux GTK4 sample](https://github.com/dotnet/maui-labs/tree/main/platforms/Linux.Gtk4/samples), and its Shiny Controls
and Shiny Shell tabs live in [`samples/SampleGallery`](samples/SampleGallery), which every backend's sample (web, Skia,
Impeller, Maui.Graphics) compiles.

More web samples:

- **[.NET MAUI Gallery](https://gallery.dotnetmaui.com/)** ([source](https://github.com/jfversluis/maui-gallery)):
  the MAUI control gallery, with a web head built on `Platform.Maui.Web`.

### MAUI Web Runner: your APK or IPA in the browser

[`tools/MauiWebRunner`](tools/MauiWebRunner) runs the MAUI app inside an Android **APK** or iOS **IPA** in the browser,
with no emulator and no changes to the app: its own assemblies run on .NET for WebAssembly, retargeted (with Cecil, in
the tab) from the platform layer to `Platform.Maui.Web` (real HTML elements), `Platform.Maui.Skia` (drawn by Skia),
or both side by side. It's deployed with the gallery on each release at
**[shinyorg.github.io/mauiplatforms/runner](https://shinyorg.github.io/mauiplatforms/runner/)** (the *Runner* link on
the gallery); drop a package on it, or try the stock `dotnet new maui` app.

The `mauiwebrunner` CLI builds your project's Android or iOS head with the flags the runner needs, serves it next to the
runner on `localhost` and opens your browser:

```bash
curl -fLo mauiwebrunner https://shinyorg.github.io/mauiplatforms/runner/cli/mauiwebrunner-osx-arm64 && chmod +x mauiwebrunner
./mauiwebrunner src/MyApp                  # build the Android head, run it as HTML
./mauiwebrunner src/MyApp -p ios -r both   # build the iOS head (Mac + Xcode), both renderers side by side
./mauiwebrunner MyApp-Signed.apk -r skia   # an .apk, .ipa or .app you already have
```

It's best effort: custom handlers, `#if ANDROID` / `#if IOS` code, native libraries and third-party packages with
platform-only builds may not come across. Executables for macOS (`-osx-x64` too), Windows (`-win-x64.exe`) and Linux
(`-linux-x64`) are in the same folder. See the [runner's readme](tools/MauiWebRunner/README.md) for how it works and how
to build it (`tools/MauiWebRunner/build-site.sh`).

## Apple TV (tvOS)

`Platform.Maui.TvOS` runs a MAUI app on Apple TV. Every control is a native UIKit view, and the Siri Remote
moves the tvOS focus engine between them (see [tvOS: focus and the Siri Remote](#tvos-focus-and-the-siri-remote)).

### Setting up an Apple TV app

You need a Mac with:

- the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- Xcode, for the tvOS SDK and the Apple TV simulator (`sudo xcode-select -s /Applications/Xcode.app`)
- the tvOS workload: `dotnet workload install tvos`

The MAUI workload isn't needed. Build and run from the command line: JetBrains Rider and Visual Studio
don't build the `net11.0-tvos` target.

#### 1. Create the project

Create a folder with this project file (`MyTvApp.csproj`):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-tvos</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <SupportedOSPlatformVersion>16.0</SupportedOSPlatformVersion>

    <!-- Become the app's name, bundle identifier and versions in the generated Info.plist. -->
    <ApplicationTitle>My TV App</ApplicationTitle>
    <ApplicationId>com.example.mytvapp</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <ApplicationVersion>1</ApplicationVersion>
  </PropertyGroup>

  <ItemGroup>
    <!-- The packages are prereleases, so float on prerelease versions (or pin an exact one). -->
    <PackageReference Include="Platform.Maui.TvOS" Version="*-*" />
    <PackageReference Include="Platform.Maui.Essentials.TvOS" Version="*-*" />
  </ItemGroup>
</Project>
```

Don't set `UseMaui`: the packages bring in the MAUI libraries. The SDK generates `Info.plist` from the
properties above (marked as an Apple TV app, tvOS 16 or later), so you don't need to write one.

> **Using XAML?** Also reference `Microsoft.Maui.Controls`, which compiles `*.xaml` files:
> `<PackageReference Include="Microsoft.Maui.Controls" Version="11.0.10" />` (or later).
>
> **Building from this repository instead of NuGet?** Replace the two package references with project
> references to `src/Platform.Maui.TvOS/Platform.Maui.TvOS.csproj` and
> `src/Platform.Maui.Essentials.TvOS/Platform.Maui.Essentials.TvOS.csproj`.

#### 2. Add the entry point (`Main.cs`)

```csharp
using UIKit;

namespace MyTvApp;

public static class Program
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(MyTvOSApp));
}
```

#### 3. Add the application delegate (`MyTvOSApp.cs`)

```csharp
using Foundation;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Hosting;

namespace MyTvApp;

[Register(nameof(MyTvOSApp))]
public class MyTvOSApp : TvOSMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
```

`TvOSMauiApplication` builds the MAUI app at launch and hosts its window in a UIScene, which apps built with the
tvOS 27 SDK must use. It sets up the scene in code, so `Info.plist` needs no scene manifest.

#### 4. Configure MAUI (`MauiProgram.cs`)

```csharp
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Hosting;

namespace MyTvApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseTvOSMauiApp(_ => new App());   // instead of UseMauiApp<App>()
        // Optional: AppInfo, DeviceInfo, Preferences, Connectivity, ... (see Essentials below)
        builder.UseTvOSEssentials();
        return builder.Build();
    }
}
```

#### 5. Write the app as usual (`App.cs`)

```csharp
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace MyTvApp;

public class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var count = 0;
        var button = new Button { Text = "Press Select" };
        button.Clicked += (_, _) => button.Text = $"Pressed {++count} time(s)";

        return new Window(new ContentPage
        {
            Content = new VerticalStackLayout
            {
                Padding = 80,
                Spacing = 40,
                Children =
                {
                    new Label { Text = "Hello from .NET MAUI on Apple TV!", FontSize = 48 },
                    button,
                },
            },
        });
    }
}
```

Design for the remote: whatever has focus is what Select activates, so give people focusable controls (buttons,
or views with a `TapGestureRecognizer`) and room for the focus effect. See
[Handlers Implemented](#handlers-implemented) for the controls tvOS supports.

#### 6. Run it

```bash
dotnet run --list-devices                 # Apple TV simulators and paired devices
dotnet run --device <identifier>          # builds, installs and launches
```

With a single simulator available, `dotnet run` alone is enough. It rebuilds first; `dotnet build -t:Run` only
launches the last build, so it can run stale code. Running on a physical Apple TV needs it paired with Xcode and
signed with a provisioning profile, as for any Apple app.

[`samples/SampleTv`](samples/SampleTv) is a streaming-style catalog (tabs, navigation, CollectionView shelves)
built this way.

### Shiny controls for Apple TV

[`src/Shiny.Maui.Controls.TvOS`](src/Shiny.Maui.Controls.TvOS) adds controls made for the remote. It's on NuGet as
`Shiny.Maui.Controls.TvOS` (with `Shiny.Maui.Controls.TvOS.TopShelf`), released with the other Shiny control packages
by `controls-v` tags.
- **Cards:** TVUIKit cards (posters, lockups, monograms, caption buttons).
- **Home screen:** shelves and shelf stacks with a hero that follows the focus.
- **Guides:** a full program guide (EPG) and a mini guide.
- **Player:** a transport bar and info overlay.
- **Layout and navigation:** multiview, a tvOS 18 sidebar and tab strips.
- **Focus and input:** focus effects and guides, remote capture.
- **System:** Top Shelf, Now Playing and game controllers.
- **Shiny.Maui.Controls:** made usable with the remote.

`builder.UseShinyTvControls()` sets it all up. See [docs/tvos-controls](docs/tvos-controls/README.md), and the
sample's **Shiny TV** tab.

## Skia-drawn backend (macOS, iOS, Android, web, Linux, Windows)

`Platform.Maui.Skia` draws a MAUI app itself instead of using native controls: each window is one GPU surface, and
Skia draws the whole UI into it. You get the same pixels on every platform, from MAUI's own layout and your existing
pages. One portable core runs on six hosts. `Platform.Maui.Skia` is one multitargeted package: NuGet picks the host
from the app's target framework, and only Linux (which has no target framework of its own) has a separate package:

| Host | Package | Draws with |
|---|---|---|
| macOS (AppKit) | `Platform.Maui.Skia` (net11.0-macos) | Metal |
| iOS (UIKit) | `Platform.Maui.Skia` (net11.0-ios) | Metal |
| Android | `Platform.Maui.Skia` (net11.0-android) | OpenGL ES |
| Web (WebAssembly) | `Platform.Maui.Skia` (net11.0-browser) | WebGPU, falling back to WebGL2 and then the CPU |
| Linux (GTK 4) | `Platform.Maui.Skia.Linux` | OpenGL (Ganesh), falling back to the CPU |
| Windows (Win32) | `Platform.Maui.Skia` (net11.0-windows) | Direct3D 12, falling back to OpenGL and then the CPU (preview: not yet run on Windows) |

Add-ons: `Platform.Maui.Drawn.Essentials` (macOS and Windows) and `Platform.Maui.Drawn.Linux.Essentials` (Linux), the
Essentials every drawn backend shares, `Platform.Maui.Web.Essentials` (the browser Essentials every web backend
shares; iOS and Android use MAUI's own Essentials, so they need nothing extra), `Platform.Maui.Skia.Maps` (MAUI's Map drawn by Skia, with OpenStreetMap
and Esri tiles) and `Platform.Maui.Skia.SkiaSharp` (SkiaSharp's `SKCanvasView`).

**▶ Try it live: [shinyorg.github.io/mauiplatforms/skia](https://shinyorg.github.io/mauiplatforms/skia/)**, the same
gallery drawn by Skia (switch between the two with the DOM | Skia toggle at the top right).

The Skia packages are a beta with their own version (0.1.0-beta.1), apart from the tvOS and web ones. The backend uses
no reflection and is trim friendly: handlers and services are registered with factories. Details, status and design
notes are in [docs/skia/readme.md](docs/skia/readme.md).

> **Moving from an earlier release:** up to Skia 0.4.0-beta (Impeller 0.3.15-beta, Maui.Graphics 0.2.12-beta), each platform had its own host package
> (`Platform.Maui.Skia.MacOS`, `.iOS`, `.Android`, `.Windows`, `.Web`). They're now one package, `Platform.Maui.Skia`,
> with a target framework per platform, and the old IDs are no longer published. Replace the host package references
> with `Platform.Maui.Skia`. The host namespaces didn't change. A browser app's static assets are now under
> `_content/Platform.Maui.Skia/`. The same goes for Impeller (`Platform.Maui.Impeller`) and Maui.Graphics
> (`Platform.Maui.Graphics`). The Essentials are now one implementation shared by every drawn backend: replace
> `Platform.Maui.Skia.Essentials` (earlier `.MacOS.Essentials` / `.Windows.Essentials`) with
> `Platform.Maui.Drawn.Essentials`, and `Platform.Maui.Skia.Linux.Essentials` with `Platform.Maui.Drawn.Linux.Essentials`
> (likewise for the Impeller and Maui.Graphics ones), then replace `using Microsoft.Maui.Essentials.Skia.MacOS;` (or
> `.Windows`, `.Linux`) with `using Microsoft.Maui.Essentials.Drawn;` and `UseSkiaMacOSEssentials()` (or
> `UseSkiaWindowsEssentials()`, `UseSkiaLinuxEssentials()`, `UseImpeller...Essentials()`, `UseMg...Essentials()`) with
> `UseDrawnEssentials()`.

### Setting up a Skia app

Every host follows the same pattern: a small platform project references the backend package, and a class derived from
the host's application type builds MAUI with `UseMauiAppSkia...`. Your pages, `App` and services are ordinary MAUI
code, so put them in a shared project (or shared files) and reference it from each host project.

#### 1. Shared code (`App.cs`, `MauiProgram.cs`)

```csharp
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;

namespace MyApp;

public class App : Application
{
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
        => new(new MainPage());   // XAML or C# pages, Shell, bindings: everything MAUI
}

public static class MauiProgram
{
    // Each host calls its UseMauiAppSkia... first; the rest of the setup is shared.
    public static MauiAppBuilder ConfigureApp(this MauiAppBuilder builder)
    {
        builder.ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));
        return builder;
    }
}
```

A shared library targets plain `net11.0` and references `Microsoft.Maui.Controls` (which also compiles its `*.xaml`
files). Shared code can check `OperatingSystem.IsSkia()` to tell it's running on this backend.

#### 2a. macOS

```xml title="MyApp.MacOS.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-macos</TargetFramework>
    <OutputType>Exe</OutputType>
    <SupportedOSPlatformVersion>14.0</SupportedOSPlatformVersion>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="0.1.0-beta.1" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp title="Program.cs"
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.MacOS;

namespace MyApp;

public class MyMacApp : MacSkiaApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaMacOS(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();

    public static void Main(string[] args) => MacSkiaApplication.Run<MyMacApp>(args);
}
```

Run it with `dotnet run`. No `Info.plist` is needed (add one for usage descriptions such as `NSCameraUsageDescription`).

#### 2b. iOS

```xml title="MyApp.iOS.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-ios</TargetFramework>
    <OutputType>Exe</OutputType>
    <SupportedOSPlatformVersion>15.0</SupportedOSPlatformVersion>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <ApplicationVersion>1</ApplicationVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="0.1.0-beta.1" />
    <!-- Images, fonts and raw files by name, at the bundle's root. -->
    <BundleResource Include="Resources\**\*" Link="Resources\%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

```csharp title="Program.cs"
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.iOS;

namespace MyApp;

public class MyIosApp : IosSkiaApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaIos(_ => new App())
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static void Main(string[] args) => IosSkiaApplication.Run<MyIosApp>(args);
}
```

The package adds the scene manifest UIKit requires to the app's `Info.plist`, so an `Info.plist` is only needed for
your own keys (usage descriptions, orientations, background modes). Run with `dotnet run` on a simulator or device.

#### 2c. Android

```xml title="MyApp.Android.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-android</TargetFramework>
    <OutputType>Exe</OutputType>
    <SupportedOSPlatformVersion>26.0</SupportedOSPlatformVersion>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <ApplicationVersion>1</ApplicationVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="0.1.0-beta.1" />
    <!-- Images, fonts and raw files by name, as Android assets. -->
    <AndroidAsset Include="Resources\**\*" Link="Assets\%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

```csharp title="MainActivity.cs"
using Android.App;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Android;

namespace MyApp;

[Activity(MainLauncher = true, Exported = true, Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
    ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : SkiaActivity
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaAndroid(_ => new App())
        .ConfigureApp()
        .Build();
}
```

```xml title="AndroidManifest.xml"
<?xml version="1.0" encoding="utf-8"?>
<manifest xmlns:android="http://schemas.android.com/apk/res/android">
  <application android:label="My App" android:supportsRtl="true"></application>
  <uses-permission android:name="android.permission.INTERNET" />
</manifest>
```

Run with `dotnet build -t:Run` on an emulator or device.

#### 2d. Web

```xml title="MyApp.Web.csproj"
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0-browser</TargetFramework>
    <OutputType>Exe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- Content-hashed .NET runtime script names through index.html's import map. -->
    <OverrideHtmlAssetPlaceholders>true</OverrideHtmlAssetPlaceholders>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="0.1.0-beta.1" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp title="Program.cs"
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Web;

namespace MyApp;

public class MyWebApp : WebSkiaApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaWeb(_ => new App())
        .UseWebEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static Task Main() => new MyWebApp().RunAsync();
}
```

```html title="wwwroot/index.html"
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
    <title>My App</title>
    <style>html, body { margin: 0; height: 100%; }</style>
    <!-- Filled at build time with the runtime scripts' hashed names, so a deploy never mixes cached old scripts. -->
    <script type="importmap"></script>
    <script type="module">
        import { dotnet } from './_framework/dotnet.js';
        const { runMain } = await dotnet.create();
        await runMain();
    </script>
</head>
<body></body>
</html>
```

The web host needs the `wasm-tools` workload, since Skia's native code links into `dotnet.native.wasm`. Publish with
`dotnet publish -c Release` and serve the `wwwroot` folder from any static host. `RunAOTCompilation=true` works: the
package keeps SkiaSharp.dll interpreted (.NET 11's AOT compiler crashes on it) and AOT-compiles everything else
([docs/skia/web-aot.md](docs/skia/web-aot.md)). The browser console logs which renderer draws
(`[maui-skia] Drawing with WebGpu.`); add `?maui-skia-backend=webgl` (or `raster`) to the URL to force one.

#### 2e. Linux

The Linux and Windows hosts ship from 0.1.0-beta.2. Linux has no target framework, so the head is a plain `net11.0`
console project; it needs GTK 4 at runtime (`sudo apt install libgtk-4-1` on Ubuntu 24.04).

```xml title="MyApp.Linux.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia.Linux" Version="0.1.0-beta.2" />
    <PackageReference Include="Platform.Maui.Drawn.Linux.Essentials" Version="*-*" />
    <!-- Fonts, images and raw files by name, next to the executable. -->
    <Content Include="Resources\**\*" Link="%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

```csharp title="Program.cs"
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Linux;

namespace MyApp;

public class MyLinuxApp : LinuxSkiaApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaLinux(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static void Main(string[] args) => LinuxSkiaApplication.Run<MyLinuxApp>(args);
}
```

Run it with `dotnet run`. Status and what's left: [docs/skia/linux.md](docs/skia/linux.md).

#### 2f. Windows (preview, not yet run on Windows)

Plain Win32: `net11.0-windows` with no OS version, so MAUI's portable assemblies are used and no Windows App SDK is
needed.

```xml title="MyApp.Windows.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-windows</TargetFramework>
    <OutputType>WinExe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="0.1.0-beta.2" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <Content Include="Resources\**\*" Link="%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

```csharp title="Program.cs"
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Windows;

namespace MyApp;

public class MyWindowsApp : WindowsSkiaApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaWindows(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => WindowsSkiaApplication.Run<MyWindowsApp>(args);
}
```

It draws with Direct3D 12, falling back to OpenGL and then the CPU. Status and a smoke-test checklist:
[docs/skia/windows.md](docs/skia/windows.md).

#### 3. Optional add-ons

```csharp
builder
    .UseMauiAppSkiaWeb(_ => new App())   // or another host
    .UseMauiMapsSkia()                   // Platform.Maui.Skia.Maps, instead of UseMauiMaps()
    .UseSkiaSharpSkia();                 // Platform.Maui.Skia.SkiaSharp, instead of UseSkiaSharp()
```

Resources: on macOS and the web, list `MauiImage`, `MauiFont` and `MauiAsset` items as in a MAUI single project; the
hosts bundle or serve them and load them by name (`"logo.png"` finds `logo.svg`, and SVGs are drawn as vectors, not
rasterized). On iOS and Android, add the same files as `BundleResource` and `AndroidAsset` items, as above.

[`samples/SampleSkia`](samples/SampleSkia) is the full gallery (MAUI controls plus the Shiny controls, from
[`samples/SampleGallery`](samples/SampleGallery)) as one project with a target framework per host (`-f net11.0-macos`, `-f net11.0-browser`...); it references the
source projects rather than the packages.

## Themes (preview)

`Platform.Maui.Themes` gives any .NET MAUI app full themes, switched while it runs: Cupertino, Material 3, Fluent 2,
Adwaita, macOS and High Contrast, each with light and dark colors, a type ramp and fonts, shapes, and implicit styles
for every stock control (plus style classes such as `Title`, `Tonal`, `Outlined` and `Card`). They work on native
.NET MAUI and Platform.Maui.Web as plain styles; on the drawn backends a bridge (`UseSkiaThemes()`,
`UseImpellerThemes()`, `UseGraphicsThemes()`) also redraws the switch, check box, text and picker fields (with their
drop-downs, calendars and clocks) in the theme's shapes, and on Platform.Maui.Web `UseWebThemes()` gives text and
picker fields the theme's frames.

```csharp
builder.UseMauiApp<App>().UseMauiThemes();   // App: MauiThemes.Apply(MauiThemes.Cupertino, this);
MauiThemes.Apply(MauiThemes.Material);         // anywhere, at any time
```

Packages `Platform.Maui.Themes`, `.Skia`, `.Impeller`, `.Graphics` and `.Web` (0.1.3-beta). See [docs/themes](docs/themes/readme.md); the gallery's Themes page and menu switch between them.

## Performance

The same app, built from the same sources for stock .NET MAUI and for each drawn backend, measured by
[`tests/Benchmarks`](tests/Benchmarks/readme.md). The app is a Shell with a dashboard page (cards, progress bars, a
chart, task rows), a ScrollView page, a CollectionView page and a form page. It measures the metrics of the
[drawn backends benchmark report](https://github.com/davidortinau/telepathy/blob/davidortinau-net11-skia-migration/docs/drawn-backends-benchmark-report.md),
plus memory, page navigation, scrolling and what each frame costs to draw. Full results:
[`results/perf-wave2/report.md`](tests/Benchmarks/results/perf-wave2/report.md) (iOS simulator, Android emulator,
Release builds, 20 kept cold launches per build, none failed); the run before the rendering work is in
[`results/2026-12-15`](tests/Benchmarks/results/2026-12-15/report.md) and, with frame costs, in
[`results/perf-baseline`](tests/Benchmarks/results/perf-baseline/report.md) (Android).

**Cold start**, OS process start to the main page's first frame, median ms:

| | .NET MAUI | Skia | Impeller | Maui.Graphics |
|---|---|---|---|---|
| iOS simulator | 1,575 | 1,602 (+2%) | 1,549 (−2%) | **1,484 (−6%)** |
| Android emulator | 256 | **211 (−18%)** | 361 (+41%)* | 224 (−12%) |

About 1.3 s of every iOS simulator number is the runtime starting before `Main`, so compare the builds with each
other there, not with a device. \*Impeller on Android makes its context (and compiles its shader pipelines) on a
background thread while MAUI starts and hands it to the UI thread (`ImpellerContextGLESAdoptCurrentThread`,
impeller-natives' patch 0003, in the pinned release since 3.50.2-7ba05ddf9b-p44bab604, rerun on it in
[`results/impeller-natives-p44bab604`](tests/Benchmarks/results/impeller-natives-p44bab604/report.md): 364 ms); made on the UI thread at the
first frame, as before, it was about 445 ms here.

**Frame cost while scrolling** the ScrollView page, per frame, median ms: the scene's render on the UI thread, then
the host's whole frame without the wait for a free buffer (Android's swap blocks until the display takes the previous
frame, up to a refresh interval: idle time, not cost):

| | Skia | Impeller | Maui.Graphics |
|---|---|---|---|
| iOS simulator, scene / host | 0.54 / 2.03 | 0.25 / 1.58 | **0.09 / 0.36** |
| Android emulator, scene / host | 0.31 / 1.78 | 0.16 / 1.81 | **0.11 / 0.67** |
| Android before, scene / host (with the wait) | 2.20 / 3.80 | 2.82 / 4.20 | 1.75 / 23.31 |

**Page navigation**, a warm push of the form page to its first frame, median ms:

| | .NET MAUI | Skia | Impeller | Maui.Graphics |
|---|---|---|---|---|
| iOS simulator | 86 | 11 | 11 | 13 |
| Android emulator | 30 | 11 | 11 | 11 |

**Memory at first frame** (physical footprint on iOS, resident set on Android):

| | .NET MAUI | Skia | Impeller | Maui.Graphics |
|---|---|---|---|---|
| iOS simulator | 50.6 MB | 33.0 MB | **26.8 MB** | 38.1 MB |
| Android emulator | **214.8 MB** | 230.5 MB | 237.0 MB | 230.9 MB |

**Scrolling**, one step per display frame for 240 frames (60 Hz), frames dropped (ScrollView / CollectionView):

| | .NET MAUI | Skia | Impeller | Maui.Graphics |
|---|---|---|---|---|
| iOS simulator | 0 / 3 | 0 / 0 | 1 / 1 | 1 / 1 |
| Android emulator | 0 / 2 | 1 / 1 | 1 / 1 | 2 / 2 |

**App size** (trimmed simulator .app; signed APK):

| | .NET MAUI | Skia | Impeller | Maui.Graphics |
|---|---|---|---|---|
| iOS simulator | 67.7 MB | 87.8 MB | 82.1 MB | 77.5 MB |
| Android emulator | 26.4 MB | 39.3 MB | 35.9 MB | 30.4 MB |

What the drawn backends do for it:

- **Picture cache**: a subtree that stays unchanged for two frames is recorded once (an SKPicture, an Impeller display
  list, a Maui.Graphics recording) and replayed; any change below a node drops the recordings above it. On Android,
  Maui.Graphics turns each recording into a RenderNode: one call a frame instead of one JNI call per draw.
- **Window culling and whole-subtree moves**: full frames skip what's off screen, and the paint pass moves an
  unchanged subtree as one box instead of visiting its nodes.
- **Shape shadows**: the shadow of an opaque, clipped shape is a blurred shape (an analytic draw on the GPU), not a
  layer blurred every frame.
- **Fonts read in place**: font files are memory-mapped, not copied into the managed heap and native memory (on iOS,
  Impeller's footprint went from 78.8 to 26.8 MB, Maui.Graphics' from 120.3 to 38.1 MB).

Each can be turned off for comparison: `SKIA_PICTURE_CACHE=0`, `SKIA_SHAPE_SHADOWS=0`, and the same with `IMPELLER_`
and `MG_`, plus `MG_RENDER_NODES=0` (`bench.py --env NAME=VALUE` passes them to the app).

Run it yourself (builds every head, boots a dedicated simulator or a headless emulator, then writes the report):

```sh
python3 tests/Benchmarks/bench.py --platform ios-sim    # also: android, macos, web
python3 tests/Benchmarks/report.py tests/Benchmarks/results/<date>
```

## Project Structure

```
src/
  Platform.Maui.TvOS/               # tvOS backend library (net11.0-tvos)
  Platform.Maui.Essentials.TvOS/    # tvOS Essentials library
  Shiny.Maui.Controls.TvOS/         # Shiny controls for Apple TV
  Shiny.Maui.Controls.TvOS.TopShelf/ # Top Shelf model and extension base shared by app and extension
  Platform.Maui.Web/                # Web backend library (net11.0-browser, WebAssembly)
  Platform.Maui.Web.Sdk/            # MSBuild SDK: net11.0-browser in a MAUI single project
  Platform.Maui.Essentials.Web/     # Web Essentials library
  Platform.Maui.Web.SkiaSharp/      # Web handler for SkiaSharp's SKCanvasView (Skia on WebAssembly)
  Platform.Maui.Web.Maps/           # Web handlers for MAUI's Map control (Leaflet + OpenStreetMap)
  Shiny.Maui.Controls.Camera.Web/   # Web handler for the Shiny CameraView (getUserMedia)
  Shiny.Maui.Controls.MediaElement.Web/ # Web backend for the Shiny MediaElement and VideoText (<video>)
  Shiny.Maui.Controls.Office.Web/   # Keys, file dialogs and downloads for the Shiny Office editors
  Shiny.Maui.Controls.Web/          # Web backends for core Shiny controls (grids, carousel, shortcuts, file drop)
  Platform.Maui.Skia/               # Skia-drawn backend, one multitargeted package; the root is the portable core
                                    # (net11.0): scene, input, text, drawn controls, handlers
    Platforms/MacOS/                # macOS host (AppKit + Metal, net11.0-macos)
    Platforms/iOS/                  # iOS host (UIKit + Metal, net11.0-ios)
    Platforms/Android/              # Android host (OpenGL ES, net11.0-android)
    Platforms/Windows/              # Windows host (Win32 + Direct3D 12, net11.0-windows)
    Platforms/Browser/              # Browser host (WebGPU / WebGL2 / CPU, net11.0-browser)
    Platforms/Apple/                # Media code shared by the macOS and iOS hosts (compiled into both)
    buildTransitive/                # MSBuild props and targets for apps, per host
  Platform.Maui.Skia.Linux/         # Skia host for Linux (GTK 4)
  Platform.Maui.Skia.Maps/          # MAUI's Map drawn by Skia
  Platform.Maui.Skia.SkiaSharp/     # SkiaSharp's SKCanvasView on the Skia backend
  Shiny.Maui.Controls.*.Skia/       # Skia support for the Shiny controls (local to the gallery, not packed)
  Platform.Maui.Drawn.Essentials/   # Essentials for every drawn backend's macOS and Windows hosts (Platforms/MacOS, Platforms/Windows)
  Platform.Maui.Drawn.Linux.Essentials/ # Essentials for every drawn backend's Linux host (GTK 4)
samples/
  SampleTv/                         # tvOS sample app (a streaming-style catalog driven by the Siri Remote)
  SampleTv.TopShelf/                # SampleTv's Top Shelf app extension
  SampleGallery/                    # The gallery's pages, view models and resources, compiled into every backend's sample
  SampleWeb/                        # The gallery on the web (DOM) backend
  SampleSingle/                     # One MAUI project for Mac Catalyst and the browser (Platform.Maui.Web.Sdk)
  SampleLibrary/                    # Multi-targeted MAUI library shipping web assets (TypeScript, CSS, image)
  SampleSkia/                       # The gallery on the Skia backend: one project, a target framework per host (macOS/iOS/Android/Linux/Windows/web)
  SampleImpeller/                   # The gallery on the Impeller backend
  SampleGraphics/                   # The gallery on the Maui.Graphics backend
tools/
  MauiWebRunner/                    # MAUI Web Runner: an APK or IPA in the browser on the web backends, and its CLI
tests/
  Platform.Maui.Web.Tests/          # Web unit tests (xUnit)
  browser/                          # Web end-to-end smoke test and gallery tour (headless Chrome)
  playwright/                       # Web end-to-end suite (Playwright: Chromium, WebKit, phone)
docs/
  web/                              # Web backend guide
  skia/                             # Skia backend: design, status, per-host notes and plans
```

## Handlers Implemented

### Controls

| Control | tvOS (UIKit) | Web (DOM) |
|---------|-------------|-----------|
| Label | UILabel | `<div>` with spans (FormattedText, HTML) |
| Button | UIButton | `<button>` |
| ImageButton | Focusable button with the image filling it (an SF Symbol name works) | `<button>` + `<img>` |
| Entry | UITextField | `<input>` |
| Editor | Focusable text platter; Select opens the TV keyboard (one line at a time) | `<textarea>` (auto-size) |
| Picker | UIButton + UIAlertController | `<select>` |
| Slider | Custom TvOSSliderView | `<input type="range">` |
| Stepper | Minus and plus buttons, each a focus stop | Button pair |
| Switch | UIButton (toggle) | Styled checkbox, `role="switch"` |
| CheckBox | Square toggle button with a check mark | `<input type="checkbox">` |
| RadioButton | Focusable platter with a ring, or its ControlTemplate | `<input type="radio">`, or its ControlTemplate |
| SearchBar | Custom TvOSSearchBarView | `<input type="search">` |
| ActivityIndicator | UIActivityIndicatorView | CSS spinner |
| ProgressBar | UIProgressView | `<progress>` |
| Image | UIImageView | `<img>` (file, URI, stream, font glyph; SVG served as SVG) |
| DatePicker | Field + focus-driven sheet (month, day, year in the culture's order) | `<input type="date">` |
| TimePicker | Field + focus-driven sheet (hour, minute, AM/PM) | `<input type="time">` |
| WebView | Placeholder (tvOS has no web view; HybridWebView too) | `<iframe>` |
| MapView | MKMapView (display-only) | — |

### Pages & Navigation

| Page | tvOS | Web |
|------|------|-----|
| ContentPage | ✅ | ✅ |
| NavigationPage | ✅ Stack navigation | ✅ Navigation bar, back button, toolbar items |
| TabbedPage | ✅ Custom tab bar | ✅ Tab strip (bottom on phone widths) |
| FlyoutPage | ✅ Side menu the focus opens: move left past the detail or press Menu; docked with `Split` | ✅ Docked when split, otherwise an overlay |
| Shell | ✅ Sections as the top tab bar, contents as a second row, the flyout as FlyoutPage's side menu (`Locked` docks it), routes with query parameters, push/pop; Menu goes back | ✅ Flyout, tabs, routes, push/pop |
| Modal pages | ✅ Full-window, nested; Menu dismisses the top one and the focus returns to what opened it | ✅ Full-window or dialog (`WebPage.SetModalPresentationStyle`) |

### Collections

| Control | tvOS | Web |
|---------|------|-----|
| CollectionView | ✅ Virtualized UICollectionView: focusable items, selection, list/grid/horizontal layouts, grouping (group headers and footers), Header/Footer, EmptyView | ✅ Virtualized with view recycling: templates, grouping, selection, EmptyView, Header/Footer, list/grid layouts |
| CarouselView | ✅ Horizontal paging | ✅ Virtualized, CSS scroll snapping, `Loop` |
| ListView | Placeholder (use CollectionView) | — (placeholder; use CollectionView) |
| TableView | Placeholder | — (placeholder) |
| IndicatorView | ✅ Dots, or its IndicatorTemplate | ✅ |
| RefreshView | Content only (a remote can't pull to refresh) | ✅ Pull down at the top of the content (touch, pen or mouse) to refresh; content stays down with the spinner while refreshing |
| SwipeView | Content only (its swipe items never open) | ✅ Pointer/touch drag reveals Left/Right/Top/Bottom items (Reveal and Execute modes), `Open`/`Close` from code, `SwipeTransitionMode` Reveal and Drag (from the iOS/Android platform-specifics) |

### Layouts

All layouts work on both platforms: `VerticalStackLayout`, `HorizontalStackLayout`, `Grid`, `FlexLayout`, `AbsoluteLayout`, `ScrollView`, `ContentView`, `Border`, `Frame`.

### Graphics & Shapes

| Feature | tvOS | Web |
|---------|------|-----|
| GraphicsView | ✅ CoreGraphics (paths, arcs, text, gradients, images, shadows, clips, blend modes); one draw per frame | ✅ Canvas 2D (paths, arcs, text, gradients, images); redraws at most once per frame, not while off screen |
| Shapes (Rectangle, Ellipse, Line, Polyline, Polygon, Path) | ✅ | ✅ SVG |
| Shadow | ✅ | ✅ `box-shadow` |
| Gradient Brushes (Linear, Radial) | ✅ Layouts, Border, pages (controls use the first stop) | ✅ CSS gradients |

### Gestures

| Gesture | tvOS | Web |
|---------|------|-----|
| Tap | ✅ Select on the remote (the view becomes focusable) | ✅ |
| Pan | — | ✅ |
| Swipe | — | ✅ |
| Pinch | — | ✅ Two touches, trackpad pinch, Ctrl + wheel |
| Drag and drop | — | ✅ In-page drags (mouse, or a held touch), with a preview under the pointer; files and text dragged in from outside the page |
| Pointer (Hover) | — | ✅ |

### Infrastructure

| Component | tvOS | Web |
|-----------|------|-----|
| Application | NSObject | `WebMauiApplication` |
| Window | UIWindow + UIViewController | Full-viewport element, `ResizeObserver` |
| Dispatcher | GCD (DispatchQueue.MainQueue) | JS event loop (`MessageChannel`) |
| DispatcherTimer | NSTimer | `setTimeout` / `setInterval` |
| Dialogs (Alert, Confirm, Prompt) | ✅ UIAlertController | ✅ `<dialog>` |
| Font Management | ✅ | ✅ CSS Font Loading API (variable fonts) |
| Dark/Light Mode | ✅ | ✅ `prefers-color-scheme` and `UserAppTheme` |
| Animations | ✅ | ✅ `requestAnimationFrame` ticker |
| FormattedText / Spans | — | ✅ |
| InputTransparent | ✅ | ✅ `pointer-events` |
| Toolbar | — | ✅ ToolbarItems in the navigation bar |
| Window Resize Relayout | — | ✅ |
| XAML | — (C# pages) | ✅ XamlC and SourceGen inflators, including trimmed Release |

### Third-party control libraries

Controls built from standard MAUI views run unchanged; controls that ship their own platform
handlers only for iOS, Android or Windows need a web handler first. As a check, the core
[Shiny.Maui.Controls](https://github.com/shinyorg/controls) 2.3.1 package was run against the
backend unmodified: 71 of its 74 controls render and run without errors, from TableView, DataGrid,
the schedulers and Chat to dialogs, toasts, floating panels and walkthroughs. `CarouselGallery`,
`StaggeredGrid` and `VirtualizedGrid` use native recycler views and have no web handler. A few
features fall short: the `ImageEditor` canvas stays blank and `SignaturePad` exports an empty PNG
(both rely on platform image APIs plain `net11.0` lacks), the indeterminate `ProgressBar` doesn't
animate (it starts in `Loaded`, which fires before layout on `net11.0`), and DataGrid inline row
editing doesn't appear.

SampleWeb's Shiny Controls tab runs these against the published packages with no web handlers:
floating panels (bottom, top, dual and minimized-header sheets), ChatView, SignaturePad, the scheduler
(calendar, agenda, list), Gantt, `Shiny.Maui.Controls.Diagram`, `Shiny.Maui.Controls.MermaidDiagrams` and
ImageViewer, plus the Office viewers below. Two gaps come from the controls' `net11.0` build, not the
web backend: SignaturePad's PNG export returns an empty stream (drawing works), and ImageEditor can't show
an image, because MAUI's `net11.0` `PlatformImage` reads a PNG's size from its signature bytes.

#### SkiaSharp

`SkiaSharp.Views.Maui` ships its view handlers only for the native platforms, so `Platform.Maui.Web.SkiaSharp`
provides `SKCanvasView` for the web. Reference it next to `Platform.Maui.Web` and call `UseSkiaSharpWeb()`
**instead of** `UseSkiaSharp()`:

```csharp
builder
    .UseMauiAppWeb(_ => new App())
    .UseSkiaSharpWeb();   // Platform.Maui.Web.SkiaSharp (namespace Microsoft.Maui.Platform.Web.Hosting)
```

Skia itself (`SkiaSharp.NativeAssets.WebAssembly`) is linked into the app's `dotnet.native.wasm`, so the app
needs the `wasm-tools` workload and every build relinks the native runtime. The package turns this on for you.

- **SKCanvasView** renders on WebAssembly into a raster surface at the device pixel ratio, and each frame
  is copied onto a `<canvas>` in one interop call. It supports `PaintSurface`, `InvalidateSurface`
  (at most one paint per animation frame, and none while the view is off screen), `CanvasSize`,
  `IgnorePixelScaling`, and `EnableTouchEvents` with `Touch` for mouse, touch and pen (pointer ids, buttons,
  pressure, wheel). A handled press captures the pointer and stops the browser from scrolling.
- Not supported yet: `SKGLView` (WebGL) and the `SKImageImageSource` family of image sources. Skia on the
  web has no system fonts; load typefaces with `SKTypeface.FromStream` (for example from a MauiAsset).

**Shiny Office controls.** `Shiny.Maui.Controls.Office` draws on `SKCanvasView`, so its viewers run on the
web with this package. Call `UseShinyOffice()` **before** `UseSkiaSharpWeb()` (it registers SkiaSharp's own
handlers, and the last registration wins), and register fonts with `OfficeFontRegistry.Default`, or every
document draws in Skia's monospace fallback. SampleWeb bundles Carlito and Caladea, the metric-compatible
Calibri and Cambria substitutes, as MauiAssets (`Pages/Shiny/Office/OfficeWebFonts.cs`). `SpreadsheetView`,
`DocumentView` and `SlideView` work, and so do the editors (`DocumentEditorView`, `SlideEditorView`,
`NotebookEditorView`) from Shiny controls 3.1.0, which stopped creating a MAUI `FilePickerFileType` (it
throws on plain `net11.0`). Office text shaping (Devanagari, Thai, Arabic) needs
`HarfBuzzSharp.NativeAssets.WebAssembly`, which `Shiny.Maui.Controls.Office.Web` references. SampleWeb also uses
`Shiny.Maui.Controls.Office.Web`: call `UseShinyOfficeWeb()` instead of
`UseShinyOffice()` and `UseSkiaSharpWeb()`. It adds a handler for the editors' hidden text input that sends
Backspace, Delete, the arrows, Home/End, Tab, Escape and the Ctrl/⌘ shortcuts into the editors, and makes
the Spreadsheet's grid focusable, with its keys sent to the sheet: typing on a cell edits it in place, and
the arrows, F2, Delete and Excel's shortcuts work. It also registers `WebOfficeDocumentStore` for the
editors' File menu: on Chromium, Open and Save As are the system file dialogs and Save writes back over the
opened file; on Safari and Firefox, Open is a file input and every save is a download. Print opens the PDF
in a new tab.

#### Maps

`Microsoft.Maui.Controls.Maps` ships map handlers only for the native platforms, so `Platform.Maui.Web.Maps`
provides MAUI's own `Map` control for the web, drawn by [Leaflet](https://leafletjs.com). App code written
against `Map`, `Pin`, `Polygon`, `Polyline` and `Circle` runs unchanged. Reference the package next to
`Platform.Maui.Web` and call `UseMauiMapsWeb()` **instead of** `UseMauiMaps()`:

```csharp
builder
    .UseMauiAppWeb(_ => new App())
    .UseMauiMapsWeb();   // Platform.Maui.Web.Maps (namespace Microsoft.Maui.Platform.Web.Hosting)
```

No API key is needed. Leaflet 1.9.4 and Leaflet.markercluster 1.5.3 are bundled in the package (BSD-2 and MIT;
their licences ship next to them) and load when the first map appears, so apps without a map don't download
them. Tiles come from OpenStreetMap (Street) and Esri World Imagery (Satellite, and Hybrid with Esri's labels).
Both have usage policies; OpenStreetMap's public servers are for
[light use](https://operations.osmfoundation.org/policies/tiles/), so point a busy app at a commercial or
self-hosted tile service:

```csharp
builder.UseMauiMapsWeb(options =>
{
    options.StreetTiles = new WebMapTileLayer(
        "https://tiles.example.com/{z}/{x}/{y}.png",
        "&copy; Example Maps, &copy; OpenStreetMap contributors") { MaxZoom = 20 };
});
```

- **Supported:** `MapType` (Street, Satellite, Hybrid), `IsScrollEnabled` and `IsZoomEnabled`, `MoveToRegion`
  (animated or not) and `VisibleRegion`, which follows the user's panning and zooming. Pins support `Label`,
  `Address`, `ImageSource` (URI, file, font and stream images), `MarkerClicked`, `InfoWindowClicked`,
  `ShowInfoWindow` and `HideInfoWindow`, and live changes to any of these. Also polylines, polygons and circles
  (stroke, fill, `IsVisible`, `ZIndex` and click events), `MapClicked`, `MapLongClicked` (long press, or right
  click on desktop), `IsShowingUser` with `UserLocationChanged` (the browser's geolocation), and
  `IsClusteringEnabled` with `ClusteringIdentifier`, `ClusterClicked` and custom cluster images
  (`ClusterImageSource`/`ClusterImageProvider`, URI and file images).
- **Not supported:** `IsTrafficEnabled` (there is no keyless traffic layer) and `MapStyle` (Google Maps style
  JSON). The browser asks before sharing the user's location, and only on HTTPS or localhost.

#### Shiny CameraView and MediaElement

`Shiny.Maui.Controls.Camera` and `Shiny.Maui.Controls.MediaElement` ship native handlers only, so this
repo provides their web backends as separate packages (`Shiny.Maui.Controls.Camera.Web`,
`Shiny.Maui.Controls.MediaElement.Web`). Reference them next to `Platform.Maui.Web` and call the web registration **instead of**
`UseShinyCamera()` / `UseShinyMediaElement()`:

```csharp
builder
    .UseMauiAppWeb(_ => new App())
    .UseShinyControls()
    .UseShinyCameraWeb()          // Shiny.Maui.Controls.Camera.Web
    .UseShinyMediaElementWeb();   // Shiny.Maui.Controls.MediaElement.Web (MediaElement + VideoText)
```

Their JavaScript ships as static web assets and loads on first use, so nothing goes in `index.html`.

- **CameraView** streams `getUserMedia` into a `<video>`. It supports picking the camera (`Facing`, `CameraId`),
  `IsActive`, zoom and torch where the browser exposes them, `ScaleMode`, `ShowPreview`, the built-in filters
  (as CSS filters, baked into stills), JPEG photos, and `MediaRecorder` video written to the wasm file
  system. Frame analyzers, flash, focus and drawn effects aren't supported, nor is the modal
  `IMediaService` flow. Browsers only allow the camera over HTTPS or on localhost.
- **MediaElement** plays through one `<video>` element that moves between the inline and fullscreen
  surfaces without re-buffering. It covers the transport bar, seeking, volume, speed, looping, aspect,
  buffering progress, picture-in-picture, a screen wake lock (`KeepScreenOn`) and Media Session metadata
  and controls. `Uri`, `Resource` (MauiAssets) and `File` sources work; what plays depends on the
  browser's codecs.
- **VideoText** gets its own web handler (`net11.0` VideoText otherwise falls back to a plain label):
  a looping, muted video shown through the letters, with the overlay, marquee, auto-fit and fonts
  drawn from the same SVG as Shiny's Blazor VideoText. Without an overlay the text is a CSS mask
  image, which browsers draw with system fonts only.

#### Core Shiny controls without a web build

A few controls in `Shiny.Maui.Controls` have native handlers or native input sources only.
`Shiny.Maui.Controls.Web` adds their browser side.
Call it after `UseShinyControls()`:

```csharp
builder
    .UseShinyControls()
    .UseShinyControlsWeb();
```

- **StaggeredGrid**: a scrolling waterfall layout that puts each item in the shortest column. Every item is
  created up front (no virtualization). A tap raises `ItemSelected` and scrolling past 80% raises
  `LoadMoreRequested`.
- **VirtualizedGrid**: drawn by the web `CollectionView`, so it virtualizes, with columns, spacing, cell
  padding, groups and headers, the load-more button and threshold loading.
- **CarouselGallery**: a horizontal scroller. Items scale by distance from the centre and snap to it when
  scrolling stops, and `CurrentPosition` / `PositionChanged` follow. `IsInfinite` isn't supported.
- **Keyboard shortcuts**: a browser key source for `KeyboardShortcuts.Shortcuts` and
  `IKeyboardShortcutService`. The engine reports the platform as `Other`, so `Primary` is Ctrl, also on a Mac.
- **File drop**: an `IFileDropService` over the page's drag events, with the same `FileDropOptions`
  filtering. Dropped files have no `FullPath`; read them with `OpenReadAsync`.

The handlers compose MAUI views the web backend already renders (a `ScrollView`, a `CollectionView`, a
layout) and reach the package's internal members through `UnsafeAccessor`, so they work trimmed and AOT
compiled. Since Shiny controls 3.1.1, `MediaPickerButton`, `ImageEditor`, ChatView attachments and the Office
pickers work in the browser with no extra package: picked files open from their `FullPath`, and images
decode through the `IImageLoadingService` that `Platform.Maui.Web.SkiaSharp` registers.

## Lifecycle Events

Both platforms fire standard `IWindow` lifecycle methods and support MAUI's `ConfigureLifecycleEvents` builder pattern.

### IWindow Lifecycle

| IWindow Method | tvOS Trigger | Web Trigger |
|---|---|---|
| `Created()` | App launch | App start |
| `Activated()` | App becomes active | App start, tab shown |
| `Deactivated()` | App resigns activation | Tab hidden |
| `Stopped()` | App enters background | Tab hidden |
| `Resumed()` | App enters foreground | Tab shown |
| `Destroying()` | App terminating | `Application.CloseWindow` |

### Platform-Specific Lifecycle Events

```csharp
builder.ConfigureLifecycleEvents(events =>
{
    events.AddWeb(web => web
        .OnMauiApplicationCreated(app => { })
        .OnWindowCreated(window => { /* WebWindow */ })
        .OnVisibilityChanged(visible => { })
    );
});
```

## Essentials

Platform-specific implementations of MAUI Essentials APIs.

### Setup

```csharp
// tvOS (MauiProgram.cs): registers the implementations; MAUI sets the static facades (Preferences.Default...) at Build()
builder.UseTvOSEssentials();

// Web (MauiProgram.cs)
builder.UseWebEssentials();
```

Then use the standard MAUI Essentials APIs:
```csharp
var appName = AppInfo.Name;
var version = AppInfo.VersionString;
var theme = AppInfo.RequestedTheme;
var model = DeviceInfo.Model;
```

### Supported APIs

| API | tvOS | Web | Notes |
|-----|------|-----|-------|
| AppInfo | ✅ | ✅ | Package name, version, build, theme, layout direction |
| DeviceInfo | ✅ | ✅ | Model, manufacturer, device name, OS version, platform, idiom |
| Connectivity | ✅ | ✅ | Network access status, connection profiles, change events |
| Battery | — | ✅ | Web: Battery API where the browser has it |
| DeviceDisplay | ✅ | ✅ | Web: also KeepScreenOn via the Wake Lock API |
| FileSystem | ✅ | ✅ | Web: in-memory directories; app package files fetched from the site |
| Preferences | ✅ | ✅ | tvOS: NSUserDefaults, Web: localStorage |
| SecureStorage | ✅ | ❌ | Web throws `PlatformNotSupportedException`: a browser has nowhere safe to keep secrets |
| FilePicker | — | ✅ | |
| MediaPicker | — | ✅ | |
| TextToSpeech | ✅ | ✅ | tvOS: AVSpeechSynthesizer, Web: `speechSynthesis` |
| Clipboard | ✅ | ✅ | tvOS: in-process, Web: async Clipboard API |
| Browser | — | ✅ | |
| Share | — | ✅ | Web Share API, with fallbacks |
| Launcher | — | ✅ | |
| Map, Email, PhoneDialer, Sms | — | ✅ | URL schemes |
| Geolocation | — | ✅ | |
| Accelerometer, Gyroscope, Compass, OrientationSensor | — | ✅ | Device motion and orientation events |
| Vibration, HapticFeedback | — | ✅ | `navigator.vibrate` |
| SemanticScreenReader | — | ✅ | ARIA live region |

## Prerequisites

> **Important:** JetBrains Rider and Visual Studio will not compile the tvOS projects. The `net11.0-tvos` TFM is not recognized by IDE build systems. Build tvOS **through the CLI** using the `dotnet` command.

### .NET SDK

Install the latest [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).

Both backends build against .NET MAUI **11.0.0** (`MauiVersion` in [`Directory.Build.props`](Directory.Build.props)),
so apps using the packages get MAUI 11.0.0 or later.

### Workloads

```bash
dotnet workload install tvos
dotnet workload list   # verify
```

The web backend needs no workload. The Skia backend needs the workload of each host you build: `macos`, `ios`,
`android`, and `wasm-tools` for the Skia web host (`dotnet workload install macos ios android wasm-tools`).

### Xcode

Xcode must be installed for the tvOS SDK:

```bash
sudo xcode-select -s /Applications/Xcode.app
```

## Building & Running

```bash
# tvOS (simulator): builds, installs and launches; add --device <id> when several are available
dotnet run --project samples/SampleTv --list-devices
dotnet run --project samples/SampleTv --device <identifier>

# Web: dev server with debugging (open the printed URL)
dotnet run --project samples/SampleWeb

# Web: tests
dotnet test tests/Platform.Maui.Web.Tests
dotnet publish samples/SampleWeb -c Release -o artifacts/SampleWeb
node tests/browser/smoke.mjs artifacts/SampleWeb/wwwroot
cd tests/playwright && npm ci && npx playwright install chromium webkit && npx playwright test

# Web: regenerate the README screenshots (docs/web/images) from the published sample
cd tests/playwright && npm run screenshots

# Skia: the gallery on each host (one project; -f picks the host, and net11.0 is Linux)
dotnet build samples/SampleSkia/SampleSkia -f net11.0-macos -t:Run
dotnet build samples/SampleSkia/SampleSkia -f net11.0-ios -r iossimulator-arm64 -t:Run
dotnet build samples/SampleSkia/SampleSkia -f net11.0-android -t:Run
dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -o artifacts/SampleSkia   # then serve artifacts/SampleSkia/wwwroot
```

The drawn backends (`Platform.Maui.Skia`, `Platform.Maui.Impeller` and `Platform.Maui.Graphics`) are multitargeted,
and the target frameworks come from `DrawnTargetFrameworks` in [`Directory.Build.props`](Directory.Build.props). On
macOS it's all six (net11.0, net11.0-android, net11.0-ios, net11.0-macos, net11.0-windows, net11.0-browser); elsewhere
it's net11.0, net11.0-windows and net11.0-browser, because restoring the Android, iOS and macOS targets needs their
workloads. Override it with `-p:DrawnTargetFrameworks=...` (for example `-p:DrawnTargetFrameworks=net11.0` for the
portable core alone).

### Hot reload

`dotnet watch` (or an IDE's hot reload) works on every backend and host, with nothing to set up: edit C# or XAML and
the running app updates. The backends redraw and re-measure after each change, and the galleries re-create the page
that's open. It's Debug only, and trimmed Release builds don't contain it. See [docs/hot-reload.md](docs/hot-reload.md).

```bash
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0-browser
dotnet watch --project samples/SampleImpeller/SampleImpeller -f net11.0-macos
```

## Versions & releases

The web packages (`Platform.Maui.Web*`) have one version, set by `NextVersion` in
[`Directory.Build.props`](Directory.Build.props). CI ([`.github/workflows/build.yml`](.github/workflows/build.yml))
builds and tests every push and pull request:

| Trigger | Packages | Published to |
|---|---|---|
| Tag `vX.Y.Z` or `vX.Y.Z-beta.N` | exactly `X.Y.Z` / `X.Y.Z-beta.N` of the web packages | nuget.org, plus a GitHub Release with the packages |
| Branch pushes (including `main`), pull requests | `<NextVersion>-preview.<run number>` | build artifacts only |
| Local builds | `<NextVersion>-dev` | `artifacts/nuget` |

The tvOS packages (`Platform.Maui.TvOS`, `Platform.Maui.Essentials.TvOS`) have their own version, `TvOSNextVersion`:
a tag `tvos-vX.Y.Z` (for example `tvos-v0.9.5-beta`) publishes exactly that version of the two and nothing else. Up to
`v0.9.4-beta` they were released by the `v` tags together with web; a `vX.Y.Z` tag no longer publishes them.

The Skia packages (`Platform.Maui.Skia*`) have their own version, `SkiaNextVersion`: a tag `skia-vX.Y.Z` (for example
`skia-v0.1.0-beta.1`) publishes exactly that version of the Skia packages and nothing else, and a `vX.Y.Z` tag never
publishes them. Other builds are `<SkiaNextVersion>-preview.<run>` or `-dev`. The Maui.Graphics (`mg-vX.Y.Z`),
Impeller (`impeller-vX.Y.Z`) and drawn layer (`drawn-vX.Y.Z`) packages work the same way.

The `Shiny.Maui.Controls.*` packages of this repo (the Shiny controls' web, drawn and tvOS backends, `controls.slnf`)
share one version, `ControlsNextVersion`: a tag `controls-vX.Y.Z` (for example `controls-v1.0.0-beta.1`) publishes
exactly that version of all ten and nothing else. Each depends on the newest released `v`, `tvos-v`, `skia-v` and
`drawn-v` versions of the platform packages it uses, so release those first.

To release, push a tag, e.g. `git tag v0.4.0 && git push origin v0.4.0`. A tag with a suffix
(`v0.4.0-beta.1`) is marked as a prerelease. After a release, bump `NextVersion` (here to `0.4.1` or
`0.5.0`) so the next previews sort above it (`TvOSNextVersion` after a `tvos-v` tag, and so on).

## Key Technical Notes

* MAUI NuGet packages resolve to the `net11.0` (platform-agnostic) assembly for unsupported TFMs. `ToPlatform()` returns `object` — custom `ViewExtensions` casts to the native view type.
* The platform-agnostic `ViewHandler` has no-op `PlatformArrange` and returns `Size.Zero`. Custom base handlers (`TvOSViewHandler`, `WebElementHandler`) override these to bridge MAUI layout to native view frames.
* Controls registers stub handlers (which throw) for every control type on unsupported platforms, so each backend registers its own handler for every concrete type. The web backend has a unit test that fails if any type still resolves to a stub.
* The tvOS sample uses pure C# pages (no XAML). On the web, XAML needs no backend support: the `Microsoft.Maui.Controls` package compiles `*.xaml` and adds MAUI's implicit usings in any project, `UseMaui` or not. An existing app's XAML can be reused by a web project that links its files; see [XAML and existing MAUI apps](docs/web/readme.md#xaml-and-existing-maui-apps).

* tvOS apps built with the tvOS 27 SDK must use the UIScene life cycle. `TvOSMauiApplication` returns the scene configuration from code and `TvOSMauiSceneDelegate` hosts the MAUI window, so apps need no `UIApplicationSceneManifest` in Info.plist.

## tvOS: focus and the Siri Remote

There is no touch on Apple TV: the remote moves the system focus engine between focusable views and Select activates the focused one. The tvOS backend maps MAUI onto that:

* **Buttons, switches, pickers, sliders, entries** are focusable and lift when focused, as tvOS controls do.
* **Any view with a `TapGestureRecognizer`** (a `Border` card, a layout) becomes focusable; Select raises its taps (`Tapped` and `Command`). A focused `Border` shows a ring along its shape.
* **CollectionView items** are focusable cells. Select picks the item (`SelectionMode` Single or Multiple) and raises taps on the template's root. Templates get the `Selected` and `Focused` visual states.
* **`view.Focus()`** moves focus programmatically.
* **Menu** pops the current `NavigationPage` page (and leaves the app from the root), and focus returns to the item that opened the page.
* **Tabs** switch as focus moves along the tab bar; moving up from a page returns to the selected tab.
* **FlyoutPage, and Shell's flyout,** are a side menu: moving left past the page's leftmost item, or pressing Menu
  where there is nothing to go back to, opens it over the page; moving right, or choosing an item, closes it and the
  focus returns where it was. With the menu open, Menu leaves the app, as tvOS expects at an app's root.
  `FlyoutLayoutBehavior.Split` (FlyoutPage) and `FlyoutBehavior.Locked` (Shell) dock it beside the page instead.
* **Shell** shows an item's sections as the tab bar and a section's contents as a second, smaller row below it;
  Menu goes back through Shell (the page's `OnBackButtonPressed`, `BackButtonBehavior`'s command, then a pop).

`CollectionViewHandler.FocusInset` keeps room around items so a focused item can grow without being clipped.

## Dialogs

Dialogs (`DisplayAlertAsync`, `DisplayActionSheetAsync`, `DisplayPromptAsync`) are supported on both backends: as HTML `<dialog>` elements on the **web** and as `UIAlertController` on **tvOS**.

MAUI's dialog system uses an internal `AlertManager`. The web backend implements its internal `IAlertManagerSubscription` with `DispatchProxy` (which works on WebAssembly, including trimmed builds). tvOS can't use `DispatchProxy` (no runtime code generation, even in the simulator), so it registers the keyed `Func<Page, …Arguments, Task<…>>` services MAUI 10's `AlertManager` looks up (`TvOSDialogs`), which work under full AOT.

## Status: TODO and known gaps

Both backends are experimental. This is what is missing or doesn't work yet; anything not listed in
the [handler tables](#handlers-implemented) above is also unsupported.

### Web

**Not working yet**
* **Not rendered:** ListView and TableView (obsolete; placeholders), BlazorWebView.
* **Essentials from .NET MAUI's platform-neutral build:** `Permissions` and `FilePickerFileType`
  (and so `PickOptions`) throw on plain `net11.0`; pick files with an `<input accept>` string
  (`WebFilePickerExtensions`).
* **WebView:** script evaluation and history only work for same-origin content.
* **Threads:** only the default single-threaded WebAssembly runtime is supported.

**Behaves differently from native**
* **`Loaded` fires before the first layout pass** (sizes are still -1), which is MAUI Controls' own
  behaviour on platform-agnostic targets. Do size-dependent work in `SizeChanged`.
* **GraphicsView images** draw, but MAUI's `net11.0` `PlatformImage` can't decode, so an image's
  `Width`/`Height` are wrong; code that sizes drawing from them misplaces it.
* **Essentials facades** (`Preferences.Default`, …) are connected when the app is built, through .NET
  MAUI's DI bridge, as on the other third-party backends: code that runs while the app configures
  services should take them from DI.
* **Multiple windows:** windows opened with `Application.OpenWindow` float inside the page (draggable,
  resizable, closable), above the page's own window.
* **Essentials:** SecureStorage throws (a browser has nowhere safe to keep secrets), FileSystem
  directories live in memory and are lost on reload, and pickers, clipboard reads, sharing and
  motion sensors need a user gesture.
* **XAML:** the XamlC and SourceGen inflators are verified; the Runtime inflator isn't tested.

More detail is in the [web guide](docs/web/readme.md#known-limitations).

### tvOS

* **Not on Apple TV (by design):** WebView and HybridWebView (tvOS has no web view), ListView and TableView (use
  CollectionView) show a placeholder; SwipeView and RefreshView show their content without the gesture. Each logs
  once. `SAMPLETV_CHECK_HANDLERS=1` makes SampleTv list any control type left without a handler.
* **Editor:** the TV keyboard edits one line, so editing turns line breaks into spaces.
* **The Debug-only freeze** (seen once in the simulator and never reproduced: the main thread waited on the
  Objective-C runtime lock while running in the interpreter) is a simulator Debug issue. A Debug simulator build runs
  the app's code in the CoreCLR interpreter (Hot Reload's modifiable assemblies) and registers the app's own
  Objective-C classes, such as each handler's UIView subclass, with the runtime when they are first used (.NET 11's
  `partial-static` registrar). That registration takes the runtime lock. A Release build runs ReadyToRun code, and a
  device build, Debug or Release, registers every class at build time (`trimmable-static`). To rule the registrar out
  in the simulator, build with `-p:Registrar=trimmable-static` (SampleTv runs with it).
  Clean `bin` and `obj` when switching registrars: an incremental build that switches back leaves a
  type map behind that crashes at launch.
* **Pages and navigation:** Shell's flyout lists its items as text (no icons or badges) and there is no navigation
  bar (tvOS apps have none: Menu is the back button), so toolbar items and `BackButtonBehavior`'s text and icon
  aren't shown; its command still runs on Menu. Page pushes and pops don't animate.
* **Gestures:** only tap (Select on the remote).
* **Platform integration:** remote swipes and Play/Pause reach the app through `TvRemote` and `RemoteCatcher` in
  Shiny.Maui.Controls.TvOS, and Top Shelf through its TopShelf library; the backend alone has neither.

### General

* The multitargeted [`samples/Sample`](samples/Sample) project doesn't build yet; use `SampleTv` and `SampleWeb`.
* Multi-window support, and accessibility beyond the web backend's ARIA roles and live regions.

## Commercial Support

Shipping this to production? [ShinySoft Technologies](https://shinysoft.biz), the company that builds and maintains the Shiny libraries, offers priority issue response, support agreements, architecture reviews and private office hours. See [Commercial Support](https://shinylib.net/foundation/support/?utm_source=github&utm_medium=readme#commercial-support) or [get in touch](https://shinysoft.biz/contact?utm_source=github&utm_medium=readme). Community support through GitHub issues and discussions stays free.
