// Library initializer: the WebAssembly runtime finds {PackageId}.lib.module.js in every library and calls its hooks
// (onRuntimeConfigLoaded, onRuntimeReady), as Blazor does with a library's JS initializer.
export function onRuntimeConfigLoaded() {
    const link = document.createElement('link');
    link.rel = 'stylesheet';
    link.href = new URL('./greeting.css', import.meta.url).href;
    link.dataset.sampleLibrary = '';
    document.head.appendChild(link);
}
