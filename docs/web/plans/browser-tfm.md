# Plan: `net11.0-browser` target framework for MAUI Web apps

**Goal:** MAUI Web apps and libraries target `net11.0-browser` instead of plain `net11.0`. An existing MAUI single project can then add the web the way it adds any other platform: `<TargetFrameworks>net11.0-android;net11.0-ios;net11.0-browser</TargetFrameworks>`, with a `Platforms/Browser` folder.

> **Status (2026-12-02): implemented** on the `browser-tfm` branch for 0.8.0. Items 1–10 are done, with these
> differences from the plan below:
> - The unit tests target `net11.0-browser` on `Microsoft.NET.Sdk` and run on the host (item 2's first option).
> - `Platforms/Browser` is registered by `Platform.Maui.Web.targets`, not the SDK, so libraries get it too.
> - MAUI projects (`UseMaui`) don't get the default `Resources/**` globs.
> - The templates are `maui-browser` and `mauiweb`, in `Platform.Maui.Web.Templates`.
> - The splash screen (`MauiSplashScreen`) was added; see `docs/web/readme.md`.

**Verdict: recommended, and it works today.** `browser` is a platform identifier the .NET SDK supports (`net11.0-browser` resolves to `net11.0-browser1.0`), not something we invent. Avalonia's browser head uses it the same way. The spikes below were run on SDK 11.0.100 with MAUI 11.0.10.

## Spike results (2026-12-02)

| Check | Result |
|---|---|
| Every web library and SampleWeb on `net11.0-browser` (only `BaseTargetFramework` changed) | Builds, 0 errors. `_content/*` assets still flow to the app. |
| Release pack of `Platform.Maui.Web` | `lib/net11.0-browser1.0/Platform.Maui.Web.dll` plus `staticwebassets/` plus our `build/` targets. Same layout as today apart from the lib folder name. |
| SDK constants | `BROWSER`, `BROWSER1_0`, `BROWSER1_0_OR_GREATER` come from the TFM. |
| `UseMaui` + `net11.0-maccatalyst;net11.0-browser` in one project | Both TFMs build. MAUI's workload targets don't reject `browser`. |
| `dotnet run -f net11.0-browser` | Starts WasmAppHost. Headless Edge renders the MAUI page. |

What the single project needed (the spike project is kept at `scratchpad/spike-keep`, outside the repo):

```xml
<Project>
  <PropertyGroup><_IsBrowser>$(TargetFramework.EndsWith('-browser'))</_IsBrowser></PropertyGroup>
  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk"             Condition="'$(_IsBrowser)' != 'true'" />
  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk.WebAssembly" Condition="'$(_IsBrowser)' == 'true'" />
  <PropertyGroup>
    <TargetFrameworks>net11.0-maccatalyst;net11.0-browser</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <UseMaui>true</UseMaui>
    <SingleProject>true</SingleProject>
  </PropertyGroup>
  <ItemGroup Condition="'$(TargetPlatformIdentifier)' == 'browser'">
    <ProjectReference Include="..\..\src\Platform.Maui.Web\Platform.Maui.Web.csproj" />
    <!-- MAUI 11's extension point for third-party backends; without it Platforms/Browser is removed -->
    <MauiPlatformSpecificFolder Include="Platforms\Browser\" TargetPlatformIdentifiers="browser" />
  </ItemGroup>
  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk"             Condition="'$(_IsBrowser)' != 'true'" />
  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk.WebAssembly" Condition="'$(_IsBrowser)' == 'true'" />
  <Import Project="..\..\src\Platform.Maui.Web\buildTransitive\Platform.Maui.Web.targets" Condition="'$(_IsBrowser)' == 'true'" />
</Project>
```

Findings:

- **The SDK swap is the one thing a NuGet package can't do.** A package's props are imported from inside `Sdk.props`, which is too late to choose the SDK. So the conditional imports belong in an **MSBuild SDK** (`Platform.Maui.Web.Sdk`) that apps use as `<Project Sdk="Platform.Maui.Web.Sdk/x.y.z">`, the same approach as `Uno.Sdk`.
- **`Platforms/Browser` must be registered through `MauiPlatformSpecificFolder`.** MAUI's `_MauiRemovePlatformCompileItems` strips every `Platforms/**` folder it doesn't know. Our targets add the item, so apps don't have to.
- **The browser TFM alone doesn't make a WebAssembly app.** Without the WebAssembly SDK, the browser inner build produced plain managed DLLs with no RID and no `_framework/`.

## What it buys

- **Single project.** One MAUI app builds for phones, desktop and the web. Today the web needs its own project.
- **NuGet asset selection.** Packages ship `lib/net11.0-browser/` next to `lib/net11.0-ios/`. `Platform.Maui.Web.Essentials`, `.Maps`, `.SkiaSharp` and the Shiny `*.Web` backends can become the browser asset of multi-targeted packages, the way MAUI library authors already work.
- **Analyzers.** The platform analyzer gets `browser` from the TFM. Our manual `SupportedOSPlatform("browser")` attribute and the `<SupportedPlatform Include="browser" />` items can go.
- **Constants.** `#if BROWSER` comes from the SDK, so we stop defining it ourselves.

## Work items

1. **Libraries to `net11.0-browser`.** Add `WebTargetFramework` (`$(BaseTargetFramework)-browser`) to `Directory.Build.props`, and point the six web libraries at it. Remove `<SupportedPlatform Include="browser" />`. *(Spiked: works.)*
2. **The unit tests.** `tests/Platform.Maui.Web.Tests` runs on the host and references `Platform.Maui.Web`. A plain `net11.0` project can't reference a browser-only library. First try: retarget the test project to `net11.0-browser` on `Microsoft.NET.Sdk`. The spike showed that this gives a normal managed build with no browser-wasm RID, so the test host may well run it. If `dotnet test` refuses, fall back to multi-targeting `Platform.Maui.Web` (and SkiaSharp) as `net11.0;net11.0-browser`, with `net11.0` kept internal for tests.
3. **Consumers on plain `net11.0`. Decided: clean break in 0.8.0.** There's no transition release, so packages from 0.8.0 on ship only `net11.0-browser`. Bump `NextVersion` to `0.8.0` in `Directory.Build.props` with this change, and put the one-line migration in the release notes.
4. **SampleWeb to `net11.0-browser`.** In `Platform.Maui.Web.targets`, key off `'$(TargetPlatformIdentifier)' == 'browser'` instead of `RuntimeIdentifier`. Stop adding `BROWSER` (keep `WEB` for back-compat), and drop the manual `SupportedOSPlatform` attribute. *(Spiked: builds.)*
5. **`Platform.Maui.Web.Sdk` (MSBuild SDK package)** for single projects:
   - Conditionally import `Microsoft.NET.Sdk` or `Microsoft.NET.Sdk.WebAssembly` per inner build, as in the spike.
   - Import `Platform.Maui.Web.targets` for the browser TFM.
   - Add `MauiPlatformSpecificFolder Include="Platforms\Browser\"`.
   - Supply default `index.html` and `main.js` when the app has no `wwwroot/`, so a single project needs no web boilerplate.
   - Optionally add `Platform.Maui.Web` as an implicit `PackageReference` for the browser TFM, versioned with the SDK.
   - The stand-alone web app (SampleWeb shape) keeps working on plain `Microsoft.NET.Sdk.WebAssembly` with a `PackageReference`, so the SDK is opt-in.
6. **MAUI resources in the browser inner build.** The spike had no `MauiImage`, `MauiFont` or `MauiIcon` items. With `UseMaui=true`, Resizetizer will see them in the browser build too. Verify that Resizetizer skips unknown platforms or that we can turn it off for `browser` (`EnableMauiImageProcessing`-style switches), so that our own targets handle them as they do today. Also verify XAML inflation and `MauiProgram` with the MAUI source generators in a `UseMaui` browser build.
7. **Single-project sample.** Add `samples/SampleSingle`: `net11.0-maccatalyst;net11.0-browser` (plus Android/iOS where CI has the workloads), using `Platform.Maui.Web.Sdk`.
8. **Template.** `dotnet new` template for a single project with the browser TFM, plus a stand-alone web-only variant.
9. **CI.** `build.slnf` keeps building. Add a job that builds SampleSingle for `net11.0-browser` and one native TFM.
10. **Docs.** Add a migration section to `docs/web/readme.md` (change the TFM, delete the `SupportedOSPlatform` workaround, `BROWSER` now comes from the SDK) and a single-project guide.

## Risks and open questions

- **MSBuild SDK versioning.** `Sdk="Platform.Maui.Web.Sdk/x.y.z"`, or a `global.json` `msbuild-sdks` entry. Its version must stay in sync with the `Platform.Maui.Web` package (have the SDK supply the package version).
- **IDE experience.** Check how VS, Rider and VS Code (C# Dev Kit) handle conditional SDK imports: design-time builds, the TFM dropdown, and F5 on the browser TFM.
- **`TargetPlatformVersion` is `1.0`.** We don't need versioned browser APIs now. If we ever do, we'll have to choose between our own versioning and the SDK's.

## Order

1. Items 1–4 are mechanical and already proven. Ship them together.
2. Item 5 (the SDK) together with items 6–7.
3. Items 8–10.

## Done when

- SampleWeb and all web packages build on `net11.0-browser` with no manual `SupportedOSPlatform` attribute, and the unit tests still run.
- SampleSingle builds and runs for `net11.0-browser` and at least one native TFM through `Platform.Maui.Web.Sdk`.
