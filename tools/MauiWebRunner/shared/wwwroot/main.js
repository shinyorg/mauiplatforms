// The runner page, shared by the renderers (dom/ is Runner.Web, skia/ is Runner.Skia, graphics/ is Runner.Graphics, impeller/ is Runner.Impeller). It starts .NET, then runs the
// app the start page left for it (?pending=<key>), one from a URL (?apk=<url>), or one dropped on the page.
import { dotnet } from './_framework/dotnet.js';

const logEl = document.getElementById('log');
const hint = document.getElementById('hint');
const title = document.getElementById('title');
const another = document.getElementById('another');

// In the side-by-side view each renderer is an iframe; the parent page has the "Try another app" button.
const embedded = window.self !== window.top;
document.body.classList.toggle('embedded', embedded);

function log(message, isError = false) {
    const line = document.createElement('div');
    line.textContent = message;
    if (isError) line.className = 'error';
    logEl.append(line);
    logEl.scrollTop = logEl.scrollHeight;
}

// The start page hands the file over in the Cache API (shared by the whole origin), keyed by renderer.
const pendingUrl = key => `${location.origin}/__mauiwebrunner-pending/${encodeURIComponent(key)}`;

async function takePending(key) {
    const cache = await caches.open('apk-pending');
    const response = await cache.match(pendingUrl(key));
    if (!response) return null;
    await cache.delete(pendingUrl(key));
    const name = decodeURIComponent(response.headers.get('X-File-Name') ?? 'app.apk');
    return new File([await response.blob()], name);
}

async function runAfterReload(file) {
    const cache = await caches.open('apk-pending');
    await cache.put(pendingUrl('self'), new Response(file, { headers: { 'X-File-Name': encodeURIComponent(file.name) } }));
    location.replace(`${location.pathname}?pending=self`);
}

// The service worker serves the app's assets and images (fonts, dotnet_bot.png...) at the URLs the MAUI backend asks
// for, from a cache of this renderer's own (its scope): the two renderers can run side by side.
let assetCacheName;
async function startServiceWorker() {
    if (!('serviceWorker' in navigator)) throw new Error('This browser has no service workers');
    const registration = await navigator.serviceWorker.register('./sw.js', { scope: './' });
    await navigator.serviceWorker.ready;
    if (!navigator.serviceWorker.controller) {
        await new Promise(resolve => navigator.serviceWorker.addEventListener('controllerchange', resolve, { once: true }));
    }
    assetCacheName = `apk-assets:${registration.scope}`;
    await caches.delete(assetCacheName);
}

const MIME = {
    ttf: 'font/ttf', otf: 'font/otf', woff: 'font/woff', woff2: 'font/woff2',
    png: 'image/png', jpg: 'image/jpeg', jpeg: 'image/jpeg', gif: 'image/gif', webp: 'image/webp', svg: 'image/svg+xml',
    json: 'application/json', txt: 'text/plain', html: 'text/html', css: 'text/css', js: 'text/javascript',
};

let assetCache; // opened after startServiceWorker() clears the previous run's (a deleted cache's handle stores nothing)

const runner = {
    async putAsset(path, bytes) {
        const ext = path.split('.').pop().toLowerCase();
        const url = new URL(path, document.baseURI).href;
        const cache = await (assetCache ??= caches.open(assetCacheName));
        await cache.put(url, new Response(bytes.slice(), {
            headers: { 'Content-Type': MIME[ext] ?? 'application/octet-stream', 'Content-Length': String(bytes.length) },
        }));
    },
    log: message => log(message, message.startsWith('Failed')),
    showApp: () => document.body.classList.add('running'),
};

another.addEventListener('click', () => { location.href = '../'; });

try {
    await startServiceWorker();
    const { setModuleImports, getAssemblyExports, getConfig, runMain } = await dotnet.create();
    setModuleImports('runner', runner);
    const renderer = {
        'Runner.Skia': 'Skia (Platform.Maui.Skia.Web)',
        'Runner.Graphics': 'Graphics (Platform.Maui.Graphics.Web)',
        'Runner.Impeller': 'Impeller (Platform.Maui.Impeller.Web)',
    }[getConfig().mainAssemblyName] ?? 'HTML (Platform.Maui.Web)';
    title.textContent = `MAUI Web Runner: ${renderer}`;
    await runMain();
    const exports = await getAssemblyExports(getConfig().mainAssemblyName);

    let attempted = false;
    async function run(file) {
        if (!file) return;
        if (attempted) return runAfterReload(file);
        attempted = true;
        hint.textContent = `Running ${file.name} (${(file.size / 1048576).toFixed(1)} MB)…`;
        log(`${file.name}: ${file.size.toLocaleString()} bytes`);
        const result = await exports.MauiApkRunner.Program.RunApk(new Uint8Array(await file.arrayBuffer()));
        if (result !== 'ok') {
            document.body.classList.remove('running');
            hint.textContent = 'The app did not start: see the log.';
            log(result, true);
        }
    }

    // A file dropped here runs on this renderer (only file drags: the running app may use drag and drop of its own).
    const isFileDrag = e => e.dataTransfer?.types.includes('Files');
    for (const type of ['dragenter', 'dragover']) {
        document.addEventListener(type, e => { if (isFileDrag(e)) { e.preventDefault(); document.body.classList.add('over'); } });
    }
    document.addEventListener('dragleave', e => { if (!e.relatedTarget) document.body.classList.remove('over'); });
    document.addEventListener('drop', e => {
        if (!isFileDrag(e)) return;
        e.preventDefault();
        document.body.classList.remove('over');
        run(e.dataTransfer.files[0]);
    });

    const query = new URLSearchParams(location.search);
    const pendingKey = query.get('pending');
    const pending = pendingKey ? await takePending(pendingKey) : null;
    if (pendingKey) history.replaceState(null, '', location.pathname);
    const apkUrl = query.get('apk');

    if (pending) {
        await run(pending);
    } else if (apkUrl) {
        const response = await fetch(apkUrl);
        if (!response.ok) throw new Error(`${apkUrl}: HTTP ${response.status}`);
        await run(new File([await response.blob()], apkUrl.split('/').pop()));
    } else {
        hint.textContent = pendingKey
            ? 'The app picked on the start page is gone (the page was reloaded?): pick it again there, or drop an .apk or .ipa here.'
            : 'Drop an .apk or .ipa here, or pick one on the start page.';
    }
} catch (e) {
    log(`Failed: ${e?.stack ?? e}`, true);
    hint.textContent = 'The runner did not start: see the log.';
}
