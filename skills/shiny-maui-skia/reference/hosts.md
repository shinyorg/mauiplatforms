# Skia heads per host

Every head references `MyApp.Shared` (`<ProjectReference Include="..\MyApp.Shared\MyApp.Shared.csproj" />`, omitted
below) and calls the shared `ConfigureApp()` extension. Every head but Linux references the one `Platform.Maui.Skia`
package (NuGet picks the host from the head's target framework), and macOS and Windows add
`Platform.Maui.Drawn.Essentials` (Linux: `Platform.Maui.Drawn.Linux.Essentials`), shared by every drawn backend.
Versions: float with `*-*` or pin the latest `skia-v` release; `Platform.Maui.Drawn.Essentials` and
`.Drawn.Linux.Essentials` are versioned with the drawn family (`drawn-v`), `Platform.Maui.Web.Essentials` with the
web family.

## macOS

See SKILL.md (`net11.0-macos`, `SupportedOSPlatformVersion` 14.0, `MacSkiaApplication`, `MacSkiaApplication.Run<T>`).
Run with `dotnet run`. Images, fonts and raw files are `MauiImage`/`MauiFont`/`MauiAsset` items.

## iOS

```xml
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
    <PackageReference Include="Platform.Maui.Skia" Version="*-*" />
    <!-- Images, fonts and raw files by name, at the bundle's root. -->
    <BundleResource Include="Resources\**\*" Link="Resources\%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

```csharp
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

The package adds the UIKit scene manifest to `Info.plist`; add an `Info.plist` only for your own keys (usage
descriptions, orientations, background modes). Essentials: MAUI's own. Run with `dotnet run` on a simulator or device.

## Android

```xml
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
    <PackageReference Include="Platform.Maui.Skia" Version="*-*" />
    <!-- Images, fonts and raw files by name, as Android assets. -->
    <AndroidAsset Include="Resources\**\*" Link="Assets\%(Filename)%(Extension)" />
    <!-- Optional: shown until the first frame when the activity uses Maui.SplashTheme. -->
    <MauiSplashScreen Include="Resources\Splash\splash.svg" Color="#512BD4" BaseSize="128,128" />
  </ItemGroup>
</Project>
```

```csharp
using Android.App;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Android;

namespace MyApp;

// With a MauiSplashScreen item use Theme = "@style/Maui.SplashTheme"; without one,
// "@android:style/Theme.DeviceDefault.NoActionBar".
[Activity(MainLauncher = true, Exported = true, Theme = "@style/Maui.SplashTheme",
    ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : SkiaActivity
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppSkiaAndroid(_ => new App())
        .ConfigureApp()
        .Build();
}
```

```xml
<!-- Platforms/Android/AndroidManifest.xml (or AndroidManifest.xml at the project root) -->
<manifest xmlns:android="http://schemas.android.com/apk/res/android">
  <application android:label="My App" android:supportsRtl="true"></application>
  <uses-permission android:name="android.permission.INTERNET" />
</manifest>
```

Run with `dotnet build -t:Run` on an emulator or device. Essentials: MAUI's own.

## Web

```xml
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
    <!-- Optional; the package leaves SkiaSharp.dll and HarfBuzzSharp.dll to the interpreter. -->
    <!-- <RunAOTCompilation>true</RunAOTCompilation> -->
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="*-*" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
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

```html
<!-- wwwroot/index.html -->
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
    <title>My App</title>
    <style>html, body { margin: 0; height: 100%; }</style>
    <!-- Filled at build time with the runtime scripts' hashed names. -->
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

Needs the `wasm-tools` workload. Publish with `dotnet publish -c Release` and serve `wwwroot` from any static host.
The console logs the renderer (`[maui-skia] Drawing with WebGpu.`); `?maui-skia-backend=webgl` or `raster` forces one.
Trimmed Release builds: same rules as the DOM backend (compiled bindings, or `<TrimmerRootAssembly Include="MyApp.Shared" />`).
The web splash (`MauiSplashScreen`, `WebSplashScreen` in `Microsoft.Maui.Platform.Skia.Web`) works as on the DOM backend.

## Linux (GTK 4)

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>   <!-- no Linux TFM -->
    <OutputType>Exe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia.Linux" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Linux.Essentials" Version="*-*" />
    <!-- Fonts, images and raw files by name, next to the executable. -->
    <Content Include="Resources\**\*" Link="%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

```csharp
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

Needs GTK 4 at runtime (`sudo apt install libgtk-4-1`). Run with `dotnet run`; publish with
`dotnet publish -r linux-x64` (or `linux-arm64`). Status: `docs/skia/linux.md`.

## Windows (Win32; preview, not yet run on Windows)

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <!-- No OS version: MAUI's portable assemblies, no Windows App SDK. -->
    <TargetFramework>net11.0-windows</TargetFramework>
    <OutputType>WinExe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- Only to build it on macOS or Linux. -->
    <EnableWindowsTargeting>true</EnableWindowsTargeting>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Skia" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <Content Include="Resources\**\*" Link="%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

```csharp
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

Draws with Direct3D 12, falling back to OpenGL and then the CPU. Status and smoke-test checklist: `docs/skia/windows.md`.

## Android ReadyToRun (optional)

With a trimmed CoreCLR `PublishReadyToRun` build using crossgen2 `--partial`, the Android host profiles the backend's
assemblies (`SkiaReadyToRunAssembly` items, add your own by assembly name) so their startup code is precompiled;
`<SkiaReadyToRunBackend>false</SkiaReadyToRunBackend>` turns it off. Details: comments in
`src/Platform.Maui.Skia/buildTransitive/Platform.Maui.Skia.Android.props` and `.targets`.
