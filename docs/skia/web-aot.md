# AOT on the web (Platform.Maui.Skia, net11.0-browser)

Skia web apps can be published with `RunAOTCompilation=true`. .NET 11's Mono AOT compiler aborts on SkiaSharp 4.157+'s
`SkiaSharp.dll`, so the backend's build targets leave that one assembly to the interpreter and AOT-compile everything
else (mixed mode). An app doesn't need to do anything besides set `RunAOTCompilation`.

## What you get

`Platform.Maui.Skia`'s `buildTransitive/Platform.Maui.Skia.Web.targets` (its browser build) adds

```xml
<_AOT_InternalForceInterpretAssemblies Include="SkiaSharp.dll" />
```

to every WebAssembly app that references it. The WebAssembly SDK's `_WasmAotCompileApp` target (WasmApp.Common.targets)
marks each `_AotInputAssemblies` item whose file name is in that list with `AOT_InternalForceToInterpret=true`; the
`MonoAOTCompiler` task skips those and the SDK bundles them as IL next to the AOT-compiled ones. At run time the Mono
runtime finds no AOT module for SkiaSharp and interprets it, while every other assembly runs compiled code.

It is a plain item rather than a target on purpose: the SDK runs AOT in a nested `WasmNestedPublishApp` build that
clears `_IsPublishing` (and sets `WasmBuildingForNestedPublish=true`), so anything conditioned on `_IsPublishing` never
reaches it. A static item exists in every evaluation, including the nested one, and does nothing without AOT.

Set `MauiSkiaWebAotInterpretSkiaSharp=false` to AOT-compile SkiaSharp too, once the compiler is fixed.

The publish log shows it working:

```
AOT'ing 129 assemblies
Skipping obj/Release/net11.0-browser/linked/SkiaSharp.dll because it has %(AOT_InternalForceToInterpret)=true
```

(the second line is a low-importance message: `-v:d`, or a binlog). With `MONO_LOG_LEVEL=debug MONO_LOG_MASK=aot` in the
browser, the runtime reports `AOT: image 'SkiaSharp.dll.so' not found` for SkiaSharp and `Found statically linked AOT
module` for the rest; loading the gallery and opening a page logged about 6,100 AOT methods found and 190 that fell back to the interpreter.

SkiaSharp is a thin layer over native Skia (P/Invokes, handle bookkeeping), so interpreting it costs little: the drawing
is native either way.

### Numbers (samples/SampleSkia/SampleSkia, net11.0-browser, Release, Apple M-series, Chrome for Testing 1248, localhost)

| | Interpreted | AOT (SkiaSharp interpreted) |
|---|---|---|
| `_framework`, Brotli (what a CDN serves) | 11.4 MB | 23.3 MB |
| `_framework`, uncompressed | 43.6 MB | 133.6 MB |
| `dotnet.native.wasm`, Brotli / uncompressed | 2.8 / 10.1 MB | 16.8 / 100.1 MB |
| Managed assemblies (.wasm webcil), Brotli | 7.8 MB | 5.7 MB (IL stripped from AOT-compiled methods) |
| First frame (`[maui-skia] Drawing with WebGpu.`) | 0.20–0.23 s | 0.41–0.44 s |
| Menu in the ARIA mirror (first layout + 250 ms semantics delay) | 1.20–1.25 s | 1.27–1.35 s |
| Main-thread script time, opening 4 gallery pages | 460–530 ms | 360 ms |
| Main-thread script time, 40 wheel scrolls of Layouts | 565–597 ms | 556–572 ms |
| Main-thread script time, 40 wheel scrolls of Collection View | 1.68 s | 1.76–1.79 s |

A clean AOT publish of the sample takes about 4 minutes (252 s, 129 assemblies).

Startup is a little slower with AOT on localhost (the browser compiles a 100 MB module instead of 10 MB) and the
download doubles; managed-heavy work (page construction, layout) uses 20–30% less script time. Scrolling, which is
mostly native Skia drawing and WebGPU work, doesn't change. Whether AOT pays off depends on the app: one that does real
work in C# (parsing, documents, data) gains, a light UI mostly pays the download.

Switching an existing obj folder between AOT and interpreted (`-p:RunAOTCompilation=false` after an AOT publish) can
reuse IL-stripped assemblies from the AOT run, and the interpreted app then dies at startup with `MONO interpreter: NIY
encountered in method System.OutOfMemoryException:.ctor`. Delete `obj/Release` when switching.

## Root cause

```
mono-aot-cross: * Assertion at src/mono/mono/sgen/sgen-alloc.c:409, condition `*p == NULL' not met
```

`sgen-alloc.c:409` is the fast-path allocation check that the nursery memory it hands out is still zeroed; something
wrote past the end of a managed object earlier. It happens while the compiler sets up the image, after `AOTID` and
before any method is compiled (`--verbose` and `--aot=...,verbose` print no method), with or without
`--wasm-exceptions`, `interp`, `dedup-skip`, `deterministic`, `direct-icalls` or `no-opt`, and with a bigger nursery
(`MONO_GC_PARAMS=nursery-size=256m`). No AOT option avoids it.

Bisecting by SkiaSharp version (each package's `lib/netX/SkiaSharp.dll`, compiled by hand):

| SkiaSharp | mono-aot-cross |
|---|---|
| 3.119.2, 4.150.1, 4.155.0 | compiles |
| 4.157.0, 4.158.0, 4.159.0 | assertion |

Trimming doesn't matter (the untrimmed package DLL fails the same way). The difference between 4.155 and 4.157: about
1,100 of SkiaSharp's P/Invokes gained `[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]`. They are
`[LibraryImport]`s that need no marshalling, so the LibraryImport generator emits a plain `pinvokeimpl` method and copies
the attribute onto it. One such method is enough to crash the compiler; `[UnmanagedCallConv]` without the `CallConvs`
array compiles. HarfBuzzSharp 14.2 (same generator, `[UnmanagedCallersOnly]` callbacks, no `UnmanagedCallConv`) compiles,
but HarfBuzzSharp 15.0.0.100 (the version text shaping uses, paired with SkiaSharp 4.159) hits the same assertion, so the
package leaves `HarfBuzzSharp.dll` to the interpreter as well (fixed after 0.1.0-beta.2, which listed only SkiaSharp.dll).

The likely culprit is the code that reads `UnmanagedCallConvAttribute.CallConvs` (a `Type[]` named argument) on a
P/Invoke while the AOT compiler builds its wrapper (`mono_marshal_set_callconv_from_unmanaged_callconv_attribute` in
marshal.c, which decodes the attribute's arguments), overrunning an allocation. That is a hypothesis from where it
crashes, not a confirmed reading of the runtime source.

Other options considered:

- Stripping `UnmanagedCallConvAttribute` with an ILLink `LinkAttributes` file (`RemoveAttributeInstances`) would let
  SkiaSharp compile, but the trimmer can only remove an attribute type everywhere, including the framework's
  P/Invokes, where `CallConvSuppressGCTransition` changes behaviour. Not done.
- No AOT compiler switch avoids the crash (see above).

## Draft issue for dotnet/runtime (not filed)

**Title:** [mono][wasm] AOT compiler asserts in sgen-alloc.c:409 on a P/Invoke with `[UnmanagedCallConv(CallConvs = ...)]`

**Description**

Publishing a browser-wasm app with `RunAOTCompilation=true` fails when any assembly has a `DllImport` that also carries
`[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]`. This is what the LibraryImport source generator
emits for a blittable `[LibraryImport]` with `[UnmanagedCallConv]`, so it hits any library built that way; SkiaSharp
4.157 and later can't be AOT-compiled for WebAssembly because of it.

**Repro** (.NET SDK 11.0.100, `wasm-tools` workload, macOS arm64)

`App.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <RunAOTCompilation>true</RunAOTCompilation>
  </PropertyGroup>
</Project>
```

`Program.cs`:

```csharp
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

if (args.Length > 99)
    Native.foo(0);
Console.WriteLine("hello");

static class Native
{
    [DllImport("foo")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static extern void foo(nint p);
}
```

`dotnet publish -c Release`

**Actual**

```
AOT'ing 5 assemblies
WasmApp.Common.targets(688,5): error : Precompiling failed for .../obj/Release/net11.0-browser/wasm/for-publish/aot-in/App.dll with exit code 1.
WasmApp.Common.targets(688,5): error : * Assertion at /Users/runner/work/1/s/src/runtime/src/mono/mono/sgen/sgen-alloc.c:409, condition `*p == NULL' not met
WasmApp.Common.targets(688,5): error : AOT of image .../aot-in/App.dll failed.
```

**Expected:** the app compiles (it does without the `UnmanagedCallConv` line, or with a bare `[UnmanagedCallConv]`).

The compiler alone reproduces it (a class library with only the `Native` class above, built for net10.0 or net11.0):

```
MONO_PATH=<dir with Lib.dll>:$PACKS/Microsoft.NETCore.App.Runtime.Mono.browser-wasm/11.0.0/runtimes/browser-wasm/native:$PACKS/Microsoft.NETCore.App.Runtime.Mono.browser-wasm/11.0.0/runtimes/browser-wasm/lib/net11.0 \
  $PACKS/Microsoft.NETCore.App.Runtime.AOT.osx-arm64.Cross.browser-wasm/11.0.0/tools/mono-aot-cross \
  --wasm-exceptions --llvm \
  "--aot=static,llvm-path=$PACKS/Microsoft.NET.Runtime.Emscripten.6.0.2.Sdk.osx-arm64/11.0.0/tools/bin/,llvmonly,asmonly,llvm-outfile=out.bc,temp-path=tmp" \
  Lib.dll
```

It aborts after printing `AOTID ...`, before compiling any method, with and without `--wasm-exceptions`, `interp`,
`no-opt`, `direct-icalls`, `deterministic` or `dedup-skip`. The compiler asserts on SkiaSharp 4.157.0, 4.158.0 and 4.159.0
(`lib/net10.0/SkiaSharp.dll`, ~1,100 such P/Invokes) and compiles 4.155.0 (none).

**Workaround:** keep the affected assembly out of AOT:
`<_AOT_InternalForceInterpretAssemblies Include="SkiaSharp.dll" />` (the interpreter runs it).
