// DOM bridge for Microsoft.Maui.Platform.Web.
// Every export is bound by Interop/Dom.cs through [JSImport]; keep the two in sync.
// The .NET side owns all layout: elements are absolutely positioned and sized by
// MAUI's cross-platform layout, so nothing here should rely on CSS flow layout.

const listeners = new Map();
let nextListenerId = 1;
let measureHost = null;
/// Pinch-zoom of the page itself is blocked: the app is the whole page, and a zoomed page often can't be zoomed back
/// out because its pinches then go to the app. Touch pinches (touch-action, Safari's gesture events, multi-touch moves)
/// and trackpad pinches (Ctrl + wheel) reach only the app. Keyboard zoom (Ctrl/Cmd +/-) is left alone for accessibility.
function blockPageZoom() {
    if (window.__mauiPageZoomBlocked)
        return;
    window.__mauiPageZoomBlocked = true;
    document.documentElement.style.touchAction = 'pan-x pan-y';
    let viewport = document.querySelector('meta[name=viewport]');
    if (!viewport) {
        viewport = document.createElement('meta');
        viewport.name = 'viewport';
        document.head.appendChild(viewport);
    }
    const kept = (viewport.content || 'width=device-width, initial-scale=1').split(',').map(p => p.trim())
        .filter(p => p && !/^(maximum-scale|minimum-scale|user-scalable)\s*=/.test(p));
    viewport.content = [...kept, 'maximum-scale=1', 'user-scalable=no'].join(', ');
    const stop = e => e.preventDefault();
    for (const type of ['gesturestart', 'gesturechange', 'gestureend'])
        document.addEventListener(type, stop, { passive: false });
    document.addEventListener('touchmove', e => { if (e.touches.length > 1) e.preventDefault(); }, { passive: false });
    window.addEventListener('wheel', e => { if (e.ctrlKey) e.preventDefault(); }, { passive: false });
}


export function init() {
    blockPageZoom();
    if (!document.querySelector('link[data-maui-web]')) {
        const link = document.createElement('link');
        link.rel = 'stylesheet';
        link.href = new URL('./maui-web.css', import.meta.url).href;
        link.dataset.mauiWeb = '';
        document.head.appendChild(link);
    }
    return document.baseURI;
}

// ---- splash screen ----------------------------------------------------------

// Fades out the #maui-splash element (shown by Platform.Maui.Web.lib.module.js or the page itself) once the frame
// MAUI just laid out has been painted, then removes it. It waits for the app's fonts first, so the first screen shows in
// them rather than in a fallback that swaps a moment later (they load while .NET starts; on a slow device, a TV say,
// they may not have finished). Not for ever: a font that doesn't load holds the page back for a few seconds at most.
const splashFontWaitMs = 3000;
export function hideSplashScreen() {
    const splash = document.getElementById('maui-splash');
    if (!splash || splash.classList.contains('maui-splash-hidden'))
        return;
    const fontsLoaded = Promise.race([Promise.all(pendingFonts), new Promise(resolve => setTimeout(resolve, splashFontWaitMs))]);
    fontsLoaded.then(() => requestAnimationFrame(() => requestAnimationFrame(() => {
        splash.classList.add('maui-splash-hidden');
        const remove = () => splash.remove();
        splash.addEventListener('transitionend', remove, { once: true });
        // No transition (reduced motion, or an app style without one): remove it anyway.
        setTimeout(remove, 1000);
    })));
}

// ---- elements -------------------------------------------------------------

export function createElement(tag, className) {
    const el = document.createElement(tag);
    if (className) el.className = className;
    return el;
}

export function createSvgElement(tag) {
    return document.createElementNS('http://www.w3.org/2000/svg', tag);
}

export function getBody() { return document.body; }
export function getDocument() { return document; }
export function querySelector(selector) { return document.querySelector(selector); }

export function setStyle(el, name, value) {
    if (value === null || value === undefined || value === '') el.style.removeProperty(name);
    else el.style.setProperty(name, value);
}

export function setAttribute(el, name, value) {
    if (value === null || value === undefined) el.removeAttribute(name);
    else el.setAttribute(name, value);
}

export function getAttribute(el, name) { return el.getAttribute(name); }

export function setPropString(el, name, value) { if (el[name] !== value) el[name] = value ?? ''; }
export function setPropBool(el, name, value) { el[name] = value; }
export function setPropNumber(el, name, value) { el[name] = value; }
export function getPropString(el, name) { const v = el[name]; return v === null || v === undefined ? null : String(v); }
export function getPropNumber(el, name) { return Number(el[name]) || 0; }
export function getPropBool(el, name) { return !!el[name]; }

export function setText(el, text) { if (el.textContent !== text) el.textContent = text ?? ''; }
export function setHtml(el, html) { el.innerHTML = html ?? ''; }

export function toggleClass(el, name, on) { el.classList.toggle(name, on); }

export function appendChild(parent, child) { if (child.parentNode !== parent || parent.lastChild !== child) parent.appendChild(child); }

export function insertChild(parent, child, index) {
    const ref = parent.children[index] ?? null;
    if (ref !== child) parent.insertBefore(child, ref);
}

// Puts child at index in place of the element there (or appends it past the end).
export function replaceChildAt(parent, child, index) {
    const old = parent.children[index] ?? null;
    if (old === child) return;
    if (child.parentNode === parent) child.remove();
    if (old) parent.replaceChild(child, old); else parent.appendChild(child);
}

export function removeChild(parent, child) { if (child.parentNode === parent) parent.removeChild(child); }
export function detach(el) { el.remove(); }
export function clearChildren(el) { el.replaceChildren(); }

export function setFrame(el, x, y, w, h) {
    const s = el.style;
    s.left = x + 'px';
    s.top = y + 'px';
    s.width = w + 'px';
    s.height = h + 'px';
}

// Measures the element's natural size within the given constraints (-1 = unbounded).
// Detached subtrees are measured inside an invisible host so styles still apply.
export function measure(el, widthConstraint, heightConstraint) {
    let attachedRoot = null;
    if (!el.isConnected) {
        attachedRoot = el;
        while (attachedRoot.parentNode) attachedRoot = attachedRoot.parentNode;
        getMeasureHost().appendChild(attachedRoot);
    }

    const s = el.style;
    const saved = [s.width, s.height, s.maxWidth, s.maxHeight, s.minWidth, s.minHeight, s.transform];
    s.width = el.dataset.mauiMeasureWidth || 'max-content';
    s.height = 'auto';
    s.minWidth = '';
    s.minHeight = '';
    s.maxWidth = widthConstraint >= 0 ? widthConstraint + 'px' : 'none';
    s.maxHeight = heightConstraint >= 0 ? heightConstraint + 'px' : 'none';
    s.transform = 'none';

    // The used size from computed style ignores transforms on ancestors (an animating or scaled
    // container would otherwise shrink the measurement) and keeps sub-pixel precision.
    const cs = getComputedStyle(el);
    let width = parseFloat(cs.width), height = parseFloat(cs.height);
    if (!Number.isFinite(width) || !Number.isFinite(height)) {
        const r = el.getBoundingClientRect();
        width = r.width;
        height = r.height;
    }

    [s.width, s.height, s.maxWidth, s.maxHeight, s.minWidth, s.minHeight, s.transform] = saved;
    if (attachedRoot) attachedRoot.remove();
    return [width, height];
}

// Content height of a textarea laid out at the given width (Editor AutoSize).
export function measureScrollHeight(el, width) {
    const s = el.style;
    const saved = [s.width, s.height];
    s.width = width + 'px';
    s.height = '0px';
    const cs = getComputedStyle(el);
    const height = el.scrollHeight + parseFloat(cs.borderTopWidth) + parseFloat(cs.borderBottomWidth);
    [s.width, s.height] = saved;
    return height;
}

function getMeasureHost() {
    if (!measureHost || !measureHost.isConnected) {
        measureHost = document.createElement('div');
        measureHost.className = 'maui-measure-host';
        document.body.appendChild(measureHost);
    }
    return measureHost;
}

// ---- events ---------------------------------------------------------------

function addListener(el, type, fn, options) {
    el.addEventListener(type, fn, options);
    const id = nextListenerId++;
    listeners.set(id, { el, type, fn, options });
    return id;
}

export function listen(el, type, callback, preventDefault) {
    return addListener(el, type, e => { if (preventDefault) e.preventDefault(); callback(); });
}

export function listenStopped(el, type, callback) {
    return addListener(el, type, e => { e.stopPropagation(); callback(); });
}

// Passes the control's current value; checkable inputs report "true"/"false".
export function listenValue(el, type, callback) {
    return addListener(el, type, () => {
        const t = el.type;
        callback(t === 'checkbox' || t === 'radio' ? String(el.checked) : String(el.value ?? ''));
    });
}

export function listenKey(el, type, callback) {
    return addListener(el, type, e => callback(e.key));
}

// A key press with its modifiers, for views that act on keys themselves (see WebElement.OnKeyDown).
// flags: 1 Ctrl, 2 Shift, 4 Alt, 8 Meta, 16 auto-repeat, 32 the element holds no text.
// Returning true marks the key handled: the browser's own action (deleting, moving the caret,
// bold in a contenteditable, focus moving on Tab) is cancelled. Keys an IME is composing are left alone.
export function listenKeyDown(el, callback) {
    return addListener(el, 'keydown', e => {
        if (e.isComposing || e.keyCode === 229) return;
        const empty = 'value' in el ? !el.value : !el.textContent;
        const flags = (e.ctrlKey ? 1 : 0) | (e.shiftKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0)
            | (e.repeat ? 16 : 0) | (empty ? 32 : 0);
        if (callback(e.key, e.code, flags)) { e.preventDefault(); e.stopPropagation(); }
    });
}

// Pointer coordinates are relative to the element's border box.
export function listenPointer(el, type, callback, capture) {
    return addListener(el, type, e => {
        const r = el.getBoundingClientRect();
        if (capture && type === 'pointerdown' && e.pointerId !== undefined) {
            try { el.setPointerCapture(e.pointerId); } catch { /* not capturable */ }
        }
        const flags = (e.button ?? 0) + (e.pointerType === 'touch' ? 16 : 0) + (e.detail ? e.detail * 32 : 0);
        callback(e.clientX - r.left, e.clientY - r.top, flags);
    });
}

// A PanGestureRecognizer. As on the native platforms the pan only starts once the pointer has moved
// past a small slop: until then the press is an ordinary press, so taps on the view and on views
// inside it still work. Once it starts, the pointer is captured, and the click the browser fires
// after the release is swallowed, since a drag is not a tap.
// callback(kind, dx, dy): 1 started, 2 moved, 3 completed, 4 canceled.
// Pointers a pan has claimed: a swipe on an ancestor ignores them, as a native child pan consumes the gesture.
const panningPointers = new Set();

// A press on a drag view that lands inside a text selection (the hour labels a missed drag selected,
// say) is also the browser's drag of that text: it fires dragstart and then pointercancel, so the pan
// or swipe dies before it starts. The view's own gesture is the drag, never the browser's.
const preventNativeDrag = e => e.preventDefault();

// A stale selection would otherwise stay highlighted (and keep growing) under a drag.
function clearSelection() {
    const selection = window.getSelection();
    if (selection && !selection.isCollapsed) selection.removeAllRanges();
}

// The click the browser fires after a drag's release: a drag is not a tap.
function swallowNextClick() {
    const swallow = c => { c.stopPropagation(); c.preventDefault(); };
    window.addEventListener('click', swallow, { capture: true, once: true });
    // Not every release produces a click (e.g. released over another element).
    setTimeout(() => window.removeEventListener('click', swallow, { capture: true }), 0);
}

export function listenPan(el, slop, callback) {
    let start = null, pointerId = null, panning = false;
    // After the press the gesture follows the pointer on the window, as a native touch keeps
    // reporting to the view it started on: the pointer may cross a sibling (a resize grip) or
    // leave the view. The pointer is only captured once the pan starts, so a press that turns
    // out to be a tap still clicks the view under it.
    const move = e => {
        if (e.pointerId !== pointerId) return;
        const dx = e.clientX - start.x, dy = e.clientY - start.y;
        if (!panning) {
            if (Math.hypot(dx, dy) < slop) return;
            // A pan on a view inside this one started first (inner views registered first on
            // press): it owns the gesture, as with nested native recognizers.
            if (panningPointers.has(pointerId)) {
                stopTracking();
                start = null; pointerId = null;
                return;
            }
            panning = true;
            panningPointers.add(pointerId);
            try { el.setPointerCapture(pointerId); } catch { /* not capturable */ }
            clearSelection();
            callback(1, 0, 0);
        }
        callback(2, dx, dy);
    };
    const stopTracking = () => {
        window.removeEventListener('pointermove', move, true);
        window.removeEventListener('pointerup', up, true);
        window.removeEventListener('pointercancel', cancel, true);
    };
    const finish = (e, kind) => {
        if (e.pointerId !== pointerId) return;
        stopTracking();
        const wasPanning = panning, id = pointerId;
        start = null; pointerId = null; panning = false;
        if (!wasPanning) return;
        callback(kind, 0, 0);
        // Released after the swipe listeners (window, capture phase) have seen this pointer.
        setTimeout(() => panningPointers.delete(id), 0);
        if (kind === 3) swallowNextClick();
    };
    const up = e => finish(e, 3);
    const cancel = e => finish(e, 4);
    const down = e => {
        if (start || (e.pointerType === 'mouse' && e.button !== 0)) return;
        start = { x: e.clientX, y: e.clientY }; pointerId = e.pointerId; panning = false;
        window.addEventListener('pointermove', move, true);
        window.addEventListener('pointerup', up, true);
        window.addEventListener('pointercancel', cancel, true);
    };
    el.addEventListener('pointerdown', down);
    el.addEventListener('dragstart', preventNativeDrag);
    const id = nextListenerId++;
    listeners.set(id, {
        dispose: () => {
            el.removeEventListener('pointerdown', down);
            el.removeEventListener('dragstart', preventNativeDrag);
            stopTracking();
            // Disposed mid-pan (the view was disconnected): don't leave the pointer claimed, or every
            // later pan with it (a mouse is always the same pointer) would yield to a pan that's gone.
            if (panning) panningPointers.delete(pointerId);
        }
    });
    return id;
}

// A SwipeGestureRecognizer: the travel from press to release. The release is watched on the window
// rather than by capturing the pointer, since a capture would take every later pointer event (and
// the click) away from the views inside this one - a pan or tap on a child would never see them.
export function listenSwipe(el, callback) {
    let start = null;
    const down = e => {
        if (start || (e.pointerType === 'mouse' && e.button !== 0)) return;
        start = { x: e.clientX, y: e.clientY, id: e.pointerId };
        const end = u => {
            if (!start || u.pointerId !== start.id) return;
            window.removeEventListener('pointerup', end, true);
            window.removeEventListener('pointercancel', end, true);
            const s = start; start = null;
            if (u.type === 'pointerup' && !panningPointers.has(u.pointerId)) callback(u.clientX - s.x, u.clientY - s.y);
        };
        window.addEventListener('pointerup', end, true);
        window.addEventListener('pointercancel', end, true);
    };
    el.addEventListener('pointerdown', down);
    el.addEventListener('dragstart', preventNativeDrag);
    const id = nextListenerId++;
    listeners.set(id, {
        dispose: () => {
            el.removeEventListener('pointerdown', down);
            el.removeEventListener('dragstart', preventNativeDrag);
        }
    });
    return id;
}

// A SwipeView: dragging its content surface aside reveals the swipe items behind it (el is the
// SwipeView, surface the layer holding its content). Like a pan, the drag only starts past a small
// slop, so taps on the content still work; then it locks to the axis it started on. A drag along
// an axis with no items is left alone, so the list around a row still scrolls (the surface's
// touch-action lets the browser have that axis on touch screens). Once the drag starts the pointer
// is captured and claimed (an ancestor's SwipeGestureRecognizer ignores it), and the click after
// the release is swallowed. Text selection is off on the surface in CSS, never on the page.
// callback(kind, a, b) returns whether it accepts; kinds: 0 may a drag on axis a (1 horizontal,
// 2 vertical) start, 1 started on axis a, 2 moved (a, b = dx, dy along the locked axis), 3
// completed, 4 canceled, 5 a tap on the content while open, 6 a press outside the view while open.
export function listenSwipeView(el, surface, callback) {
    const slop = 8;
    let start = null, pointerId = null, axis = 0, tapToClose = false;
    const isOpen = () => el.dataset.swipeOpen === 'true';
    const reset = () => { start = null; pointerId = null; axis = 0; tapToClose = false; };
    const move = e => {
        if (e.pointerId !== pointerId) return;
        const dx = e.clientX - start.x, dy = e.clientY - start.y;
        if (!axis) {
            if (Math.hypot(dx, dy) < slop) return;
            const a = Math.abs(dx) >= Math.abs(dy) ? 1 : 2;
            // A pan inside the content already owns this pointer, or the drag is along an axis with
            // no items (scrolling, most likely): not a swipe.
            if (panningPointers.has(pointerId) || !callback(0, a, 0)) {
                stopTracking();
                reset();
                return;
            }
            axis = a;
            panningPointers.add(pointerId);
            try { surface.setPointerCapture(pointerId); } catch { /* not capturable */ }
            clearSelection();
            callback(1, a, 0);
        }
        callback(2, axis === 1 ? dx : 0, axis === 2 ? dy : 0);
    };
    const stopTracking = () => {
        window.removeEventListener('pointermove', move, true);
        window.removeEventListener('pointerup', up, true);
        window.removeEventListener('pointercancel', cancel, true);
    };
    const finish = (e, canceled) => {
        if (e.pointerId !== pointerId) return;
        stopTracking();
        const dragged = axis !== 0, id = pointerId, tap = tapToClose;
        reset();
        if (dragged) {
            callback(canceled ? 4 : 3, 0, 0);
            setTimeout(() => panningPointers.delete(id), 0);
            if (!canceled) swallowNextClick();
        } else if (tap && !canceled) {
            // As on the native platforms, a tap on the content of an open SwipeView just closes it.
            callback(5, 0, 0);
            swallowNextClick();
        }
    };
    const up = e => finish(e, false);
    const cancel = e => finish(e, true);
    const down = e => {
        if (start || (e.pointerType === 'mouse' && e.button !== 0)) return;
        start = { x: e.clientX, y: e.clientY }; pointerId = e.pointerId; axis = 0; tapToClose = isOpen();
        window.addEventListener('pointermove', move, true);
        window.addEventListener('pointerup', up, true);
        window.addEventListener('pointercancel', cancel, true);
    };
    const outside = e => { if (isOpen() && !el.contains(e.target)) callback(6, 0, 0); };
    surface.addEventListener('pointerdown', down);
    surface.addEventListener('dragstart', preventNativeDrag);
    window.addEventListener('pointerdown', outside, true);
    const id = nextListenerId++;
    listeners.set(id, {
        dispose: () => {
            surface.removeEventListener('pointerdown', down);
            surface.removeEventListener('dragstart', preventNativeDrag);
            window.removeEventListener('pointerdown', outside, true);
            stopTracking();
            if (axis) panningPointers.delete(pointerId);
        }
    });
    return id;
}

// A PinchGestureRecognizer: two touches (or pens) pressed on the element, a trackpad pinch (Ctrl + wheel in
// Chromium and Firefox, Safari's gesture events) or Ctrl + mouse wheel. callback(kind, scale, ox, oy): 1 started,
// 2 changed (scale is the change since the last report, as MAUI's PinchGestureUpdatedEventArgs has it), 3 ended,
// 4 canceled; the pinch center is a fraction (0-1) of the element's size, packed into one number (interop callbacks
// take at most three): round(x * 4096) * 8192 + round(y * 4096). A two-touch pinch claims its pointers, so a pan
// or swipe in progress on them gives way.
export function listenPinch(el, report) {
    const callback = (kind, scale, ox, oy) => {
        const c = v => Math.round(Math.min(1, Math.max(0, v)) * 4096);
        report(kind, scale, c(ox) * 8192 + c(oy));
    };
    const down = new Map();
    let distance = 0, pinching = false, wheelPinching = false, wheelTimer = 0, gestureScale = 1;
    const origin = (x, y) => {
        const r = el.getBoundingClientRect();
        return [r.width > 0 ? (x - r.left) / r.width : 0.5, r.height > 0 ? (y - r.top) / r.height : 0.5];
    };
    const pair = () => {
        const [a, b] = [...down.values()];
        return { d: Math.max(1, Math.hypot(a.x - b.x, a.y - b.y)), cx: (a.x + b.x) / 2, cy: (a.y + b.y) / 2 };
    };
    const move = e => {
        if (!down.has(e.pointerId)) return;
        down.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (!pinching || down.size < 2) return;
        const p = pair();
        const scale = p.d / distance;
        distance = p.d;
        callback(2, scale, ...origin(p.cx, p.cy));
    };
    const stopTracking = () => {
        window.removeEventListener('pointermove', move, true);
        window.removeEventListener('pointerup', up, true);
        window.removeEventListener('pointercancel', cancel, true);
    };
    const release = (e, canceled) => {
        if (!down.has(e.pointerId)) return;
        down.delete(e.pointerId);
        if (pinching && down.size < 2) {
            pinching = false;
            callback(canceled ? 4 : 3, 1, 0.5, 0.5);
            const id = e.pointerId;
            setTimeout(() => panningPointers.delete(id), 0);
            for (const other of down.keys()) panningPointers.delete(other);
        }
        if (down.size === 0) stopTracking();
    };
    const up = e => release(e, false);
    const cancel = e => release(e, true);
    const press = e => {
        if (e.pointerType === 'mouse') return;
        if (down.size === 0) {
            window.addEventListener('pointermove', move, true);
            window.addEventListener('pointerup', up, true);
            window.addEventListener('pointercancel', cancel, true);
        }
        down.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (down.size === 2 && !pinching) {
            pinching = true;
            for (const id of down.keys()) panningPointers.add(id);
            clearSelection();
            const p = pair();
            distance = p.d;
            callback(1, 1, ...origin(p.cx, p.cy));
        }
    };
    const endWheel = () => { wheelTimer = 0; wheelPinching = false; callback(3, 1, 0.5, 0.5); };
    const wheel = e => {
        if (!e.ctrlKey) return;
        e.preventDefault();
        const [ox, oy] = origin(e.clientX, e.clientY);
        if (!wheelPinching) { wheelPinching = true; callback(1, 1, ox, oy); }
        // A line or page of wheel counts as a pixel delta of 16 or 400.
        const dy = e.deltaY * (e.deltaMode === 1 ? 16 : e.deltaMode === 2 ? 400 : 1);
        callback(2, Math.exp(-dy / 200), ox, oy);
        clearTimeout(wheelTimer);
        wheelTimer = setTimeout(endWheel, 250);
    };
    // Safari reports a trackpad pinch as gesture events, with the scale since the gesture began.
    const gestureStart = e => { e.preventDefault(); gestureScale = 1; callback(1, 1, ...origin(e.clientX, e.clientY)); };
    const gestureChange = e => {
        e.preventDefault();
        const scale = e.scale / gestureScale;
        gestureScale = e.scale;
        callback(2, scale, ...origin(e.clientX, e.clientY));
    };
    const gestureEnd = e => { e.preventDefault(); callback(3, 1, 0.5, 0.5); };
    el.addEventListener('pointerdown', press);
    el.addEventListener('wheel', wheel, { passive: false });
    el.addEventListener('gesturestart', gestureStart);
    el.addEventListener('gesturechange', gestureChange);
    el.addEventListener('gestureend', gestureEnd);
    const id = nextListenerId++;
    listeners.set(id, {
        dispose: () => {
            el.removeEventListener('pointerdown', press);
            el.removeEventListener('wheel', wheel, { passive: false });
            el.removeEventListener('gesturestart', gestureStart);
            el.removeEventListener('gesturechange', gestureChange);
            el.removeEventListener('gestureend', gestureEnd);
            stopTracking();
            clearTimeout(wheelTimer);
            if (pinching) for (const p of down.keys()) panningPointers.delete(p);
        }
    });
    return id;
}

// A RefreshView's pull: a downward drag that starts while the content under the press is scrolled to its top.
// callback(kind, dy) returns whether it accepts: 0 may a pull start, 1 moved (dy = the pointer's travel down),
// 2 released, 3 canceled. Touch is followed with touch events, so the first downward move can be kept from
// scrolling (or overscrolling) the page; a mouse or pen drag with pointer events, captured once it's a pull.
// A pull claims its pointer (an ancestor's swipe ignores it) and swallows the click after the release.
export function listenPull(el, callback) {
    const slop = 10;
    let start = null, pulling = false, pointerId = null;
    const atTop = target => {
        for (let n = target instanceof Element ? target : null; n && n !== el; n = n.parentElement) {
            if (n.scrollTop > 0.5) return false;
        }
        return el.scrollTop <= 0.5;
    };
    // Decides, once the pointer has moved past the slop, whether this drag is a pull.
    const decide = (dx, dy, target) => {
        if (Math.hypot(dx, dy) < slop) return null;
        return dy > 0 && dy > Math.abs(dx) * 1.5 && atTop(target) && !panningPointers.has(pointerId) && callback(0, 0);
    };
    const begin = () => {
        pulling = true;
        panningPointers.add(pointerId);
        clearSelection();
    };
    const end = canceled => {
        const was = pulling, id = pointerId;
        start = null; pulling = false; pointerId = null;
        if (!was) return;
        clearSelection();
        callback(canceled ? 3 : 2, 0);
        setTimeout(() => panningPointers.delete(id), 0);
        if (!canceled) swallowNextClick();
    };
    // Mouse and pen.
    const pmove = e => {
        if (e.pointerId !== pointerId || !start) return;
        const dx = e.clientX - start.x, dy = e.clientY - start.y;
        if (!pulling) {
            const ok = decide(dx, dy, start.target);
            if (ok === null) return;
            if (!ok) { stopPointer(); start = null; pointerId = null; return; }
            begin();
            try { el.setPointerCapture(pointerId); } catch { /* not capturable */ }
        }
        // The press may have started a text selection before it became a pull; a pull selects nothing.
        clearSelection();
        callback(1, Math.max(0, dy));
    };
    const stopPointer = () => {
        window.removeEventListener('pointermove', pmove, true);
        window.removeEventListener('pointerup', pup, true);
        window.removeEventListener('pointercancel', pcancel, true);
    };
    const pup = e => { if (e.pointerId === pointerId) { stopPointer(); end(false); } };
    const pcancel = e => { if (e.pointerId === pointerId) { stopPointer(); end(true); } };
    const pdown = e => {
        if (e.pointerType === 'touch' || start || e.button !== 0) return;
        start = { x: e.clientX, y: e.clientY, target: e.target }; pointerId = e.pointerId; pulling = false;
        window.addEventListener('pointermove', pmove, true);
        window.addEventListener('pointerup', pup, true);
        window.addEventListener('pointercancel', pcancel, true);
    };
    // Touch: one finger only; a second finger ends the pull as canceled.
    let touchId = null, refused = false;
    const tstart = e => {
        if (e.touches.length > 1) { if (pulling) end(true); start = null; touchId = null; return; }
        const t = e.changedTouches[0];
        start = { x: t.clientX, y: t.clientY, target: e.target }; touchId = t.identifier; pointerId = 'touch' + t.identifier;
        pulling = false; refused = false;
    };
    const tmove = e => {
        if (!start || refused) return;
        const t = [...e.changedTouches].find(c => c.identifier === touchId);
        if (!t) return;
        const dx = t.clientX - start.x, dy = t.clientY - start.y;
        if (!pulling) {
            const ok = decide(dx, dy, start.target);
            if (ok === null) { if (dy > 0 && atTop(start.target) && e.cancelable) e.preventDefault(); return; }
            if (!ok) { refused = true; return; }
            begin();
        }
        if (e.cancelable) e.preventDefault();
        callback(1, Math.max(0, dy));
    };
    const tend = e => {
        if (![...e.changedTouches].some(c => c.identifier === touchId)) return;
        touchId = null;
        end(e.type === 'touchcancel');
    };
    el.addEventListener('pointerdown', pdown, true);
    el.addEventListener('touchstart', tstart, { capture: true, passive: true });
    el.addEventListener('touchmove', tmove, { capture: true, passive: false });
    el.addEventListener('touchend', tend, true);
    el.addEventListener('touchcancel', tend, true);
    const id = nextListenerId++;
    listeners.set(id, {
        dispose: () => {
            el.removeEventListener('pointerdown', pdown, true);
            el.removeEventListener('touchstart', tstart, { capture: true, passive: true });
            el.removeEventListener('touchmove', tmove, { capture: true, passive: false });
            el.removeEventListener('touchend', tend, true);
            el.removeEventListener('touchcancel', tend, true);
            stopPointer();
            if (pulling) panningPointers.delete(pointerId);
        }
    });
    return id;
}

// A DragGestureRecognizer: an in-page drag. A mouse or pen drag starts once the pointer moves past the slop; a
// touch drag after the finger is held still for half a second (until then a move is the list's scroll, as on
// the native platforms). While it runs, a translucent copy of the element follows the pointer, above everything
// and transparent to input. callback(kind, x, y) gets viewport coordinates: 1 starting (return false to cancel,
// as DragStarting's Cancel does), 2 moved, 3 dropped, 4 canceled (Escape, or the browser took the pointer).
export function listenDrag(el, slop, callback) {
    const holdMs = 500;
    let start = null, pointerId = null, dragging = false, preview = null, grab = null, holdTimer = 0, armed = false;
    const place = (x, y) => { if (preview) preview.style.transform = `translate3d(${x - grab.x}px, ${y - grab.y}px, 0)`; };
    const makePreview = (x, y) => {
        const r = el.getBoundingClientRect();
        grab = { x: x - r.left, y: y - r.top };
        preview = el.cloneNode(true);
        preview.removeAttribute('id');
        preview.classList.add('maui-drag-preview');
        Object.assign(preview.style, { left: '0px', top: '0px', width: r.width + 'px', height: r.height + 'px', margin: '0' });
        document.body.appendChild(preview);
        place(x, y);
    };
    const begin = (x, y) => {
        if (!callback(1, x, y)) { abandon(); return false; }
        dragging = true;
        panningPointers.add(pointerId);
        if (typeof pointerId === 'number') { try { el.setPointerCapture(pointerId); } catch { /* not capturable */ } }
        clearSelection();
        makePreview(x, y);
        document.documentElement.classList.add('maui-dragging');
        window.addEventListener('keydown', key, true);
        callback(2, x, y);
        return true;
    };
    const finish = () => {
        stopTracking();
        clearTimeout(holdTimer);
        preview?.remove();
        preview = null;
        document.documentElement.classList.remove('maui-dragging');
        window.removeEventListener('keydown', key, true);
        const id = pointerId;
        if (dragging) setTimeout(() => panningPointers.delete(id), 0);
        start = null; pointerId = null; dragging = false; armed = false;
    };
    const abandon = () => { stopTracking(); clearTimeout(holdTimer); start = null; pointerId = null; armed = false; };
    const key = e => {
        if (e.key !== 'Escape' || !dragging) return;
        e.preventDefault(); e.stopPropagation();
        finish();
        callback(4, 0, 0);
    };
    const move = e => {
        if (e.pointerId !== pointerId || !start) return;
        if (!dragging) {
            const far = Math.hypot(e.clientX - start.x, e.clientY - start.y) >= slop;
            if (start.touch && !armed) { if (far) abandon(); return; }
            if (!far && !armed) return;
            if (panningPointers.has(pointerId)) { abandon(); return; }
            if (!begin(e.clientX, e.clientY)) return;
        }
        place(e.clientX, e.clientY);
        callback(2, e.clientX, e.clientY);
    };
    const up = e => {
        if (e.pointerId !== pointerId) return;
        const was = dragging;
        finish();
        if (was) { callback(3, e.clientX, e.clientY); swallowNextClick(); }
    };
    const cancel = e => {
        if (e.pointerId !== pointerId) return;
        const was = dragging;
        finish();
        if (was) callback(4, 0, 0);
    };
    // A held touch: the drag starts where the finger rests; its later moves must not scroll the page.
    const touchMove = e => { if ((armed || dragging) && e.cancelable) e.preventDefault(); };
    const stopTracking = () => {
        window.removeEventListener('pointermove', move, true);
        window.removeEventListener('pointerup', up, true);
        window.removeEventListener('pointercancel', cancel, true);
    };
    const down = e => {
        if (start || (e.pointerType === 'mouse' && e.button !== 0)) return;
        start = { x: e.clientX, y: e.clientY, touch: e.pointerType === 'touch' }; pointerId = e.pointerId; dragging = false; armed = false;
        window.addEventListener('pointermove', move, true);
        window.addEventListener('pointerup', up, true);
        window.addEventListener('pointercancel', cancel, true);
        if (start.touch) {
            holdTimer = setTimeout(() => {
                if (!start || dragging || panningPointers.has(pointerId)) return;
                armed = true;
                begin(start.x, start.y);
            }, holdMs);
        }
    };
    el.addEventListener('pointerdown', down);
    el.addEventListener('dragstart', preventNativeDrag);
    el.addEventListener('touchmove', touchMove, { passive: false });
    // A held press would otherwise open the browser's context menu (touch) or callout before the drag starts.
    const menu = e => { if (start?.touch) e.preventDefault(); };
    el.addEventListener('contextmenu', menu);
    const id = nextListenerId++;
    listeners.set(id, {
        dispose: () => {
            el.removeEventListener('pointerdown', down);
            el.removeEventListener('dragstart', preventNativeDrag);
            el.removeEventListener('touchmove', touchMove, { passive: false });
            el.removeEventListener('contextmenu', menu);
            if (dragging) { finish(); callback(4, 0, 0); }
            else abandon();
        }
    });
    return id;
}

// Drop targets: elements of views with a DropGestureRecognizer carry the id .NET knows them by. An in-page drag
// asks for the targets under the pointer, innermost first (.NET picks the first that allows drops).
export function setDropTarget(el, id) {
    if (id > 0) el.__mauiDropId = id; else delete el.__mauiDropId;
}

export function dropTargetsAt(x, y) {
    const ids = [];
    for (let n = document.elementFromPoint(x, y); n; n = n.parentElement) {
        if (n.__mauiDropId) ids.push(n.__mauiDropId);
    }
    return ids;
}

// Things dragged into the page from outside it (files from the desktop, text or links from another app or
// page) onto a drop target. callback(kind, x, y) returns whether the target accepts: 1 over (also on enter),
// 2 left, 3 dropped. What was dropped is read once, on drop: takeExternalDrop() returns it as JSON
// ({ text, files: [{ id, name, type, size }] }), and each file's bytes are read by id.
const droppedFiles = new Map();
let nextDroppedFileId = 1;
let lastExternalDrop = null;

const carriesData = e => !!e.dataTransfer && [...(e.dataTransfer.types || [])].some(t => t === 'Files' || t.startsWith('text/'));

export function listenExternalDrop(el, callback) {
    let depth = 0;
    const enter = e => {
        if (!carriesData(e)) return;
        depth++;
        over(e);
    };
    const over = e => {
        if (!carriesData(e)) return;
        // The innermost target answers; an outer one doesn't override it.
        if (e.__mauiDropHandled) return;
        e.__mauiDropHandled = true;
        const accepts = callback(1, e.clientX, e.clientY);
        if (accepts) { e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; }
        else e.dataTransfer.dropEffect = 'none';
    };
    const leave = e => {
        if (!carriesData(e)) return;
        if (--depth <= 0) { depth = 0; callback(2, 0, 0); }
    };
    const drop = e => {
        if (!carriesData(e) || e.__mauiDropHandled) return;
        e.__mauiDropHandled = true;
        e.preventDefault();
        depth = 0;
        const files = [...(e.dataTransfer.files || [])].map(f => {
            const id = nextDroppedFileId++;
            droppedFiles.set(id, f);
            return { id, name: f.name, type: f.type || null, size: f.size };
        });
        const text = e.dataTransfer.getData('text/plain') || e.dataTransfer.getData('text/uri-list') || null;
        lastExternalDrop = JSON.stringify({ text, files });
        callback(3, e.clientX, e.clientY);
        lastExternalDrop = null;
    };
    el.addEventListener('dragenter', enter);
    el.addEventListener('dragover', over);
    el.addEventListener('dragleave', leave);
    el.addEventListener('drop', drop);
    const id = nextListenerId++;
    listeners.set(id, {
        dispose: () => {
            el.removeEventListener('dragenter', enter);
            el.removeEventListener('dragover', over);
            el.removeEventListener('dragleave', leave);
            el.removeEventListener('drop', drop);
        }
    });
    return id;
}

export function takeExternalDrop() { return lastExternalDrop; }

// A dropped file's bytes, in two steps: readDroppedFile resolves with the length and parks the bytes, and
// copyDroppedFile copies them into a .NET buffer of that size. The File stays readable while the page keeps
// it, so a file can be opened again; releaseDroppedFile lets it go.
const droppedBytes = new Map();

export async function readDroppedFile(id) {
    const file = droppedFiles.get(id);
    if (!file) throw new Error('The dropped file is no longer available.');
    const bytes = new Uint8Array(await file.arrayBuffer());
    droppedBytes.set(id, bytes);
    return bytes.length;
}

export function copyDroppedFile(id, view) {
    const bytes = droppedBytes.get(id);
    droppedBytes.delete(id);
    if (bytes) view.set(bytes);
}

export function releaseDroppedFile(id) { droppedFiles.delete(id); droppedBytes.delete(id); }

// A TapGestureRecognizer's click. As on the native platforms, the innermost recognizer that handles
// a tap claims it, so ancestors with their own tap (a row around a chevron, a card around a button)
// don't also fire; nor does a click that a nested native control (a Button, an Entry) consumed.
export function listenTap(el, callback) {
    return addListener(el, 'click', e => {
        // Recognizers on the same view all see the tap; only an inner view's claim stops it.
        if (e.__mauiTapClaimedBy && e.__mauiTapClaimedBy !== el) return;
        const control = e.target instanceof Element ? e.target.closest('button, a[href], input, select, textarea') : null;
        if (control && control !== el && el.contains(control)) return;
        const r = el.getBoundingClientRect();
        if (callback(e.clientX - r.left, e.clientY - r.top, e.detail || 1)) e.__mauiTapClaimedBy = el;
    });
}

export function listenScroll(el, callback) {
    return addListener(el, 'scroll', () => callback(el.scrollLeft, el.scrollTop), { passive: true });
}

export function listenWheel(el, callback) {
    return addListener(el, 'wheel', e => { if (e.ctrlKey) { e.preventDefault(); callback(e.deltaY); } }, { passive: false });
}

export function unlisten(id) {
    const l = listeners.get(id);
    if (!l) return;
    listeners.delete(id);
    if (l.dispose) l.dispose();
    else l.el.removeEventListener(l.type, l.fn, l.options);
}

export function observeResize(el, callback) {
    const ro = new ResizeObserver(entries => {
        const box = entries[entries.length - 1].contentRect;
        callback(box.width, box.height);
    });
    ro.observe(el);
    const id = nextListenerId++;
    listeners.set(id, { el, type: 'resize', fn: null, ro });
    return id;
}

// Reports whether the element intersects the viewport (true/false) whenever that changes.
export function observeVisibility(el, callback) {
    const io = new IntersectionObserver(entries => callback(entries[entries.length - 1].isIntersecting));
    io.observe(el);
    const id = nextListenerId++;
    listeners.set(id, { el, type: 'visibility', fn: null, ro: io });
    return id;
}

export function unobserve(id) {
    const l = listeners.get(id);
    if (!l) return;
    listeners.delete(id);
    l.ro?.disconnect();
}

export function focus(el) { el.focus({ preventScroll: false }); return document.activeElement === el || el.contains(document.activeElement); }
export function blur(el) { el.blur(); }
export function hasFocus(el) { return el.contains(document.activeElement); }

const textInputSelector = 'input:not([type=button]):not([type=checkbox]):not([type=radio]):not([type=range]):not([type=color])'
    + ':not([type=file]):not([type=submit]):not([type=reset]):not([type=image]):not([type=hidden]), textarea';

// The page's text fields in Tab order (positive tabindex first, lowest first; then the rest in page order), leaving
// out disabled, read-only, hidden and non-tab-stop (tabindex=-1) ones.
function textFieldsInTabOrder() {
    const fields = [...document.querySelectorAll(textInputSelector)]
        .filter(f => !f.disabled && !f.readOnly && f.tabIndex >= 0 && f.getClientRects().length > 0);
    return fields.map((f, i) => ({ f, i })).sort((a, b) => {
        const ta = a.f.tabIndex > 0 ? a.f.tabIndex : Infinity;
        const tb = b.f.tabIndex > 0 ? b.f.tabIndex : Infinity;
        return ta === tb ? a.i - b.i : ta - tb;
    }).map(x => x.f);
}

/// Return on a field whose return key is Next: focus the text field after it in Tab order. Returns whether one was there.
export function focusNextTextField(el) {
    const fields = textFieldsInTabOrder();
    const index = fields.indexOf(el);
    const next = index >= 0 ? fields[index + 1] : null;
    if (!next) return false;
    next.focus({ preventScroll: false });
    return true;
}

// Whether the keyboard is with a text field (an input that takes text, a textarea or a content-editable).
export function textInputHasFocus() {
    const a = document.activeElement;
    return !!a && (a.isContentEditable || a.tagName === 'TEXTAREA'
        || (a.tagName === 'INPUT' && !/^(button|checkbox|radio|range|color|file|submit|reset|image)$/.test(a.type)));
}

// ---- scheduling -----------------------------------------------------------

const queueChannel = new MessageChannel();
const queued = [];
queueChannel.port1.onmessage = () => {
    const batch = queued.splice(0, queued.length);
    for (const cb of batch) cb();
};

export function enqueue(callback) {
    queued.push(callback);
    if (queued.length === 1) queueChannel.port2.postMessage(0);
}

export function requestFrame(callback) { return requestAnimationFrame(() => callback()); }
export function startTimeout(callback, ms) { return setTimeout(() => callback(), ms); }
export function stopTimeout(id) { clearTimeout(id); }
export function startInterval(callback, ms) { return setInterval(() => callback(), ms); }
export function stopInterval(id) { clearInterval(id); }

let tickerId = 0;
export function startTicker(callback) {
    stopTicker();
    const loop = () => { tickerId = requestAnimationFrame(loop); callback(); };
    tickerId = requestAnimationFrame(loop);
}
export function stopTicker() { if (tickerId) cancelAnimationFrame(tickerId); tickerId = 0; }
export function prefersReducedMotion() { return matchMedia('(prefers-reduced-motion: reduce)').matches; }

// ---- document & theme -----------------------------------------------------

export function setDocumentTitle(title) { document.title = title ?? ''; }
export function getDocumentTitle() { return document.title; }

export function getColorScheme() { return matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'; }

export function observeColorScheme(callback) {
    const mq = matchMedia('(prefers-color-scheme: dark)');
    mq.addEventListener('change', () => callback(mq.matches ? 'dark' : 'light'));
}

export function setRootTheme(theme) {
    if (theme) document.documentElement.dataset.mauiTheme = theme;
    else delete document.documentElement.dataset.mauiTheme;
}

export function viewportWidth() { return window.innerWidth; }

// ---- fonts ----------------------------------------------------------------

// Variable fonts must declare their axis ranges, or the browser only uses them for the
// default weight/width and synthesizes (or ignores) bold. Detect them by their 'fvar' table.
function fontDescriptors(buffer) {
    const view = new DataView(buffer);
    if (view.byteLength < 12) return {};
    const tables = view.getUint16(4);
    for (let i = 0; i < tables && 12 + i * 16 + 4 <= view.byteLength; i++) {
        if (view.getUint32(12 + i * 16) === 0x66766172 /* 'fvar' */)
            return { weight: '1 1000', stretch: '25% 200%' };
    }
    return {};
}

async function addFont(family, buffer) {
    const face = new FontFace(family, buffer, fontDescriptors(buffer));
    document.fonts.add(await face.load());
}

// Glyph rendering waits on these so FontImageSource never rasterizes a fallback font.
const pendingFonts = [];
function track(promise) {
    pendingFonts.push(promise.catch(() => { }));
    return promise;
}

export function loadFontUrl(family, url) {
    return track((async () => {
        // Platform.Maui.Web.lib.module.js may have downloaded it already, while the runtime started.
        const prefetched = await globalThis.__mauiWebFontPrefetch?.get(url);
        if (prefetched) {
            await addFont(family, prefetched);
            return;
        }
        const response = await fetch(url);
        if (!response.ok) throw new Error(`${url}: HTTP ${response.status}`);
        await addFont(family, await response.arrayBuffer());
    })());
}

export function loadFontBytes(family, bytes) {
    // Copy now: the .NET memory view is only valid during this call.
    const buffer = bytes.slice().buffer;
    return track(addFont(family, buffer));
}

export function observeFonts(callback) {
    document.fonts.addEventListener('loadingdone', () => callback());
}

// ---- images ---------------------------------------------------------------

export function createObjectUrl(bytes, mime) {
    return URL.createObjectURL(new Blob([bytes.slice()], { type: mime || 'application/octet-stream' }));
}

export function revokeObjectUrl(url) { if (url && url.startsWith('blob:')) URL.revokeObjectURL(url); }

// The room a classic scrollbar takes from an element's content box: 0 for overlay scrollbars (macOS
// trackpads, phones) and for hidden ones. Measured on a probe with the element's classes, so app styles such as
// scrollbar-width: thin count; cached per class list until the window resizes (zoom changes it).
const scrollbarThicknesses = new Map();
addEventListener('resize', () => scrollbarThicknesses.clear());
export function scrollbarThickness(el) {
    const key = el.className;
    let size = scrollbarThicknesses.get(key);
    if (size === undefined) {
        const probe = document.createElement('div');
        probe.className = key;
        probe.style.cssText = 'position:absolute;left:-10000px;top:-10000px;width:100px;height:100px;overflow:scroll;visibility:hidden';
        document.body.appendChild(probe);
        size = probe.offsetWidth - probe.clientWidth;
        probe.remove();
        scrollbarThicknesses.set(key, size);
    }
    return size;
}

export function naturalSize(img) { return [img.naturalWidth || 0, img.naturalHeight || 0]; }

// Rasterises a font glyph (FontImageSource) at device resolution, as an SVG data URL sized in CSS pixels that holds
// the PNG. An <img> then lays it out at the FontImageSource's Size (its natural size is in CSS pixels, whatever the
// screen's pixel ratio) and draws it sharp, where a bare PNG would show twice as large, and blurry, on a 2x screen.
export async function renderGlyph(glyph, fontFamily, size, color) {
    const scale = window.devicePixelRatio || 1;
    // Canvas fonts don't resolve CSS variables; substitute the page font stack.
    const family = fontFamily.replace(/var\(--maui-font\)/g, getComputedStyle(document.documentElement).getPropertyValue('--maui-font') || 'sans-serif');
    const font = `${size * scale}px ${family}`;
    await Promise.all(pendingFonts);
    try { await document.fonts.load(font, glyph); } catch { /* fall back to whatever is loaded */ }
    const canvas = document.createElement('canvas');
    const ctx = canvas.getContext('2d');
    const setup = () => {
        ctx.font = font;
        ctx.fillStyle = color || 'currentColor';
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
    };
    // Icon glyphs can be wider than 1em (Font Awesome draws many at 1.25em), so grow the bitmap
    // around the centre point to fit the glyph's ink instead of clipping it to a size x size square.
    setup();
    const m = ctx.measureText(glyph);
    const square = Math.ceil(size * scale);
    canvas.width = Math.max(square, 2 * Math.ceil(Math.max(m.actualBoundingBoxLeft, m.actualBoundingBoxRight)));
    canvas.height = Math.max(square, 2 * Math.ceil(Math.max(m.actualBoundingBoxAscent, m.actualBoundingBoxDescent)));
    setup(); // resizing a canvas resets its context state
    ctx.fillText(glyph, canvas.width / 2, canvas.height / 2);
    const png = canvas.toDataURL('image/png');
    const width = canvas.width / scale, height = canvas.height / scale;
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${canvas.width} ${canvas.height}">`
        + `<image width="${canvas.width}" height="${canvas.height}" href="${png}"/></svg>`;
    return `data:image/svg+xml,${encodeURIComponent(svg)}`;
}

// ---- controls -------------------------------------------------------------

export function setSelectOptions(select, items, title) {
    const selected = select.selectedIndex;
    select.replaceChildren();
    if (title) {
        const placeholder = document.createElement('option');
        placeholder.textContent = title;
        placeholder.disabled = true;
        placeholder.hidden = true;
        placeholder.value = '';
        select.appendChild(placeholder);
    }
    items.forEach((text, i) => {
        const o = document.createElement('option');
        o.textContent = text;
        o.value = String(i);
        select.appendChild(o);
    });
    select.selectedIndex = selected;
}

export function setSelectedOption(select, index) {
    const option = [...select.options].findIndex(o => o.value === String(index));
    if (option >= 0) select.selectedIndex = option;
    else select.value = '';
}

export function setInputSelection(el, start, end) {
    try { el.setSelectionRange(start, end); } catch { /* input type without selection */ }
}

export function getInputSelection(el) {
    try { return [el.selectionStart ?? 0, el.selectionEnd ?? 0]; } catch { return [0, 0]; }
}

export function scrollTo(el, x, y, smooth) {
    el.scrollTo({ left: x, top: y, behavior: smooth ? 'smooth' : 'instant' });
}

export function getScrollExtent(el) { return [el.scrollWidth, el.scrollHeight, el.clientWidth, el.clientHeight]; }

export function setIframeSource(frame, url, html) {
    if (html !== null && html !== undefined) { frame.removeAttribute('src'); frame.srcdoc = html; }
    else { frame.removeAttribute('srcdoc'); frame.src = url || 'about:blank'; }
}

export function evaluateInFrame(frame, script) {
    try { return String(frame.contentWindow.eval(script) ?? ''); }
    catch (e) { return null; }
}

export function frameHistory(frame, delta) {
    try { frame.contentWindow.history.go(delta); return true; } catch { return false; }
}

export function frameUrl(frame) {
    try { return frame.contentWindow.location.href; } catch { return frame.src; }
}

// ---- menus (Platform/WebMenu.cs, WebMenuBar.cs, WebKeyboardAccelerators.cs) ----

export function listenContextMenu(el, callback) {
    // The innermost view with a context menu wins; the browser's own menu stays away.
    return addListener(el, 'contextmenu', e => { e.preventDefault(); e.stopPropagation(); callback(e.clientX, e.clientY); });
}

export function elementRect(el) {
    const r = el.getBoundingClientRect();
    return [r.left, r.top, r.width, r.height];
}

// Places a menu at (x, y), kept inside the viewport. A submenu that doesn't fit on the right opens to the left of
// flipX (its parent's left edge) instead.
export function placeMenu(menu, x, y, flipX) {
    const r = menu.getBoundingClientRect();
    const margin = 4;
    let left = x, top = y;
    if (left + r.width > innerWidth - margin)
        left = flipX >= 0 ? flipX - r.width : innerWidth - margin - r.width;
    if (top + r.height > innerHeight - margin)
        top = innerHeight - margin - r.height;
    menu.style.left = Math.max(margin, left) + 'px';
    menu.style.top = Math.max(margin, top) + 'px';
}

let menuWatcher = null;

// While a menu is open: a press outside the menus (and the menu bar, which handles its own), Escape, losing focus
// or resizing closes it.
export function menuWatch(onDismiss) {
    menuUnwatch();
    const down = e => { if (!e.target.closest?.('.maui-menu, .maui-menubar')) onDismiss(); };
    const key = e => { if (e.key === 'Escape') { e.preventDefault(); onDismiss(); } };
    document.addEventListener('pointerdown', down, true);
    document.addEventListener('keydown', key, true);
    addEventListener('blur', onDismiss);
    addEventListener('resize', onDismiss);
    menuWatcher = () => {
        document.removeEventListener('pointerdown', down, true);
        document.removeEventListener('keydown', key, true);
        removeEventListener('blur', onDismiss);
        removeEventListener('resize', onDismiss);
    };
}

export function menuUnwatch() {
    menuWatcher?.();
    menuWatcher = null;
}

let shortcutListener = null;

// Keyboard accelerators: .NET says whether a menu item took the key press; if so the browser doesn't act on it.
export function listenShortcuts(callback) {
    if (shortcutListener) document.removeEventListener('keydown', shortcutListener, true);
    shortcutListener = e => {
        if (e.repeat || e.isComposing || ['Control', 'Shift', 'Alt', 'Meta'].includes(e.key)) return;
        const t = e.target;
        const editable = t instanceof HTMLElement && (t.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName));
        const flags = (e.ctrlKey ? 1 : 0) | (e.shiftKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0) | (editable ? 16 : 0);
        if (callback(e.key, e.code, flags)) { e.preventDefault(); e.stopPropagation(); }
    };
    document.addEventListener('keydown', shortcutListener, true);
}

export function isMac() {
    return /mac|iphone|ipad/i.test(navigator.userAgentData?.platform || navigator.platform || navigator.userAgent);
}

// ---- HybridWebView ---------------------------------------------------------

// A HybridWebView's page is the app's own content (Resources/Raw/<HybridRoot>), served from this
// site, so it runs in a same-origin srcdoc iframe. Its <script src="_framework/hybridwebview.js">
// is pointed at maui-hybridwebview.js, which defines .NET MAUI's window.HybridWebView API and talks
// to the host object below instead of a native web view's message channel.
const hybridHosts = new WeakMap();

export async function hybridLoad(frame, pageUrl, bridgeUrl, onMessage, onInvoke) {
    const host = { onMessage, onInvoke, pending: new Map(), nextId: 1 };
    hybridHosts.set(frame, host);
    frame.mauiHybridHost = host;
    let html;
    try {
        const response = await fetch(pageUrl);
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        html = await response.text();
    } catch (e) {
        console.error(`[maui-web] HybridWebView couldn't load ${pageUrl}: ${e.message}`);
        frame.srcdoc = '';
        return;
    }
    const escape = v => v.replace(/&/g, '&amp;').replace(/"/g, '&quot;');
    // The base resolves the page's relative URLs against its folder; the first script connects the
    // bridge to this host before any of the page's own scripts run.
    const head = `<base href="${escape(new URL('.', pageUrl).href)}">`
        + '<script>window.__mauiHybridHost = window.frameElement && window.frameElement.mauiHybridHost;<\/script>';
    html = html.replace(/(["'])[^"']*_framework\/hybridwebview\.js\1/gi, `"${escape(bridgeUrl)}"`);
    html = /<head[^>]*>/i.test(html) ? html.replace(/<head[^>]*>/i, m => m + head) : head + html;
    frame.srcdoc = html;
}

export function hybridInvokeResult(frame, id, json) {
    const host = hybridHosts.get(frame);
    const resolve = host?.pending.get(id);
    if (resolve) { host.pending.delete(id); resolve(json); }
}

export function hybridSendRaw(frame, message) {
    const win = frame.contentWindow;
    win?.dispatchEvent(new win.CustomEvent('HybridWebViewMessageReceived', { detail: { message } }));
}

// Matches the native platforms: the script's value as JSON, or null when it throws or has none.
export function hybridEvaluate(frame, script) {
    try {
        const value = frame.contentWindow.eval(script);
        return value === undefined ? null : JSON.stringify(value);
    } catch { return null; }
}

// Calls a global function by name (it may be async) with JSON arguments; resolves to the result as
// JSON, or rejects with the error the page threw.
export async function hybridInvoke(frame, methodName, argsJson) {
    const win = frame.contentWindow;
    const fn = win.eval(methodName);
    if (typeof fn !== 'function') throw new Error(`${methodName} is not a function in the HybridWebView page.`);
    const result = await fn.apply(win, JSON.parse(argsJson));
    return result === undefined ? null : JSON.stringify(result);
}

// ---- GraphicsView ---------------------------------------------------------

// GraphicsView images, decoded once by the browser. A canvas that tries to draw one before it has
// decoded is sent 'maui-image-ready' when it has, and redraws.
const canvasImages = new Map();

export function registerCanvasImage(id, bytes) {
    const img = new Image();
    const entry = { img, ready: false, waiting: new Set() };
    canvasImages.set(id, entry);
    img.onload = () => {
        entry.ready = true;
        for (const canvas of entry.waiting) canvas.dispatchEvent(new Event('maui-image-ready'));
        entry.waiting.clear();
    };
    img.src = URL.createObjectURL(new Blob([bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes)]));
}

// Paths WebCanvas.cs has handed over once ('pathDef') and now refers to by id: a drawable that keeps its
// geometry between frames is neither re-sent nor re-parsed. 'pathFree' drops the ones C# let go of.
const canvasPaths = new Map();
const path2d = p => typeof p === 'number' ? canvasPaths.get(p) : new Path2D(p);

// Replays the command list recorded by WebCanvas.cs onto a 2D context sized for the device pixel ratio.
export function drawCommands(canvas, width, height, json) {
    const dpr = window.devicePixelRatio || 1;
    const pw = Math.max(1, Math.round(width * dpr)), ph = Math.max(1, Math.round(height * dpr));
    if (canvas.width !== pw) canvas.width = pw;
    if (canvas.height !== ph) canvas.height = ph;
    const ctx = canvas.getContext('2d');
    ctx.reset?.();
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, width, height);
    ctx.font = '12px system-ui, sans-serif';
    let fillStyle = 'transparent';
    for (const [op, ...a] of JSON.parse(json)) {
        switch (op) {
            case 'lineWidth': case 'miterLimit': case 'strokeStyle': case 'lineCap': case 'lineJoin':
            case 'lineDashOffset': case 'globalAlpha': case 'globalCompositeOperation': case 'font':
                ctx[op] = a[0]; break;
            case 'fillStyle': ctx.fillStyle = fillStyle = a[0]; break;
            case 'dash': ctx.setLineDash(a[0] ? a[0].split(' ').map(Number) : []); break;
            case 'save': ctx.save(); break;
            case 'restore': ctx.restore(); break;
            case 'reset': ctx.setTransform(dpr, 0, 0, dpr, 0, 0); break;
            case 'line': ctx.beginPath(); ctx.moveTo(a[0], a[1]); ctx.lineTo(a[2], a[3]); ctx.stroke(); break;
            case 'strokeRect': ctx.strokeRect(...a); break;
            case 'fillRect': ctx.fillRect(...a); break;
            case 'strokeRoundRect': ctx.beginPath(); ctx.roundRect(a[0], a[1], a[2], a[3], a[4]); ctx.stroke(); break;
            case 'fillRoundRect': ctx.beginPath(); ctx.roundRect(a[0], a[1], a[2], a[3], a[4]); ctx.fill(); break;
            case 'strokeEllipse': ctx.beginPath(); ctx.ellipse(a[0] + a[2] / 2, a[1] + a[3] / 2, a[2] / 2, a[3] / 2, 0, 0, Math.PI * 2); ctx.stroke(); break;
            case 'fillEllipse': ctx.beginPath(); ctx.ellipse(a[0] + a[2] / 2, a[1] + a[3] / 2, a[2] / 2, a[3] / 2, 0, 0, Math.PI * 2); ctx.fill(); break;
            case 'pathDef': canvasPaths.set(a[0], new Path2D(a[1])); break;
            case 'pathFree': for (const id of a) canvasPaths.delete(id); break;
            case 'stroke': { const p = path2d(a[0]); if (p) ctx.stroke(p); break; }
            case 'fill': { const p = path2d(a[0]); if (p) ctx.fill(p); break; }
            case 'fillEvenOdd': { const p = path2d(a[0]); if (p) ctx.fill(p, 'evenodd'); break; }
            case 'clip': { const p = path2d(a[0]); if (p) ctx.clip(p); break; }
            case 'clipEvenOdd': { const p = path2d(a[0]); if (p) ctx.clip(p, 'evenodd'); break; }
            case 'clipRect': ctx.beginPath(); ctx.rect(...a); ctx.clip(); break;
            case 'subtractClip': {
                const p = new Path2D();
                p.rect(-1e5, -1e5, 2e5, 2e5);
                p.rect(a[0], a[1], a[2], a[3]);
                ctx.clip(p, 'evenodd');
                break;
            }
            case 'text': ctx.textAlign = a[3]; ctx.textBaseline = a[4]; ctx.fillText(a[0], a[1], a[2]); break;
            case 'image': {
                const entry = canvasImages.get(a[0]);
                if (entry?.ready) ctx.drawImage(entry.img, a[1], a[2], a[3], a[4]);
                else entry?.waiting.add(canvas);
                break;
            }
            case 'translate': ctx.translate(a[0], a[1]); break;
            case 'rotate': ctx.rotate(a[0]); break;
            case 'scale': ctx.scale(a[0], a[1]); break;
            case 'transform': ctx.transform(...a); break;
            case 'shadow': ctx.shadowOffsetX = a[0]; ctx.shadowOffsetY = a[1]; ctx.shadowBlur = a[2]; ctx.shadowColor = a[3]; break;
            case 'gradient': {
                const g = a[0] === 'linear' ? ctx.createLinearGradient(a[1], a[2], a[3], a[4]) : ctx.createRadialGradient(a[1], a[2], 0, a[1], a[2], a[5]);
                for (const stop of a[6].split(';')) { const [o, c] = stop.split('|'); g.addColorStop(Number(o), c); }
                ctx.fillStyle = g;
                break;
            }
        }
    }
}

export function measureText(font, text) {
    const ctx = (measureText.ctx ??= document.createElement('canvas').getContext('2d'));
    ctx.font = font;
    const m = ctx.measureText(text);
    return [m.width, (m.actualBoundingBoxAscent ?? 0) + (m.actualBoundingBoxDescent ?? 0)];
}

// ---- page transitions (Platform/WebPageTransition.cs) ----------------------

// Page navigation as iOS and Android animate it. 'push': the new page slides in from the trailing edge over the old
// one, which shifts a little toward the leading edge and fades. 'pop': the top page slides out to the trailing edge,
// revealing the one below as it slides back. 'modal-push'/'modal-pop': a full-window modal slides up from the
// bottom and back down. 'dialog-push'/'dialog-pop': a dialog modal's backdrop fades while its panel rises and scales.
// The animations use the translate, scale and opacity properties, so a page's own transform (TranslationX, Rotation,
// Scale) is left alone. The outgoing page takes no input while it animates (pointer-events, inert) and is hidden from
// assistive technology (aria-hidden).
// The promise settles when the animations end or are cancelled (endPageTransition), or shortly after they should
// have ended: a background tab may not run animation frames, and navigation must not hang on them.
const pageTransitionStates = new WeakMap();
const pageTransitionEase = 'cubic-bezier(0.2, 0.8, 0.2, 1)';
const pageTransitionMs = 280;
const modalTransitionMs = 300;
const dialogTransitionMs = 200;

export function pageTransition(kind, incoming, outgoing) {
    const host = incoming?.parentElement ?? outgoing?.parentElement;
    if (!host || prefersReducedMotion()) return Promise.resolve();

    // Pages slide toward the trailing edge: mirrored right to left.
    const sign = getComputedStyle(host).direction === 'rtl' ? -1 : 1;
    const animations = [];
    const run = (el, keyframes, duration) => {
        if (!el) return;
        const state = pageTransitionState(el);
        const animation = el.animate(keyframes, { duration, easing: pageTransitionEase, fill: 'forwards' });
        state.animations.push(animation);
        animations.push(animation);
    };
    const shifted = `${-30 * sign}% 0`;
    const offscreen = `${100 * sign}% 0`;
    let duration = pageTransitionMs;

    switch (kind) {
        case 'push':
            takeNoInput(outgoing);
            run(incoming, [{ translate: offscreen }, { translate: '0 0' }], duration);
            run(outgoing, [{ translate: '0 0', opacity: 1 }, { translate: shifted, opacity: 0.6 }], duration);
            break;
        case 'pop':
            takeNoInput(outgoing);
            // The page coming back was appended after the one leaving; the one leaving stays on top.
            if (outgoing) pageTransitionState(outgoing).zIndex(1);
            run(outgoing, [{ translate: '0 0' }, { translate: offscreen }], duration);
            run(incoming, [{ translate: shifted, opacity: 0.6 }, { translate: '0 0', opacity: 1 }], duration);
            break;
        case 'modal-push':
            duration = modalTransitionMs;
            run(incoming, [{ translate: '0 100%' }, { translate: '0 0' }], duration);
            break;
        case 'modal-pop':
            duration = modalTransitionMs;
            takeNoInput(outgoing);
            run(outgoing, [{ translate: '0 0' }, { translate: '0 100%' }], duration);
            break;
        case 'dialog-push': {
            duration = dialogTransitionMs;
            run(incoming, [{ opacity: 0 }, { opacity: 1 }], duration);
            run(incoming?.querySelector(':scope > .maui-modal-dialog'),
                [{ translate: '0 12px', scale: 0.98, opacity: 0 }, { translate: '0 0', scale: 1, opacity: 1 }], duration);
            break;
        }
        case 'dialog-pop': {
            duration = dialogTransitionMs;
            takeNoInput(outgoing);
            run(outgoing, [{ opacity: 1 }, { opacity: 0 }], duration);
            run(outgoing?.querySelector(':scope > .maui-modal-dialog'),
                [{ translate: '0 0', scale: 1 }, { translate: '0 12px', scale: 0.98 }], duration);
            break;
        }
    }

    if (animations.length === 0) return Promise.resolve();
    const ended = Promise.all(animations.map(a => a.finished)).then(() => {}, () => {});
    const fallback = new Promise(resolve => setTimeout(resolve, duration + 250));
    return Promise.race([ended, fallback]);
}

// Ends the transitions running on these elements at once (a quick second navigation, or the page or window going
// away) and puts back what they changed. Safe to call for elements that aren't animating.
export function endPageTransition(incoming, outgoing) {
    for (const el of [incoming, outgoing].filter(e => e && pageTransitionStates.has(e))) {
        const state = pageTransitionStates.get(el);
        pageTransitionStates.delete(el);
        for (const animation of state.animations) animation.cancel();
        state.restore();
    }
}

function pageTransitionState(el) {
    let state = pageTransitionStates.get(el);
    if (state) return state;
    const saved = { pointerEvents: el.style.pointerEvents, zIndex: el.style.zIndex, inert: el.inert, hidden: el.getAttribute('aria-hidden') };
    let touched = false;
    state = {
        animations: [],
        noInput() { touched = true; el.style.pointerEvents = 'none'; el.inert = true; el.setAttribute('aria-hidden', 'true'); },
        zIndex(value) { touched = true; el.style.zIndex = String(value); },
        restore() {
            el.classList.remove('maui-page-transition');
            if (!touched) return;
            el.style.pointerEvents = saved.pointerEvents;
            el.style.zIndex = saved.zIndex;
            el.inert = saved.inert;
            if (saved.hidden === null) el.removeAttribute('aria-hidden');
            else el.setAttribute('aria-hidden', saved.hidden);
        },
    };
    // Pages are see-through unless they set a Background; while two overlap they paint the window's background.
    el.classList.add('maui-page-transition');
    pageTransitionStates.set(el, state);
    return state;
}

function takeNoInput(el) { if (el) pageTransitionState(el).noInput(); }

// ---- dialogs --------------------------------------------------------------

function createDialog(title, message) {
    const dialog = document.createElement('dialog');
    dialog.className = 'maui-dialog';
    if (title) {
        const h = document.createElement('h2');
        h.className = 'maui-dialog-title';
        h.textContent = title;
        dialog.appendChild(h);
    }
    if (message) {
        const p = document.createElement('p');
        p.className = 'maui-dialog-message';
        p.textContent = message;
        dialog.appendChild(p);
    }
    document.body.appendChild(dialog);
    return dialog;
}

function addButton(container, text, kind, onClick) {
    const b = document.createElement('button');
    b.type = 'button';
    b.className = 'maui-dialog-button' + (kind ? ' ' + kind : '');
    b.textContent = text;
    b.addEventListener('click', onClick);
    container.appendChild(b);
    return b;
}

function finish(dialog, resolve, value) {
    if (dialog.dataset.done) return;
    dialog.dataset.done = '1';
    resolve(value);
    dialog.close();
    dialog.remove();
}

export function showAlert(title, message, accept, cancel) {
    return new Promise(resolve => {
        const dialog = createDialog(title, message);
        const actions = document.createElement('div');
        actions.className = 'maui-dialog-actions';
        // DisplayAlert(title, message, cancel) has a single button, which is the cancel one.
        const single = !accept;
        if (cancel && !single) addButton(actions, cancel, '', () => finish(dialog, resolve, false));
        const ok = single
            ? addButton(actions, cancel || 'OK', 'primary', () => finish(dialog, resolve, false))
            : addButton(actions, accept, 'primary', () => finish(dialog, resolve, true));
        dialog.appendChild(actions);
        dialog.addEventListener('cancel', () => finish(dialog, resolve, false));
        dialog.showModal();
        ok.focus();
    });
}

export function showActionSheet(title, cancel, destruction, buttons) {
    return new Promise(resolve => {
        const dialog = createDialog(title, null);
        dialog.classList.add('maui-action-sheet');
        const list = document.createElement('div');
        list.className = 'maui-dialog-list';
        for (const text of buttons) addButton(list, text, '', () => finish(dialog, resolve, text));
        if (destruction) addButton(list, destruction, 'destructive', () => finish(dialog, resolve, destruction));
        dialog.appendChild(list);
        if (cancel) {
            const actions = document.createElement('div');
            actions.className = 'maui-dialog-actions';
            addButton(actions, cancel, '', () => finish(dialog, resolve, cancel));
            dialog.appendChild(actions);
        }
        dialog.addEventListener('cancel', () => finish(dialog, resolve, cancel ?? null));
        dialog.showModal();
    });
}

export function showPrompt(title, message, accept, cancel, placeholder, initialValue, maxLength, inputMode) {
    return new Promise(resolve => {
        const dialog = createDialog(title, message);
        const form = document.createElement('form');
        form.method = 'dialog';
        const input = document.createElement('input');
        input.className = 'maui-dialog-input';
        input.placeholder = placeholder ?? '';
        input.value = initialValue ?? '';
        if (maxLength > 0) input.maxLength = maxLength;
        if (inputMode) input.inputMode = inputMode;
        form.appendChild(input);
        const actions = document.createElement('div');
        actions.className = 'maui-dialog-actions';
        addButton(actions, cancel || 'Cancel', '', () => finish(dialog, resolve, null));
        const ok = addButton(actions, accept || 'OK', 'primary', () => finish(dialog, resolve, input.value));
        ok.type = 'submit';
        form.appendChild(actions);
        form.addEventListener('submit', e => { e.preventDefault(); finish(dialog, resolve, input.value); });
        dialog.appendChild(form);
        dialog.addEventListener('cancel', () => finish(dialog, resolve, null));
        dialog.showModal();
        input.focus();
        input.select();
    });
}

// ---- browser history (Interop/Dom.cs, Platform/WebHistory.cs) -------------
// One history entry per step Back can take inside the app (pushed pages, modals, an open popover
// flyout), each tagged with its depth. Entries are added as the app navigates, normally while the
// user's tap still counts as user activation, so browsers don't skip them as a back-button trap.
// Browser Back lands on a shallower entry and asks .NET to go back; in-app back makes the app
// shallower and history.go() steps back to match. From the root entry, Back leaves the page.

// Each entry's URL hash also names where the app is (a Shell route, see WebHistory.ShellRoute), set
// with replaceState so it never adds entries of its own.
const historyState = { entryDepth: 0, appDepth: 0, settling: false, onBack: null, onHashEdited: null, hash: null };

function historyApplyHash() {
    const h = historyState;
    if (h.settling || h.hash === null) return;
    // A full URL: a bare '#...' would resolve against the document's <base>, which may differ from the page.
    const url = location.pathname + location.search + (h.hash || '');
    if ((location.hash || '') !== h.hash)
        history.replaceState(history.state, '', url);
}

function historyReconcile() {
    const h = historyState;
    if (h.settling) return;
    if (h.appDepth > h.entryDepth) {
        while (h.entryDepth < h.appDepth)
            history.pushState({ ...history.state, mauiDepth: ++h.entryDepth }, '');
    } else if (h.appDepth < h.entryDepth) {
        h.settling = true;
        history.go(h.appDepth - h.entryDepth);
    }
}

export function historyInit(onBack, onHashEdited) {
    const h = historyState;
    const initialHash = location.hash;
    if (h.onBack) { h.onBack = onBack; h.onHashEdited = onHashEdited; return initialHash; }
    h.onBack = onBack;
    h.onHashEdited = onHashEdited;
    // A fresh load or a reload always starts the app at its root (its hash, if any, is a place to go to).
    history.replaceState({ ...history.state, mauiDepth: 0 }, '');

    // The user typed or pasted another hash: go there. Our own replaceState calls don't raise this.
    addEventListener('hashchange', () => {
        if (location.hash !== h.hash) h.onHashEdited?.(location.hash);
    });

    addEventListener('popstate', e => {
        if (e.state === null) {
            // A new entry from the user changing the hash (our entries always carry state). Adopt it at the
            // app's depth; hashchange follows and navigates there.
            history.replaceState({ mauiDepth: h.appDepth }, '');
            h.entryDepth = h.appDepth;
            return;
        }
        // The entry's own hash is where the app is going back to, not an edit (hashchange follows).
        h.hash = location.hash;
        const target = Number(e.state?.mauiDepth ?? 0);
        const ours = h.settling;
        h.settling = false;
        h.entryDepth = target;
        if (!ours && target < h.appDepth) {
            // Back, or a jump back several entries from the history menu. Count the app at the target
            // depth until .NET reports otherwise, so a second quick Back isn't taken as two.
            const steps = h.appDepth - target;
            h.appDepth = target;
            h.onBack?.(steps);
            return;
        }
        // Our own history.go() settled, or Forward onto an entry whose page is gone: line up again.
        historyReconcile();
        historyApplyHash();
    });

    // Restored from the back/forward cache: the entries are still ours.
    addEventListener('pageshow', e => {
        if (!e.persisted) return;
        h.entryDepth = Number(history.state?.mauiDepth ?? 0);
        h.settling = false;
        historyReconcile();
    });

    return initialHash;
}

export function historySync(depth, hash) {
    historyState.appDepth = depth;
    historyState.hash = hash ?? null;
    historyReconcile();
    historyApplyHash();
}

export function log(message) { console.debug('[maui-web]', message); }
