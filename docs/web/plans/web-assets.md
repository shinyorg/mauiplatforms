# Plan: library web assets (JS, TypeScript, CSS, images) flowing into the app's wwwroot

**Goal:** Any library, including a multi-targeted MAUI library (`net11.0-android;net11.0-ios;net11.0-browser`), can ship JavaScript, TypeScript, CSS, images and fonts. The app deploys them with no setup beyond a package reference. This is the same experience Blazor Razor Class Libraries give.

> **Status (2026-12-02): implemented** on the `browser-tfm` branch, more simply than proposed below:
> - **No `Platform.Maui.Web.Assets` package.** Libraries use `Microsoft.NET.Sdk.StaticWebAssets`, the standalone SDK
>   under the Razor SDK, which Blazor libraries are built on. The MAUI additions live in `Platform.Maui.Web.targets`,
>   which every web library already gets from `Platform.Maui.Web`. That settles spike S1.
> - **Initializers:** the plain WebAssembly runtime does call `{PackageId}.lib.module.js`, with its `onRuntimeConfigLoaded`
>   and `onRuntimeReady` hooks (verified). `Platform.Maui.Web` uses one for its stylesheet and the splash screen. CSS
>   auto-loading is left to initializers, as in Blazor.
> - **TypeScript:** `Microsoft.TypeScript.MSBuild`, which the static web assets SDK already integrates. `MauiWebAssets`
>   lists each `.ts` under its `.js` name.
> - **Library MAUI resources:** served from the app root. Name clashes stop the build with the SDK's conflict error;
>   the app doesn't win.
> - `samples/SampleLibrary` shows all of it. User docs: "Shipping web assets from a library" in `docs/web/readme.md`.

## How Blazor actually does it

Blazor picks up every file under `wwwroot/` automatically, but **as loose content, not embedded resources**. SDK 11.0.100's `Sdk.StaticWebAssets.StaticAssets.ProjectSystem.props` does this:

```xml
<Content Include="wwwroot\**" ... />
<EmbeddedResource Remove="wwwroot\**" />
```

**Decided:** we follow the same convention. Everything under a library's `wwwroot/` ships with no per-file setup, and nothing is embedded. A Razor Class Library uses **static web assets**:

- The files in the library's `wwwroot/` are packed as loose files in the nupkg under `staticwebassets/`. A generated `build/*.targets` file describes them.
- The app's static web assets pipeline merges every referenced library's assets, project or package, transitively. It serves them at `_content/{PackageId}/...`.
- The pipeline then compresses (gzip/brotli), fingerprints, writes the dev-server manifest for `dotnet run`, and copies everything to `wwwroot` on publish.
- **JS initializers:** a library's `{PackageId}.lib.module.js` is found automatically, and its exported hooks run at startup with no `<script>` tag.

We already use exactly this mechanism. All six web libraries use `Microsoft.NET.Sdk.Razor` just to get it, so the delivery side works. What's missing is the authoring experience.

## Pain points today

1. **Razor SDK in non-Razor libraries.** Each csproj carries a comment explaining why.
2. **`_MauiWebKeepDevManifestsOutOfReferencers` is copied into all six csprojs.**
3. **The SDK's generated package targets clash with ours.** `Platform.Maui.Web` turns that generation off and re-imports the static web assets itself.
4. **Hand-written path boilerplate in each library.** Every library has a `ContentPath = "_content/X/"` constant plus `JSHost.ImportAsync(..., new Uri(new Uri(BaseUri), ContentPath + "x.js"))`. That's six copies, and nothing checks that the `PackageId` still matches.
5. **No TypeScript.** Library JS is hand-written.
6. **CSS loads only if the library's JS injects a `<link>` itself**, as `maui-web.js` does.
7. **Doesn't fit multi-targeted MAUI libraries.** Assets should only flow for the `browser` TFM, and a MAUI library shouldn't have to become a Razor SDK project.
8. **Library `MauiImage`, `MauiFont` and `MauiAsset` items don't reach the web app.** `Platform.Maui.Web.targets` only handles the app's own items, while native MAUI does flow library resources.

## Proposal: `Platform.Maui.Web.Assets`

A build-only package (`buildTransitive/`, no DLL). Library authors add one `PackageReference`. It builds **on top of** static web assets rather than replacing them, so compression, fingerprinting, the dev server, publish and transitive package flow keep coming from the SDK.

### Features

1. **Static web assets without the Razor SDK.** When `TargetPlatformIdentifier == browser`, turn on the `Microsoft.NET.Sdk.StaticWebAssets` pipeline in a plain `Microsoft.NET.Sdk` library (a stand-alone SDK in 11.0.100, next to Razor). Default item: `wwwroot/**`. Other TFMs of a multi-targeted library are untouched.
   - **Spike S1:** can a `PackageReference` switch the pipeline on? The SDK's `Sdk.props` defaults may be needed before the project body.
   - Fallback: library authors add `<Sdk Name="Microsoft.NET.Sdk.StaticWebAssets" />`. Or, if the TFM plan goes ahead, this lives in `Platform.Maui.Web.Sdk` (see `browser-tfm.md`).
2. **One home for the workarounds.** Move the dev-manifest exclusion and the package-targets handling into the package, then delete the six copies.
3. **TypeScript.**
   - `*.ts` under `wwwroot/` (or `Scripts/`) compiles to `.js` at library build time. Only `.js`, plus `.map` in Debug, goes into the package and the static web assets. Consumers never need Node.
   - The compiler is `Microsoft.TypeScript.MSBuild`, the route Microsoft documents for RCLs. esbuild is optional for bundling and minification.
   - Opt-in (`MauiWebTypeScript=true`) and incremental.
   - We also ship a `maui-web.d.ts` that types `import.meta`, the `[JSImport]`/`[JSExport]` module shape and our runtime helpers.
4. **Generated asset paths.** A small MSBuild-generated (or source-generated) internal class per library:
   ```csharp
   internal static partial class WebAssets
   {
       public const string ContentPath = "_content/Platform.Maui.Web.Maps/";
       public const string MauiWebMapsJs = ContentPath + "maui-web-maps.js";
   }
   ```
   Pair it with a helper in `Platform.Maui.Web`, `WebAssets.ImportModuleAsync(moduleName, path)`. The helper resolves against `WebMauiApplication.BaseUri` and caches the `Task`, so concurrent callers share one import. This removes boilerplate 4, and a wrong path becomes a compile error.
5. **Auto-loaded CSS and initializers (the Blazor JS initializer equivalent).**
   - A library's `{PackageId}.lib.module.js` can export `onRuntimeConfigLoaded`/`onRuntimeReady`. The plain `dotnet.js` host (WebAssembly SDK, not Blazor) runs these "library initializers" from the boot config. **Verify** that our `Microsoft.NET.Sdk.WebAssembly` apps pick them up from referenced libraries.
   - CSS gets `MauiWebAutoLoad="true"` metadata (default for `wwwroot/*.css`), and the package generates or extends an initializer that adds the `<link>` tags. The self-injection code in `maui-web.js` goes away.
6. **Library MAUI resources.** `MauiImage`, `MauiFont` and `MauiAsset` declared in a library flow to the app root, the same as the app's own items do today (SVG metadata, `Link` names). Packaged libraries carry them as static web assets with `BasePath="/"` rather than `_content/`, so `ImageSource.FromFile("x.png")` resolves the same way it does on native.
   - **Open question:** name collisions between the app and its libraries. Native MAUI lets the app win, and we should do the same.
7. **Migrate our six libraries.**
   - Move them from `Microsoft.NET.Sdk.Razor` to `Microsoft.NET.Sdk` plus `Platform.Maui.Web.Assets`.
   - Replace `ContentPath`/`ImportAsync` with generated `WebAssets`.
   - Convert `maui-web.js` and friends to TypeScript as a separate, optional step.

## Rejected: embedding assets as resources in the DLL

The alternative is to embed the files as `EmbeddedResource` and have a build task in the app extract them from every referenced assembly into `wwwroot`. It works for any library regardless of SDK, but:

- **Double download.** Every asset ships inside the DLL, and the browser downloads that DLL, and it's also served as a loose file. ILLink doesn't strip resources unless we add a rewrite step.
- **It reimplements what static web assets already do:** compression, fingerprinting and cache busting, the dev server manifest, publish, and incremental builds.
- **It's invisible to tooling** (browser dev tools source maps, CDN and endpoint metadata), and it isn't how Blazor works, so library authors don't recognize it.

**Decided:** no embedded-resource support, and no adapter for third-party assemblies.

## Order

1. Spike S1, plus checking that library initializers run in a `Microsoft.NET.Sdk.WebAssembly` app.
2. Package skeleton with items 1–2. Migrate one library (Maps: it has JS, CSS and a `lib/` folder) and prove project-reference, package-reference and `dotnet run`/publish flows.
3. Items 4–5 (generated paths, auto-loaded CSS and initializers), then migrate the rest.
4. Item 3 (TypeScript), then item 6 (library MAUI resources).
5. Docs in `docs/web/readme.md`: "Shipping web assets from a library".

**Dependency on `browser-tfm.md`:** this plan works on today's `net11.0` libraries, but the browser-only flow in item 1 is cleanest once libraries target `net11.0-browser`. Do the TFM items 1–4 first.

## Done when

- None of our web libraries uses the Razor SDK, and none carries a copied workaround target.
- A multi-targeted MAUI library with `wwwroot/foo.ts` and `wwwroot/foo.css` produces a package. An app referencing that package deploys `_content/{PackageId}/foo.js` with the CSS loaded automatically, and the Android build of the same library carries no web assets.
