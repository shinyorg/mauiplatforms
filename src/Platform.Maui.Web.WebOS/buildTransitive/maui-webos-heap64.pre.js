// Linked into .NET's runtime (dotnet.native.js) for webOS 6 (Chromium 79): see Platform.Maui.Web.WebOS.targets.
// The runtime is linked without WebAssembly BigInt integration (Chromium 85), and Emscripten then makes no 64-bit heap
// views, while .NET's runtime JavaScript reads and writes Module.HEAP64. Chromium 79 has BigInt64Array, so these give
// the views, made again when the memory grows (which replaces its buffer).
(function () {
    var heap64, heapU64;
    Object.defineProperty(Module, 'HEAP64', {
        configurable: true,
        get: function () {
            var buffer = wasmMemory.buffer;
            if (!heap64 || heap64.buffer !== buffer) heap64 = new BigInt64Array(buffer);
            return heap64;
        }
    });
    Object.defineProperty(Module, 'HEAPU64', {
        configurable: true,
        get: function () {
            var buffer = wasmMemory.buffer;
            if (!heapU64 || heapU64.buffer !== buffer) heapU64 = new BigUint64Array(buffer);
            return heapU64;
        }
    });
})();
