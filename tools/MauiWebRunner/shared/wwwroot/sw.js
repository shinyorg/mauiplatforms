// Serves the files the runner extracted from the APK/IPA (fonts, images, raw assets), which the page puts in this
// scope's own cache under the URLs the MAUI backend requests. Everything else goes to the network.
const ASSET_CACHE = `apk-assets:${self.registration.scope}`;

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('fetch', event => {
    const request = event.request;
    if (request.method !== 'GET' && request.method !== 'HEAD') return;
    if (new URL(request.url).origin !== self.location.origin) return;

    event.respondWith((async () => {
        const cache = await caches.open(ASSET_CACHE);
        const hit = await cache.match(request.url, { ignoreSearch: true });
        return hit ?? fetch(request);
    })());
});
