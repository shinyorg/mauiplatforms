// Starts a Platform.Maui.Web app in an LG webOS TV's web engine.
//
// A webOS app is loaded from file://, and TV web engines refuse a module script from file:// (it has no MIME type),
// while .NET's runtime (dotnet.js and the modules it imports) and the app's main.js are modules. This classic script
// loads each module itself: it reads the file, points its relative imports at the modules it has loaded already,
// gives it its own URL for import.meta.url, routes its dynamic import() back through here, and imports it from a blob:
// URL, which carries a JavaScript MIME type. Their fetch() doesn't read file:// either, which .NET downloads its
// assemblies and runtime with, so fetch() of the app's own files reads them here too. The webOS package's index.html
// runs this in place of <script type="module"> (Platform.Maui.Web.WebOS.targets). No syntax newer than ES2017.
(function () {
    'use strict';

    // What Platform.Maui.Web and .NET's runtime use that webOS 6's engine (Chromium 79) doesn't have.
    function replaceChildren() {
        while (this.lastChild) this.removeChild(this.lastChild);
        for (var i = 0; i < arguments.length; i++) {
            var node = arguments[i];
            this.appendChild(typeof node === 'string' ? document.createTextNode(node) : node);
        }
    }
    [Element, Document, DocumentFragment].forEach(function (type) {
        if (!type.prototype.replaceChildren) type.prototype.replaceChildren = replaceChildren;
    });
    // .NET's globalization names cultures with Intl.DisplayNames (Chromium 81); without it, a culture is named by its code.
    if (window.Intl && !Intl.DisplayNames) {
        Intl.DisplayNames = function () { };
        Intl.DisplayNames.prototype.of = function (code) { return String(code); };
    }
    if (window.CanvasRenderingContext2D && !CanvasRenderingContext2D.prototype.roundRect) {
        CanvasRenderingContext2D.prototype.roundRect = function (x, y, width, height, radii) {
            var r = Array.isArray(radii) ? (radii[0] || 0) : (radii || 0);
            r = Math.max(0, Math.min(r, Math.abs(width) / 2, Math.abs(height) / 2));
            this.moveTo(x + r, y);
            this.arcTo(x + width, y, x + width, y + height, r);
            this.arcTo(x + width, y + height, x, y + height, r);
            this.arcTo(x, y + height, x, y, r);
            this.arcTo(x, y, x + width, y, r);
            this.closePath();
        };
    }

    var loaded = {};
    var staticImport = /(\bfrom\s*|\bimport\s*)(['"])(\.{1,2}\/[^'"\s]+|\/[^'"\s]+)\2/g;

    function read(url) {
        return new Promise(function (resolve, reject) {
            var request = new XMLHttpRequest();
            request.open('GET', url);
            request.onload = function () {
                // A file:// read reports status 0.
                if (request.status === 0 || request.status === 200) resolve(request.responseText);
                else reject(new Error('Could not load ' + url + ' (' + request.status + ')'));
            };
            request.onerror = function () { reject(new Error('Could not load ' + url)); };
            request.send();
        });
    }

    function moduleUrl(url) {
        if (!loaded[url]) {
            loaded[url] = read(url).then(function (code) {
                var specifiers = [];
                code.replace(staticImport, function (match, keyword, quote, specifier) {
                    if (specifiers.indexOf(specifier) < 0) specifiers.push(specifier);
                    return match;
                });
                return Promise.all(specifiers.map(function (specifier) {
                    return moduleUrl(new URL(specifier, url).href);
                })).then(function (urls) {
                    code = code.replace(staticImport, function (match, keyword, quote, specifier) {
                        return keyword + quote + urls[specifiers.indexOf(specifier)] + quote;
                    });
                    code = code.replace(/\bimport\.meta\.url\b/g, JSON.stringify(url));
                    // A dynamic import() resolves against the module's own URL.
                    code = code.replace(/\bimport\s*\(/g, 'window.__mauiWebOSImport(' + JSON.stringify(url) + ', ');
                    return URL.createObjectURL(new Blob([code + '\n//# sourceURL=' + url], { type: 'text/javascript' }));
                });
            });
        }
        return loaded[url];
    }

    var types = { wasm: 'application/wasm', js: 'text/javascript', mjs: 'text/javascript', json: 'application/json',
        css: 'text/css', html: 'text/html', svg: 'image/svg+xml', png: 'image/png', jpg: 'image/jpeg', jpeg: 'image/jpeg',
        gif: 'image/gif', webp: 'image/webp', ttf: 'font/ttf', otf: 'font/otf', woff: 'font/woff', woff2: 'font/woff2',
        txt: 'text/plain', mp3: 'audio/mpeg', mp4: 'video/mp4' };

    function readBinary(url) {
        return new Promise(function (resolve, reject) {
            var request = new XMLHttpRequest();
            request.open('GET', url);
            request.responseType = 'arraybuffer';
            request.onload = function () {
                if (request.status !== 0 && request.status !== 200) {
                    resolve(new Response(null, { status: request.status }));
                    return;
                }
                var extension = (/\.([a-z0-9]+)(?:[?#]|$)/i.exec(url) || [])[1];
                var type = types[(extension || '').toLowerCase()] || 'application/octet-stream';
                resolve(new Response(request.response, { status: 200, headers: { 'Content-Type': type } }));
            };
            request.onerror = function () { reject(new TypeError('Failed to fetch ' + url)); };
            request.send();
        });
    }

    var browserFetch = window.fetch;
    window.fetch = function (input, init) {
        var url = typeof input === 'string' ? input : input && input.url;
        var absolute = url ? new URL(url, document.baseURI).href : '';
        var method = (init && init.method) || (input && input.method) || 'GET';
        if (absolute.indexOf('file:') === 0 && method.toUpperCase() === 'GET') return readBinary(absolute);
        return browserFetch.apply(this, arguments);
    };

    // What the loaded modules' import() calls: files of the app through this loader, anything else as the browser would.
    window.__mauiWebOSImport = function (base, specifier) {
        var url = new URL(String(specifier), base || document.baseURI).href;
        if (url.indexOf('file:') !== 0) return import(url);
        return moduleUrl(url).then(function (blob) { return import(blob); });
    };
})();
