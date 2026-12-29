# Agent rules for this repo

## Zero reflection (absolute)

Every driver and backend is 100% AOT and trim safe and uses **no reflection**: Web (`Platform.Maui.Web*`), tvOS,
Skia, Impeller, Maui.Graphics, Drawn, Themes, Essentials, Maps and every integration package (the Shiny web, drawn
and tvOS integrations, SkiaSharp, Office). No exceptions, no suppressions, no "only in this one place".

- **Enforced at build time** by [`eng/NoReflection.props`](eng/NoReflection.props): BannedApiAnalyzers
  ([`eng/BannedSymbols.txt`](eng/BannedSymbols.txt)) makes `System.Reflection`, `GetType()`, `Activator`, the
  reflective `System.Type` members and type-activated registrations build errors (RS0030), and the trim/AOT
  analyzer warnings are errors too. Every driver project imports it; a new one must as well. Samples set
  `SkiaNoReflectionSample=true` (generated code in them can't be changed), tools that host arbitrary apps (the MAUI
  Web Runner) are not drivers.
- **Never** add `[UnconditionalSuppressMessage]`, `[DynamicDependency]`, `#pragma warning disable RS0030` or a
  `NoWarn` to get around it. Fix the design instead.
- **Use instead:**
  - MAUI's public backend entry points (`TapGestureRecognizer.SendTapped`, `PointerGestureRecognizer.SendPointer*`,
    `ElementExtensions.ToHandler`, the keyed `Microsoft.Maui.Controls.DisplayAlert` / `DisplayActionSheet` /
    `DisplayPrompt` delegates for dialogs).
  - `[UnsafeAccessor]` / `[UnsafeAccessorType]` for an internal member there is no public way to (binds at compile
    time). On the web's mono runtime, field accessors must use public field types.
  - Factory registrations: `AddHandler<TView>(_ => new THandler())`, `AddSingleton<IFoo>(_ => new Foo())`,
    `UseMauiApp(_ => new App())`; apps pass the factory to `UseMauiAppWeb`, `UseTvOSMauiApp`, `UseMauiAppSkia*` ...
  - Source generators and build-time generated code (a generated module initializer, `runtimeconfig.json` values
    read with `AppContext.GetData`) rather than reading assembly attributes at runtime.
  - Source-generated COM (`[GeneratedComInterface]`, `ComWrappers`) and `[LibraryImport]`.
  - `Utf8JsonWriter` / `JsonDocument` for JSON: System.Text.Json's generated contexts emit reflection metadata.
  - `nameof(...)` and pattern matching (`view switch { ListView => ... }`) instead of type names.

## Code style

- Never use `continue` in loops: filter the sequence first (`Where`), or invert the condition and nest the body.
- Never construct an object inside an `if` condition (`if (new DirectoryInfo(path).LinkTarget is not null)`): assign
  it to a local first, or filter it out beforehand.
