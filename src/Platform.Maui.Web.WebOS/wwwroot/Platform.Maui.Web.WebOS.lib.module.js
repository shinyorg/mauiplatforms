// Library initializer (see Platform.Maui.Web.lib.module.js): dotnet.js calls it for every app that references
// Platform.Maui.Web.WebOS, so the remote works from the first frame with nothing in index.html or MauiProgram.
import { install } from './maui-web-webos.js';

// Tiny modules that use a WebAssembly SIMD instruction and an exception handling one (as wasm-feature-detect does).
const simdProbe = new Uint8Array([0, 97, 115, 109, 1, 0, 0, 0, 1, 5, 1, 96, 0, 1, 123, 3, 2, 1, 0, 10, 10, 1, 8, 0, 65, 0, 253, 15, 253, 98, 11]);
const exceptionsProbe = new Uint8Array([0, 97, 115, 109, 1, 0, 0, 0, 1, 4, 1, 96, 0, 0, 3, 2, 1, 0, 10, 8, 1, 6, 0, 6, 64, 25, 11, 11]);

// Whether the engine compiles a module over 4KB synchronously on the main thread (Chromium 79 doesn't): a module with
// just a 5000 byte custom section.
function compilesLargeModules() {
    // Header, section id 0, its size (5002 as LEB128), the name "x" (length 1), then 5000 zero bytes.
    const bytes = new Uint8Array(8 + 1 + 2 + 2 + 5000);
    bytes.set([0, 97, 115, 109, 1, 0, 0, 0, 0, 0x8a, 0x27, 1, 120]);
    try {
        new WebAssembly.Module(bytes);
        return true;
    } catch (e) {
        return !(e instanceof RangeError);
    }
}

// The splash screen's loading bar (the webOS package puts it in index.html): it steps, rather than animating, because
// on a TV any animation running while .NET starts slows the start down.
function splashProgress(fraction) {
    const bar = typeof document === 'undefined' ? null : document.querySelector('.maui-webos-splash-progress > i');
    if (bar) bar.style.transform = `scaleX(${fraction})`;
}

export function onRuntimeConfigLoaded(config) {
    // A .NET runtime started in a web worker runs this too, and has no page.
    if (typeof document === 'undefined')
        return;
    install();
    splashProgress(0.25);

    // webOS 22 and 23's web engines have no WebAssembly SIMD or exception handling (the webOS package's runtime is
    // built without them): keep the interpreter's JIT from generating code that uses them, which would fail to compile.
    const options = [];
    if (!WebAssembly.validate(simdProbe)) options.push('--no-jiterpreter-simd-enabled');
    if (!WebAssembly.validate(exceptionsProbe)) options.push('--no-jiterpreter-wasm-eh-enabled');
    // webOS 6's engine compiles a module over 4KB only asynchronously, and the interpreter's JIT compiles its traces
    // synchronously: keep them under that.
    if (!compilesLargeModules()) options.push('--jiterpreter-max-module-size=4000');
    if (options.length > 0 && config)
        config.runtimeOptions = (config.runtimeOptions || []).concat(options);
}

// The runtime is loaded and compiled (most of a TV's start): what's left is starting the app.
export function onRuntimeReady() {
    splashProgress(0.7);
}
