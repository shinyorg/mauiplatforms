# Single project, web heads beside an app, libraries, WebAuthenticator

## Single project: the browser as another target framework

New app: `dotnet new maui-browser -n MyApp`. Converting an existing MAUI app:

```xml
<Project Sdk="Platform.Maui.Web.Sdk/0.9.1-beta">   <!-- pin the SDK here or in global.json's msbuild-sdks -->
  <PropertyGroup>
    <!-- Plural even for one: the SDK picks the WebAssembly SDK per target framework (MAUIWEB001 otherwise). -->
    <TargetFrameworks>net11.0-android;net11.0-ios;net11.0-maccatalyst;net11.0-browser</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <UseMaui>true</UseMaui>
    <SingleProject>true</SingleProject>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <ApplicationTitle>My App</ApplicationTitle>
  </PropertyGroup>
  <ItemGroup>
    <!-- At least the version Platform.Maui.Web needs; $(MauiVersion) may be older (NU1605 downgrade). -->
    <PackageReference Include="Microsoft.Maui.Controls" Version="11.0.10" />
  </ItemGroup>
  <ItemGroup Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'browser'">
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="0.9.1-beta" />
  </ItemGroup>
</Project>
```

```csharp
// Platforms/Browser/Program.cs: compiled for net11.0-browser only
using Microsoft.Maui.Platform.Web;

public class WebApp : WebMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
    public static Task Main() => new WebApp().RunAsync();
}
```

```csharp
// MauiProgram.cs (shared)
#if BROWSER
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Platform.Web.Hosting;
#endif

var builder = MauiApp.CreateBuilder();
#if BROWSER
builder.UseMauiAppWeb(_ => new App()).UseWebEssentials();
#else
builder.UseMauiApp<App>();
#endif
```

Commands: `dotnet build -f net11.0-browser`, `dotnet run -f net11.0-browser`, `dotnet publish -f net11.0-browser -c Release`.

What the SDK does:
- Builds `net11.0-browser` with `Microsoft.NET.Sdk.WebAssembly`, the other TFMs with `Microsoft.NET.Sdk`.
- References `Platform.Maui.Web` at its own version (`MauiWebImplicitPackageReference=false` to reference it yourself).
- Supplies `index.html` and `main.js` when the web root has none (title from `ApplicationTitle`, `MauiIcon` favicon,
  `MauiSplashScreen` from the first paint). Add your own `index.html` to replace it.
- `Platforms/Browser/wwwroot/` (if present) becomes the browser's web root, so `wwwroot/` can stay BlazorWebView's.
  `MauiWebRoot` names another folder.
- Keeps `Platforms/Browser/` (XAML included) out of the other builds.
- Turns on `AllowUnsafeBlocks` for the browser TFM.

Rules:
- Conditions in the project body must test `$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)'))`, not
  `$(TargetPlatformIdentifier)` (set too late).
- Razor SDK for BlazorWebView on other platforms: `<Project Sdk="Platform.Maui.Web.Sdk;Microsoft.NET.Sdk.Razor">` with
  versions in `global.json`, and remove the components from the browser TFM:

```xml
<ItemGroup Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'browser'">
  <Compile Remove="Features\Blazor\**" />
  <MauiXaml Remove="Features\Blazor\**" />
  <RazorComponent Remove="**\*.razor" />
  <Content Remove="**\*.razor" />
</ItemGroup>
```

A page that stands in for a removed one goes in `Platforms/Browser/` with the same class name.
Sample: `samples/SampleSingle` (Mac Catalyst + browser).

## A web head beside an existing app (app project unchanged)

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
    <EnableDefaultMauiResourceItems>false</EnableDefaultMauiResourceItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="..\MyApp\**\*.cs" Exclude="..\MyApp\Platforms\**;..\MyApp\MauiProgram.cs;..\MyApp\obj\**;..\MyApp\bin\**" Link="%(RecursiveDir)%(Filename)%(Extension)" />
    <MauiXaml Include="..\MyApp\**\*.xaml" Exclude="..\MyApp\Platforms\**;..\MyApp\obj\**;..\MyApp\bin\**" Link="%(RecursiveDir)%(Filename)%(Extension)" />
    <MauiImage Include="..\MyApp\Resources\Images\*" />
    <MauiFont Include="..\MyApp\Resources\Fonts\*" />
    <MauiAsset Include="..\MyApp\Resources\Raw\**" LogicalName="%(RecursiveDir)%(Filename)%(Extension)" />
    <MauiIcon Include="..\MyApp\Resources\AppIcon\appicon.svg" />
    <MauiSplashScreen Include="..\MyApp\Resources\Splash\splash.svg" Color="#512BD4" BaseSize="128,128" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Web" Version="*-*" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
  </ItemGroup>
</Project>
```

Then add the web project's own `wwwroot/index.html`, `wwwroot/main.js`, `Program.cs` and `MauiProgram.cs` with
`UseMauiAppWeb(_ => new App())`.

Alternative: move pages and view models into a `UseMaui` class library that also targets `net11.0-browser`, referenced
by both the app and the web head.

XAML notes: `OnPlatform` matches `Web`, but only in element form
(`<OnPlatform x:TypeArguments="x:String"><On Platform="Web" Value="…" /></OnPlatform>`). `OnIdiom` follows
`DeviceInfo.Idiom` (`Desktop` with a mouse, else `Phone`/`Tablet` by the 600 px short side). Use `OnIdiom<T>`
rather than the `{OnIdiom}` markup extension in trimmed builds.

## Libraries that ship web assets

Everything under a library's `wwwroot/` is a static web asset served at `_content/{PackageId}/`. Use the static web
assets SDK (no Razor needed):

```xml
<Project Sdk="Microsoft.NET.Sdk.StaticWebAssets">
  <PropertyGroup>
    <TargetFrameworks>net11.0-android;net11.0-ios;net11.0-browser</TargetFrameworks>
    <UseMaui>true</UseMaui>
    <SingleProject>true</SingleProject>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
  </PropertyGroup>
  <ItemGroup Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'browser'">
    <PackageReference Include="Platform.Maui.Web" Version="*-*" />
  </ItemGroup>
</Project>
```

`Platform.Maui.Web` generates an internal `MauiWebAssets` class (one constant per `wwwroot/` file, PascalCase path;
`MauiWebGenerateAssetPaths=false` turns it off). Load a module once with `WebAssets.ImportModuleAsync`:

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

- TypeScript: add `Microsoft.TypeScript.MSBuild` and a `tsconfig.json`; set
  `<Content Update="tsconfig.json" CopyToOutputDirectory="Never" CopyToPublishDirectory="Never" />`.
- `wwwroot/{PackageId}.lib.module.js` is a library initializer: export `onRuntimeConfigLoaded(config)` (before
  assemblies download, e.g. to add a stylesheet) and `onRuntimeReady(api)`. Blazor's `beforeStart`/`afterStarted`
  don't run.
- A library's own `MauiImage`/`MauiFont`/`MauiAsset` items are served from the app root, not `_content/`. Two files at
  the same path stop the build with a static web assets conflict.

Sample: `samples/SampleLibrary`.

## WebAuthenticator (every browser backend)

```csharp
using Microsoft.Maui.Essentials.Web;

var callback = OperatingSystem.IsBrowser() ? WebAuthenticatorWeb.CallbackUrl : new Uri("myapp://");
var result = await WebAuthenticator.Default.AuthenticateAsync(new Uri(authUrl), callback);
var code = result.Properties["code"];
```

- The callback is `maui-auth-callback.html` on the app's own origin (served by `Platform.Maui.Web.Essentials`);
  register it with the identity provider.
- Default mode opens a popup: **call from a tap/click** or it throws `WebAuthenticatorPopupBlockedException`.
- `WebAuthenticatorWeb.Mode = WebAuthenticatorMode.Redirect` navigates the tab; the app restarts, so read the result at
  startup with `WebAuthenticatorWeb.TryGetRedirectResult(out var result)`.
- `WebAuthenticatorWeb.Timeout` (10 minutes) ends an abandoned sign-in.

## Migrating from before 0.8.0

Change `net11.0` to `net11.0-browser`; remove `[assembly: SupportedOSPlatform("browser")]` and
`<SupportedPlatform Include="browser" />`; a `UseMaui` project that also builds for the web no longer gets the
default `Resources/**` globs (set `EnableDefaultMauiResourceItems=true` to keep them).
