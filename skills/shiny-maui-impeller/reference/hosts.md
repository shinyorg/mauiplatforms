# Impeller heads per host

Each head references the shared project (omitted below) and calls `ConfigureApp()`. Project files are the Skia
backend's with the Impeller package names; only the differences are spelled out. Every head but Linux references the
one `Platform.Maui.Impeller` package (NuGet picks the host, and the matching `Platform.Maui.Impeller.Native.*`, from
the head's target framework), and macOS and Windows add `Platform.Maui.Drawn.Essentials` (Linux:
`Platform.Maui.Drawn.Linux.Essentials`), shared by every drawn backend and versioned with the drawn family
(`drawn-v`).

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
    <PackageReference Include="Platform.Maui.Impeller" Version="*-*" />
    <BundleResource Include="Resources\**\*" Link="Resources\%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.iOS;

namespace MyApp;

public class MyIosApp : IosImpellerApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppImpellerIos(_ => new App())
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static void Main(string[] args) => IosImpellerApplication.Run<MyIosApp>(args);
}
```

The package bundles `impeller.framework`. Run with `dotnet run`.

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
    <PackageReference Include="Platform.Maui.Impeller" Version="*-*" />
    <AndroidAsset Include="Resources\**\*" Link="Assets\%(Filename)%(Extension)" />
    <!-- Shown until Impeller's first frame (the activity's Maui.SplashTheme). -->
    <MauiSplashScreen Include="Resources\Splash\splash.svg" Color="#512BD4" BaseSize="128,128" />
  </ItemGroup>
</Project>
```

```csharp
using Android.App;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Android;

namespace MyApp;

[Activity(MainLauncher = true, Exported = true, Theme = "@style/Maui.SplashTheme",
    ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : ImpellerActivity
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppImpellerAndroid(_ => new App())
        .ConfigureApp()
        .Build();
}
```

`AndroidManifest.xml` with `android.permission.INTERNET` as for Skia. Run with `dotnet build -t:Run`.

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
    <OverrideHtmlAssetPlaceholders>true</OverrideHtmlAssetPlaceholders>
    <!-- Optional: the package leaves HarfBuzzSharp.dll to the interpreter. -->
    <!-- <RunAOTCompilation>true</RunAOTCompilation> -->
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Impeller" Version="*-*" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;

namespace MyApp;

public class MyWebApp : WebImpellerApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppImpellerWeb(_ => new App())
        .UseWebEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static Task Main() => new MyWebApp().RunAsync();
}
```

`wwwroot/index.html`: the same import-map page as the Skia web head (`<script type="importmap"></script>` plus an inline
module calling `dotnet.create()` and `runMain()`). Needs `wasm-tools` (the package sets `WasmBuildNative`). Publish
with `dotnet publish -c Release` and serve `wwwroot`. Splash: `WebSplashScreen` in `Microsoft.Maui.Platform.Impeller.Web`.

## Linux

```xml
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
    <PackageReference Include="Platform.Maui.Impeller.Linux" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Linux.Essentials" Version="*-*" />
    <Content Include="Resources\**\*" Link="%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Linux;

namespace MyApp;

public class MyLinuxApp : LinuxImpellerApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppImpellerLinux(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static void Main(string[] args) => LinuxImpellerApplication.Run<MyLinuxApp>(args);
}
```

Natives ship for `linux-x64` and `linux-arm64`. Runs on Wayland and X11 (`GDK_BACKEND` picks one).

## Windows

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-windows</TargetFramework>
    <OutputType>WinExe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableWindowsTargeting>true</EnableWindowsTargeting>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Impeller" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <Content Include="Resources\**\*" Link="%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Windows;

namespace MyApp;

public class MyWindowsApp : WindowsImpellerApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppImpellerWindows(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => WindowsImpellerApplication.Run<MyWindowsApp>(args);
}
```

Natives ship for `win-x64` and `win-arm64` (ANGLE included). WebView shows a placeholder on Linux and Windows.
