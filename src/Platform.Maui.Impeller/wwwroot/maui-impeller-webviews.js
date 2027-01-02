// Platform views over the canvas for Platform.Maui.Impeller's browser host: MAUI's WebView and HybridWebView as iframes, and any
// HTML element an app or library asks the host to show (IImpellerNativeViews.CreatePlatformView). Loaded on first use
// (apps without web views never fetch it). Every export is bound by Interop/ImpellerWebViewsJs.cs through [JSImport];
// keep them in sync.
//
// Each view is an absolutely positioned element in the canvas's host element; placeView moves it to its node after
// every frame that changed where the node is, clipped (clip-path) to what the node's ancestors show.

// The same URL the backend imported maui-impeller-web.js with (its content version, "?v=...", is this module's too), so
// this is the one instance of it rather than a second copy with no host.
const { getHost } = await import('./maui-impeller-web.js' + new URL(import.meta.url).search);

let callbacks = null;
let nextId = 1;
const views = new Map();

export async function init(api) {
    const exports = await api.getAssemblyExports('Platform.Maui.Impeller.dll');
    const E = exports.Microsoft.Maui.Platform.Impeller.Web.Interop.ImpellerWebViewsExports;
    callbacks = { onFrameLoaded: E.OnFrameLoaded, onHybridMessage: E.OnHybridMessage, onHybridInvoke: E.OnHybridInvoke };
}

/// Shows `element` over the canvas (hidden until placed); returns its id.
export function adoptElement(element) {
    const id = nextId++;
    element.style.position = 'absolute';
    element.style.left = '0';
    element.style.top = '0';
    element.style.width = '0';
    element.style.height = '0';
    element.style.display = 'none';
    element.style.zIndex = '1';
    element.style.boxSizing = 'border-box';
    getHost().appendChild(element);
    views.set(id, { element, hybrid: null });
    return id;
}

/// An iframe for a WebView or a HybridWebView; reports each page it finishes loading.
export function createFrame() {
    const frame = document.createElement('iframe');
    frame.setAttribute('allow', 'clipboard-write; fullscreen');
    frame.style.border = '0';
    frame.style.background = 'transparent';
    const id = adoptElement(frame);
    frame.addEventListener('load', () => {
        let url = null;
        try { url = frame.contentWindow.location.href; } catch { /* cross-origin */ }
        callbacks?.onFrameLoaded(id, url && url !== 'about:srcdoc' ? url : (frame.dataset.url || ''));
    });
    return id;
}

export function placeView(id, x, y, width, height, visible, clipX, clipY, clipWidth, clipHeight) {
    const entry = views.get(id);
    if (!entry) return;
    const style = entry.element.style;
    if (!visible) { style.display = 'none'; return; }
    style.display = 'block';
    style.left = `${x}px`;
    style.top = `${y}px`;
    style.width = `${width}px`;
    style.height = `${height}px`;
    // Show only what the node's ancestors show (a scroll view's viewport).
    const top = Math.max(0, clipY - y), left = Math.max(0, clipX - x);
    const bottom = Math.max(0, (y + height) - (clipY + clipHeight)), right = Math.max(0, (x + width) - (clipX + clipWidth));
    style.clipPath = top || left || bottom || right ? `inset(${top}px ${right}px ${bottom}px ${left}px)` : '';
}

/// Takes the view off the page (an adopted element is only detached: its owner keeps it).
export function removeView(id) {
    views.get(id)?.element.remove();
    views.delete(id);
}

const frameOf = id => views.get(id)?.element;

export function frameLoadUrl(id, url) {
    const frame = frameOf(id);
    if (!frame) return;
    frame.removeAttribute('srcdoc');
    frame.dataset.url = url;
    frame.src = url;
}

export function frameLoadHtml(id, html, baseUrl) {
    const frame = frameOf(id);
    if (!frame) return;
    const base = baseUrl ? `<base href="${baseUrl.replace(/"/g, '&quot;')}">` : '';
    frame.dataset.url = '';
    frame.srcdoc = base + html;
}

export function frameNavigate(id, action) {
    const frame = frameOf(id);
    const win = frame?.contentWindow;
    try {
        if (action === 0) win?.history.back();
        else if (action === 1) win?.history.forward();
        else win?.location.reload();
    } catch {
        // Cross-origin pages keep their history to themselves; a reload loads the frame's address again.
        if (action === 2 && frame && !frame.hasAttribute('srcdoc') && frame.src) frame.src = frame.src;
    }
}

export function frameEval(id, script) {
    try {
        const value = frameOf(id)?.contentWindow.eval(script);
        return value === undefined || value === null ? null : (typeof value === 'string' ? value : JSON.stringify(value));
    } catch { return null; }
}

// A HybridWebView's page is the app's own content, served from this site, so it runs in a same-origin srcdoc
// iframe. Its <script src="_framework/hybridwebview.js"> is pointed at maui-hybridwebview.js, which defines .NET
// MAUI's window.HybridWebView API and talks to the host object below instead of a native web view's channel.
export async function hybridLoad(id, pageUrl, bridgeUrl) {
    const entry = views.get(id);
    if (!entry) return;
    const frame = entry.element;
    const hostObject = {
        onMessage: message => callbacks.onHybridMessage(id, message),
        onInvoke: (requestId, body) => callbacks.onHybridInvoke(id, requestId, body),
        pending: new Map(),
        nextId: 1,
    };
    entry.hybrid = hostObject;
    frame.mauiHybridHost = hostObject;
    const response = await fetch(new URL(pageUrl, document.baseURI));
    if (!response.ok) throw new Error(`The HybridWebView page ${pageUrl} couldn't be loaded: HTTP ${response.status}`);
    let html = await response.text();
    const absolutePage = new URL(pageUrl, document.baseURI);
    const absoluteBridge = new URL(bridgeUrl, document.baseURI).href;
    const escape = v => v.replace(/&/g, '&amp;').replace(/"/g, '&quot;');
    const head = `<base href="${escape(new URL('.', absolutePage).href)}">`
        + '<script>window.__mauiHybridHost = window.frameElement && window.frameElement.mauiHybridHost;<\/script>';
    // The page's own reference to .NET MAUI's bridge script, or the bridge first thing in its head when it has none.
    const bridgeTag = `<script src="${escape(absoluteBridge)}"><\/script>`;
    const referencesBridge = /(["'])[^"']*_framework\/hybridwebview\.js\1/i.test(html);
    html = html.replace(/(["'])[^"']*_framework\/hybridwebview\.js\1/gi, `"${escape(absoluteBridge)}"`);
    const prefix = referencesBridge ? head : head + bridgeTag;
    html = /<head[^>]*>/i.test(html) ? html.replace(/<head[^>]*>/i, m => m + prefix) : prefix + html;
    await new Promise(resolve => {
        frame.addEventListener('load', () => resolve(), { once: true });
        frame.srcdoc = html;
    });
}

export function hybridInvokeResult(id, requestId, json) {
    const hostObject = views.get(id)?.hybrid;
    const resolve = hostObject?.pending.get(requestId);
    if (resolve) { hostObject.pending.delete(requestId); resolve(json); }
}

export function hybridSendRaw(id, message) {
    const win = frameOf(id)?.contentWindow;
    win?.dispatchEvent(new win.CustomEvent('HybridWebViewMessageReceived', { detail: { message } }));
}

// Matches the native platforms: the script's value as JSON, or null when it throws or has none.
export function hybridEvaluate(id, script) {
    try {
        const value = frameOf(id)?.contentWindow.eval(script);
        return value === undefined ? null : JSON.stringify(value);
    } catch { return null; }
}

export async function hybridInvoke(id, methodName, argsJson) {
    const win = frameOf(id)?.contentWindow;
    const fn = win?.eval(methodName);
    if (typeof fn !== 'function') throw new Error(`${methodName} is not a function in the HybridWebView page.`);
    const result = await fn.apply(win, JSON.parse(argsJson));
    return result === undefined ? null : JSON.stringify(result);
}
