// Library initializer: the WebAssembly runtime (dotnet.js) finds a file named {PackageId}.lib.module.js in every
// library's static web assets and calls its hooks, as Blazor does with a library's JS initializer. Nothing goes in
// index.html. dotnet.js calls onRuntimeConfigLoaded(config) once the boot config is loaded, before .NET downloads its
// assemblies.
export function onRuntimeConfigLoaded(config) {
    // A .NET runtime started in a web worker runs this too, and has no page to prepare.
    if (typeof document === 'undefined')
        return;
    showSplashScreen(config?.runtimeConfig?.runtimeOptions?.configProperties ?? {});
}

// The app's MauiSplashScreen, described in the runtime config by Platform.Maui.Graphics.Web.targets: the image (served as
// maui-splash.{ext}) centred on its Color (DarkColor in dark mode) at its BaseSize, until WebSplashScreen hides it once
// the first frame is drawn. The same element, id and CSS properties as Platform.Maui.Web's, so an app's #maui-splash
// styles carry over; a page that already has a #maui-splash element keeps its own.
function showSplashScreen(options) {
    const image = options['Platform.Maui.Graphics.SplashScreen.Image'];
    if (!image)
        return;
    addSplashStyles();
    if (document.getElementById('maui-splash'))
        return;

    const splash = document.createElement('div');
    splash.id = 'maui-splash';
    splash.setAttribute('aria-hidden', 'true');
    const color = cssColor(options['Platform.Maui.Graphics.SplashScreen.Color']);
    if (color)
        splash.style.setProperty('--maui-splash-color', color);
    const darkColor = cssColor(options['Platform.Maui.Graphics.SplashScreen.DarkColor']);
    if (darkColor)
        splash.style.setProperty('--maui-splash-dark-color', darkColor);

    const img = document.createElement('img');
    img.src = new URL(image, document.baseURI).href;
    img.alt = '';
    const [width, height] = String(options['Platform.Maui.Graphics.SplashScreen.BaseSize'] ?? '').split(',').map(v => parseFloat(v));
    if (width > 0) {
        img.style.width = `${width}px`;
        img.style.height = `${height > 0 ? height : width}px`;
    }
    splash.appendChild(img);
    document.body.appendChild(splash);
}

// Zero-specificity rules (:where), so an app restyles the splash with any #maui-splash rule of its own.
function addSplashStyles() {
    if (document.getElementById('maui-splash-styles'))
        return;
    const style = document.createElement('style');
    style.id = 'maui-splash-styles';
    style.textContent = `
:where(#maui-splash) { position: fixed; inset: 0; z-index: 2147483647; display: grid; place-items: center;
  background: var(--maui-splash-color, #fff); transition: opacity 0.25s ease-out; }
:where(#maui-splash) img { max-width: 60vmin; max-height: 60vmin; object-fit: contain; }
:where(#maui-splash.maui-splash-hidden) { opacity: 0; pointer-events: none; }
@media (prefers-color-scheme: dark) { :where(#maui-splash) { background: var(--maui-splash-dark-color, var(--maui-splash-color, #fff)); } }
@media (prefers-reduced-motion: reduce) { :where(#maui-splash) { transition: none; } }`;
    document.head.appendChild(style);
}

// MAUI colors: CSS names, #RGB, #RRGGBB, and #AARRGGBB (alpha first, where CSS puts it last).
function cssColor(value) {
    if (!value)
        return null;
    const argb = /^#([0-9a-f]{2})([0-9a-f]{6})$/i.exec(value);
    return argb ? `#${argb[2]}${argb[1]}` : value;
}
