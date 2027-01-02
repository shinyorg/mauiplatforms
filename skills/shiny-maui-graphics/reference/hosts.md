# Maui.Graphics heads per host

Each head references the shared project (omitted below) and calls `ConfigureApp()`. Every head but Linux references
the one `Platform.Maui.Graphics` package (NuGet picks the host from the head's target framework), and macOS and
Windows add `Platform.Maui.Drawn.Essentials` (Linux: `Platform.Maui.Drawn.Linux.Essentials`), shared by every drawn
backend. Versions: `*-*` or the latest `mg-v` release (for example `0.2.1-beta`); the Essentials are versioned with
the drawn family (`drawn-v`).

## macOS

```xml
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
    <PackageReference Include="Platform.Maui.Graphics" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.MacOS;

namespace MyApp;

public class MyMacApp : MacMgApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppMgMacOS(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();

    public static void Main(string[] args) => MacMgApplication.Run<MyMacApp>(args);
}
```

Run with `dotnet run`.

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
    <PackageReference Include="Platform.Maui.Graphics" Version="*-*" />
    <BundleResource Include="Resources\**\*" Link="Resources\%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.iOS;

namespace MyApp;

public class MyIosApp : IosMgApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppMgIos(_ => new App())
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static void Main(string[] args) => IosMgApplication.Run<MyIosApp>(args);
}
```

The package merges the scene manifest (and a default launch screen) into `Info.plist`.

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
    <PackageReference Include="Platform.Maui.Graphics" Version="*-*" />
    <AndroidAsset Include="Resources\**\*" Link="Assets\%(Filename)%(Extension)" />
    <MauiSplashScreen Include="Resources\Splash\splash.svg" Color="#512BD4" BaseSize="128,128" />
  </ItemGroup>
</Project>
```

```csharp
using Android.App;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Android;

namespace MyApp;

[Activity(MainLauncher = true, Exported = true, Theme = "@style/Maui.SplashTheme",
    ConfigurationChanges = HandledConfigurationChanges)]
public class MainActivity : MgActivity
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppMgAndroid(_ => new App())
        .ConfigureApp()
        .Build();
}
```

`AndroidManifest.xml` with `android.permission.INTERNET`. Run with `dotnet build -t:Run`.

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
    <PackageReference Include="Platform.Maui.Graphics.Linux" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Linux.Essentials" Version="*-*" />
    <!-- Copied next to the executable, where the host loads them by name. -->
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Linux;

namespace MyApp;

public class MyLinuxApp : LinuxMgApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppMgLinux(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static void Main(string[] args) => LinuxMgApplication.Run<MyLinuxApp>(args);
}
```

Publish with `dotnet publish -r linux-x64` (or `linux-arm64`). Fonts come from fontconfig, images from GdkPixbuf.

## Windows (builds; never run on Windows yet)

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
    <PackageReference Include="Platform.Maui.Graphics" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Windows;

namespace MyApp;

public class MyWindowsApp : WindowsMgApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppMgWindows(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => WindowsMgApplication.Run<MyWindowsApp>(args);
}
```

Plain Win32 with GDI+, no Windows App SDK.
