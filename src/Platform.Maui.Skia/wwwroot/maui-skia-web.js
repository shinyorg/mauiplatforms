// Browser bridge for Platform.Maui.Skia (browser host): one full-page <canvas> the whole MAUI UI is drawn into, its input,
// hidden text inputs that bring up the on-screen keyboard and receive input method, paste and AutoFill text, and the
// WebGPU / WebGL2 surface setup. Every export is bound by Interop/SkiaWebJs.cs through [JSImport]; keep them in sync.

let canvas = null;
let input = null;
let host = null;
let module = null;
let callbacks = null;
let frameRequested = false;
let composing = false;

const isApple = /Mac|iPhone|iPad|iPod/.test(navigator.platform) || (navigator.userAgent.includes('Mac') && 'ontouchend' in document);

// ── Setup ────────────────────────────────────────────────────────────────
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


/// Sets up the page. `api` is the .NET runtime (JSHost.DotnetInstance): its Emscripten Module for WebGPU/WebGL, and
/// the [JSExport] callbacks in SkiaWebExports. Returns whether the system theme is dark.
export async function init(hostSelector, api) {
    blockPageZoom();
    module = api.Module;
    const exports = await api.getAssemblyExports('Platform.Maui.Skia.dll');
    const E = exports.Microsoft.Maui.Platform.Skia.Web.Interop.SkiaWebExports;
    callbacks = {
        onFrame: E.OnFrame, onResize: E.OnResize, onPointer: E.OnPointer, onWheel: E.OnWheel, onKey: E.OnKey,
        onText: E.OnText, onComposition: E.OnComposition, onAutofill: E.OnAutofill, onKeyboard: E.OnKeyboard, onFocus: E.OnFocus, onTheme: E.OnTheme, onVisibility: E.OnVisibility,
        onFrameLoaded: E.OnFrameLoaded, onHybridMessage: E.OnHybridMessage, onHybridInvoke: E.OnHybridInvoke,
        onSemanticActivate: E.OnSemanticActivate, onSemanticAction: E.OnSemanticAction, onFullScreen: E.OnFullScreen,
        onAccessibilityPreferences: E.OnAccessibilityPreferences,
        onExternalDragOver: E.OnExternalDragOver, onExternalDragLeave: E.OnExternalDragLeave, onExternalDrop: E.OnExternalDrop,
    };
    host = (hostSelector && document.querySelector(hostSelector)) || document.body;
    if (host === document.body) {
        document.documentElement.style.cssText += ';height:100%;overflow:hidden;';
        document.body.style.cssText += ';margin:0;height:100%;overflow:hidden;overscroll-behavior:none;';
    }

    createTextInputs();

    createCanvas();
    attachKeyboard();
    watchKeyboard();

    const dark = matchMedia('(prefers-color-scheme: dark)');
    dark.addEventListener('change', () => callbacks.onTheme(dark.matches));
    watchAccessibilityPreferences();
    document.addEventListener('visibilitychange', () => callbacks.onVisibility(document.visibilityState === 'visible'));
    const fullScreenChanged = () => callbacks.onFullScreen(isFullScreen());
    document.addEventListener('fullscreenchange', fullScreenChanged);
    document.addEventListener('webkitfullscreenchange', fullScreenChanged);
    document.getElementById('maui-loading')?.remove();
    return dark.matches;
}

export function isApplePlatform() { return isApple; }

// The user's accessibility preferences, as media queries report them: reduced motion, more contrast (or forced
// colors, Windows' contrast themes), reduced transparency, and the root font size against the 16px default (a
// browser's own text size setting, where it exposes one).
function watchAccessibilityPreferences() {
    const queries = {
        motion: matchMedia('(prefers-reduced-motion: reduce)'),
        contrast: matchMedia('(prefers-contrast: more)'),
        forced: matchMedia('(forced-colors: active)'),
        transparency: matchMedia('(prefers-reduced-transparency: reduce)'),
    };
    const report = () => {
        const rootSize = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
        callbacks.onAccessibilityPreferences(queries.motion.matches, queries.contrast.matches || queries.forced.matches,
            queries.transparency.matches, rootSize / 16);
    };
    for (const query of Object.values(queries))
        query.addEventListener('change', report);
    report();
}

function createCanvas() {
    canvas?.remove();
    canvas = document.createElement('canvas');
    canvas.tabIndex = 0;
    canvas.setAttribute('role', 'application');
    canvas.style.cssText = 'position:absolute;inset:0;width:100%;height:100%;display:block;outline:none;touch-action:none;user-select:none;-webkit-user-select:none;-webkit-touch-callout:none;';
    if (getComputedStyle(host).position === 'static' && host !== document.body)
        host.style.position = 'relative';
    host.appendChild(canvas);
    attachPointer();
    attachExternalDrop();
    observeSize();
    canvas.focus({ preventScroll: true });
    return canvas;
}

/// A fresh canvas (a canvas keeps the first context type it was asked for): used when WebGPU set up but then failed.
/// The old canvas's GPU contexts go with it, so the media module stops importing frames into them.
export function resetCanvas() { gpu = null; gl = null; createCanvas(); reportSize(); }

export function getCanvas() { return canvas; }

// For maui-skia-media.js (the lazily loaded video/camera module), which imports these from this module.
export function getHost() { return host; }
export function getModule() { return module; }
export function getGpuDevice() { return gpu?.device ?? null; }
export function getGl() { return gl; }

let resizeObserver = null;
let ratioQuery = null;

function observeSize() {
    resizeObserver?.disconnect();
    resizeObserver = new ResizeObserver(() => reportSize());
    resizeObserver.observe(canvas);
    watchRatio();
}

// Browser zoom or a move to another monitor changes the pixel ratio without resizing the canvas.
function watchRatio() {
    ratioQuery?.removeEventListener('change', onRatioChange);
    ratioQuery = matchMedia(`(resolution: ${window.devicePixelRatio || 1}dppx)`);
    ratioQuery.addEventListener('change', onRatioChange, { once: true });
}

function onRatioChange() { watchRatio(); reportSize(); }

function reportSize() {
    const rect = canvas.getBoundingClientRect();
    const ratio = window.devicePixelRatio || 1;
    const width = Math.max(1, Math.round(rect.width * ratio));
    const height = Math.max(1, Math.round(rect.height * ratio));
    if (canvas.width !== width) canvas.width = width;
    if (canvas.height !== height) canvas.height = height;
    callbacks.onResize(rect.width, rect.height, ratio);
}

export function size() {
    const rect = canvas.getBoundingClientRect();
    return { width: rect.width, height: rect.height, ratio: window.devicePixelRatio || 1 };
}

export function requestFrame() {
    if (frameRequested) return;
    frameRequested = true;
    requestAnimationFrame(() => {
        frameRequested = false;
        callbacks.onFrame();
    });
}

export function setTitle(title) { if (title) document.title = title; }

// ── Fullscreen (the Fullscreen API on the host element; it needs a recent user gesture) ──────

export function isFullScreen() { return !!(document.fullscreenElement ?? document.webkitFullscreenElement); }

export function setFullScreen(on) {
    try {
        if (on && !isFullScreen()) {
            const target = host === document.body ? document.documentElement : host;
            const request = target.requestFullscreen ?? target.webkitRequestFullscreen;
            request?.call(target)?.catch?.(e => console.warn('[maui-skia] fullscreen refused:', e?.message ?? e));
        } else if (!on && isFullScreen()) {
            const exit = document.exitFullscreen ?? document.webkitExitFullscreen;
            exit?.call(document)?.catch?.(() => { });
        }
    } catch (e) {
        console.warn('[maui-skia] fullscreen failed:', e?.message ?? e);
    }
}

export function setCursor(cursor) { canvas.style.cursor = cursor; }

export function log(message) { console.log(message); }

// ── Splash screen ────────────────────────────────────────────────────────

// Fades out the #maui-splash element (shown by Platform.Maui.Skia.lib.module.js or the page itself) once the frame
// just drawn is on screen, then removes it.
export function hideSplashScreen() {
    const splash = document.getElementById('maui-splash');
    if (!splash || splash.classList.contains('maui-splash-hidden'))
        return;
    requestAnimationFrame(() => requestAnimationFrame(() => {
        splash.classList.add('maui-splash-hidden');
        const remove = () => splash.remove();
        splash.addEventListener('transitionend', remove, { once: true });
        // No transition (reduced motion, or an app style without one): remove it anyway.
        setTimeout(remove, 1000);
    }));
}

// ── Pointer ──────────────────────────────────────────────────────────────

function modifiers(e) {
    return (e.shiftKey ? 1 : 0) | (e.ctrlKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0);
}

function attachPointer() {
    const send = (kind, e) => {
        const r = canvas.getBoundingClientRect();
        const device = e.pointerType === 'touch' ? 1 : e.pointerType === 'pen' ? 2 : 0;
        // Pressed/released report the button that changed; moves report the buttons held.
        const button = kind === 0 || kind === 2
            ? (e.button === 2 ? 2 : e.button === 1 ? 4 : 1)
            : ((e.buttons & 1 ? 1 : 0) | (e.buttons & 2 ? 2 : 0) | (e.buttons & 4 ? 4 : 0));
        return callbacks.onPointer(kind, e.pointerId ?? 1, e.clientX - r.left, e.clientY - r.top, device, button, modifiers(e));
    };
    canvas.addEventListener('pointerdown', e => {
        // Focus the canvas first, so a text field the press focuses can move focus on to the text input.
        if (!isTextInput(document.activeElement)) canvas.focus({ preventScroll: true });
        try { canvas.setPointerCapture(e.pointerId); } catch { /* not capturable */ }
        send(0, e);
        // No compatibility mousedown: it would move focus back to the canvas from the text input a press just focused.
        e.preventDefault();
    });
    canvas.addEventListener('pointermove', e => {
        // Coalesced events would be finer, but one per frame is what the scene uses.
        send(1, e);
    });
    canvas.addEventListener('pointerup', e => { send(2, e); });
    canvas.addEventListener('pointercancel', e => { send(3, e); });
    canvas.addEventListener('pointerleave', e => { if (e.pointerType === 'mouse') send(4, e); });
    canvas.addEventListener('contextmenu', e => e.preventDefault());
    // iOS Safari still sends the compatibility mousedown after a tap (preventDefault on pointerdown doesn't stop it),
    // and its default action focuses the canvas: that blurred the text input the press had just focused, so the
    // keyboard closed as soon as it opened. The pointerdown handler does the focusing.
    canvas.addEventListener('mousedown', e => e.preventDefault());
    canvas.addEventListener('wheel', e => {
        const r = canvas.getBoundingClientRect();
        // Lines and pages become pixels.
        const scale = e.deltaMode === 1 ? 16 : e.deltaMode === 2 ? r.height : 1;
        if (callbacks.onWheel(e.clientX - r.left, e.clientY - r.top, e.deltaX * scale, e.deltaY * scale, modifiers(e), preciseWheel(e)))
            e.preventDefault();
    }, { passive: false });
}

/// A trackpad (pixel deltas, often fractional or small, and both axes) rather than a mouse wheel's notches (whole steps
/// of about 100 or 120, or lines): browsers don't say which, so this guesses, and remembers a trackpad for the rest of
/// its gesture. Only a trackpad's scroll overscrolls; a mistaken guess only costs a wheel notch a slight bounce.
let lastPreciseWheel = 0;
function preciseWheel(e) {
    if (e.deltaMode !== 0) return false;
    const now = performance.now();
    const fractional = !Number.isInteger(e.deltaY) || !Number.isInteger(e.deltaX);
    const small = Math.abs(e.deltaY) < 50 && Math.abs(e.deltaX) < 50 && (e.deltaY !== 0 || e.deltaX !== 0);
    const diagonal = e.deltaX !== 0 && e.deltaY !== 0;
    if (fractional || small || diagonal || now - lastPreciseWheel < 120) {
        lastPreciseWheel = now;
        return true;
    }
    return false;
}

// ── Drags from outside the page ──────────────────────────────────────────
// Files from the desktop, and text or links from another app or page, dragged onto the canvas: as MAUI Web reads them
// (maui-web.js listenExternalDrop). Each dragover asks the app which operation the view under the pointer accepts
// (the call is synchronous, so dragover answers it: the cursor's badge); dragover is always canceled, so a drop
// nothing accepts is refused rather than opened by the browser in place of the app. What was dropped is read on
// drop, when the browser hands it over: the files are kept by id and their bytes read when the app opens one.
const droppedFiles = new Map();
const droppedBytes = new Map();
let nextDroppedFileId = 1;

const carriesData = e => !!e.dataTransfer && [...(e.dataTransfer.types || [])].some(t => t === 'Files' || t.startsWith('text/'));

function attachExternalDrop() {
    const over = e => {
        if (!carriesData(e)) return;
        e.preventDefault();
        const r = canvas.getBoundingClientRect();
        const operation = callbacks.onExternalDragOver(e.clientX - r.left, e.clientY - r.top);
        e.dataTransfer.dropEffect = operation ? 'copy' : 'none';
    };
    canvas.addEventListener('dragenter', over);
    canvas.addEventListener('dragover', over);
    // The canvas has no children, so a dragleave is the drag leaving it (for the page outside it, or a web view over it).
    canvas.addEventListener('dragleave', e => { if (carriesData(e)) callbacks.onExternalDragLeave(); });
    canvas.addEventListener('drop', e => {
        if (!carriesData(e)) return;
        e.preventDefault();
        const files = [...(e.dataTransfer.files || [])].map(f => {
            const id = nextDroppedFileId++;
            droppedFiles.set(id, f);
            return { id, name: f.name, type: f.type || null, size: f.size };
        });
        const text = e.dataTransfer.getData('text/plain') || e.dataTransfer.getData('text/uri-list') || null;
        const r = canvas.getBoundingClientRect();
        callbacks.onExternalDrop(e.clientX - r.left, e.clientY - r.top, JSON.stringify({ text, files }));
    });
}

/// A dropped file's bytes, in two steps: readDroppedFile resolves with the length and parks the bytes, and
/// copyDroppedFile copies them into a .NET buffer of that size. The File stays readable, so a file can be opened again.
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

// ── Keyboard and text ────────────────────────────────────────────────────

function attachKeyboard() {
    const onKey = (down) => (e) => {
        // The input method owns keys while it composes (Enter commits, Escape cancels).
        if (e.isComposing || composing || e.keyCode === 229) return;
        if (callbacks.onKey(down, e.key, e.code || '', modifiers(e), e.repeat)) {
            e.preventDefault();
            e.stopPropagation();
        }
    };
    window.addEventListener('keydown', onKey(true), true);
    window.addEventListener('keyup', onKey(false), true);
    window.addEventListener('blur', () => callbacks.onFocus(false));
    window.addEventListener('focus', () => callbacks.onFocus(true));
}

// The hidden elements that bring up the on-screen keyboard and receive input method, paste and AutoFill text: a
// <textarea> for most fields, and for a login form's fields a username <input> and a password <input> in a <form>,
// which is what the browser's password AutoFill (iOS's QuickType bar, Chrome's suggestions, password managers) looks
// for. `input` is the one the focused field uses.
let textArea = null;
let userInput = null;
let passInput = null;
// The focused field's SkiaTextContentKind: 0 text, 1 username, 2 password, 3 new password.
let contentKind = 0;
// How much of the canvas's bottom the on-screen keyboard covers, as last told to the app.
let keyboardOverlap = 0;
const coarsePointer = matchMedia('(pointer: coarse)');

function hiddenInput(tag, type, autocomplete) {
    const el = document.createElement(tag);
    if (type) el.type = type;
    el.setAttribute('autocomplete', autocomplete);
    el.setAttribute('autocorrect', 'off');
    el.setAttribute('autocapitalize', 'off');
    el.setAttribute('spellcheck', 'false');
    el.setAttribute('aria-hidden', 'true');
    el.tabIndex = -1;
    // Invisible but focusable, and 16px so iOS doesn't zoom into it.
    el.style.cssText = 'position:fixed;left:0;top:0;width:1px;height:20px;opacity:0;padding:0;border:0;margin:0;resize:none;' +
        'font-size:16px;color:transparent;background:transparent;caret-color:transparent;pointer-events:none;z-index:-1;overflow:hidden;white-space:pre;';
    attachTextInput(el);
    return el;
}

function createTextInputs() {
    textArea = hiddenInput('textarea', null, 'off');
    const form = document.createElement('form');
    form.setAttribute('aria-hidden', 'true');
    form.style.cssText = 'position:absolute;left:0;top:0;width:0;height:0;margin:0;padding:0;';
    form.addEventListener('submit', e => e.preventDefault());
    userInput = hiddenInput('input', 'text', 'username');
    passInput = hiddenInput('input', 'password', 'current-password');
    form.append(userInput, passInput);
    host.append(textArea, form);
    input = textArea;
}

function isTextInput(el) { return el !== null && (el === textArea || el === userInput || el === passInput); }

// AutoFill sets a field's whole value at once: input on the form's field that isn't focused (filling a login fills
// both), a replacement, an input event that isn't typing (no inputType), or more than one character at once in a
// password field (which gets no predictions or dictation; pastes come as paste events).
function isAutofill(el, e, text) {
    return el !== input || e.inputType === 'insertReplacementText' || !e.inputType || (el === passInput && text.length > 1);
}

// What the textarea holds: the text before the field's caret, so the on-screen keyboard capitalizes the start of a
// sentence or word, and offers corrections, from the text it can see. A change to it is the keyboard's edit: the
// part that differs is typed (or deleted with Backspace) into the field. The login inputs stay empty instead.
let mirror = '';

function setMirror(text) {
    if (composing || textArea.value === text) {
        mirror = composing ? mirror : text;
        return;
    }
    textArea.value = text;
    textArea.setSelectionRange(text.length, text.length);
    mirror = text;
}

const graphemes = typeof Intl !== 'undefined' && Intl.Segmenter ? new Intl.Segmenter() : null;
const clusterCount = text => graphemes ? [...graphemes.segment(text)].length : [...text].length;

// The keyboard changed the textarea (typing, a correction, a word deleted): Backspace over what it removed from the
// mirror, then type what it put in.
function applyMirrorEdit() {
    const value = textArea.value;
    let same = 0;
    const max = Math.min(value.length, mirror.length);
    while (same < max && value.charCodeAt(same) === mirror.charCodeAt(same)) same++;
    // Don't split a surrogate pair.
    if (same > 0 && same < max && (value.charCodeAt(same - 1) & 0xFC00) === 0xD800) same--;
    const removed = clusterCount(mirror.slice(same));
    const typed = value.slice(same);
    mirror = value;
    for (let i = 0; i < removed; i++) {
        callbacks.onKey(true, 'Backspace', 'Backspace', 0, false);
        callbacks.onKey(false, 'Backspace', 'Backspace', 0, false);
    }
    if (typed) callbacks.onText(typed);
}

function attachTextInput(el) {
    el.addEventListener('compositionstart', () => { composing = true; });
    el.addEventListener('compositionupdate', e => callbacks.onComposition(e.data || '', (e.data || '').length));
    el.addEventListener('compositionend', e => {
        composing = false;
        callbacks.onComposition('', 0);
        if (el === textArea) {
            applyMirrorEdit();
            return;
        }
        if (e.data) callbacks.onText(e.data);
        el.value = '';
    });
    el.addEventListener('input', e => {
        if (composing || e.isComposing) return;
        if (el === textArea) {
            applyMirrorEdit();
            return;
        }
        const text = el.value;
        el.value = '';
        if (!text) return;
        if (el !== textArea && isAutofill(el, e, text))
            callbacks.onAutofill(el === userInput ? 1 : el === input ? contentKind : 2, text);
        else
            callbacks.onText(text);
    });
    el.addEventListener('paste', e => {
        const text = e.clipboardData?.getData('text/plain');
        e.preventDefault();
        if (text) callbacks.onText(text);
    });
    // iOS's form assistant (the arrows over the keyboard) moves between the form's inputs on its own: move the app's
    // focus the same way (Tab or Shift+Tab), and the app puts the keyboard where its focus went.
    el.addEventListener('focus', () => {
        if (el === input || !isTextInput(input)) return;
        const back = (input.compareDocumentPosition(el) & Node.DOCUMENT_POSITION_PRECEDING) ? 1 : 0;
        const handled = callbacks.onKey(true, 'Tab', 'Tab', back, false);
        callbacks.onKey(false, 'Tab', 'Tab', back, false);
        if (!handled && el !== input) input.focus({ preventScroll: true });
    });
}

const inputModes = { 0: 'text', 1: 'numeric', 2: 'decimal', 3: 'tel', 4: 'email', 5: 'url', 6: 'search' };
// MAUI's ReturnType (Default and Done are 'done').
const enterKeyHints = { 2: 'go', 3: 'next', 4: 'search', 5: 'send' };

/// A text field took focus or moved its caret: put the hidden input its kind uses at the caret (so the input method's
/// candidate window lines up) and focus it. On a touch screen it waits at the top until the keyboard is up: where the
/// keyboard will cover it, the browser would pan the whole page to show it; the app scrolls the field into view itself.
export function showTextInput(x, y, height, inputMode, multiline, kind, returnType, capitalize, suggest, before) {
    const next = kind === 1 ? userInput : kind >= 2 ? passInput : textArea;
    if (kind >= 2) passInput.setAttribute('autocomplete', kind === 3 ? 'new-password' : 'current-password');
    contentKind = kind;
    if (next !== input) {
        input.value = '';
        input = next;
    }
    if (input === textArea) {
        // Capitalization and corrections as the field asks; the text before the caret for the keyboard to read.
        textArea.setAttribute('autocapitalize', capitalize);
        textArea.setAttribute('autocorrect', suggest ? 'on' : 'off');
        textArea.setAttribute('spellcheck', suggest ? 'true' : 'false');
        setMirror(before);
    }
    const origin = host === document.body ? { left: 0, top: 0 } : canvas.getBoundingClientRect();
    const waiting = coarsePointer.matches && keyboardOverlap === 0;
    input.style.left = `${Math.round(origin.left + x)}px`;
    input.style.top = `${Math.round(origin.top + (waiting ? 0 : y))}px`;
    input.style.height = `${Math.max(16, Math.round(height))}px`;
    input.inputMode = inputModes[inputMode] || 'text';
    input.enterKeyHint = multiline ? 'enter' : (enterKeyHints[returnType] || 'done');
    if (document.activeElement !== input) input.focus({ preventScroll: true });
}

export function hideTextInput() {
    if (isTextInput(document.activeElement)) {
        document.activeElement.blur();
        canvas.focus({ preventScroll: true });
    }
    input.value = '';
    mirror = textArea.value = '';
}

/// The on-screen keyboard doesn't resize the page (iOS, and Android since Chrome 108): it shrinks the visual viewport
/// over it. While a field is being edited, how much of the canvas's bottom the keyboard covers goes to the app, which
/// lays out above it and scrolls the field into view, as on iOS. When the browser pans the page anyway (iOS does to
/// show a focused input), the page is moved back under the visual viewport.
function watchKeyboard() {
    const viewport = window.visualViewport;
    if (!viewport) return;
    const update = () => {
        const editing = isTextInput(document.activeElement);
        let overlap = 0;
        let pan = 0;
        if (host === document.body) {
            if (window.scrollX || window.scrollY) window.scrollTo(0, 0);
            if (editing) {
                pan = Math.max(0, Math.round(viewport.offsetTop));
                overlap = Math.max(0, document.documentElement.clientHeight - viewport.height);
            }
            document.body.style.transform = pan ? `translateY(${pan}px)` : '';
        } else if (editing) {
            const r = canvas.getBoundingClientRect();
            overlap = Math.min(r.height, Math.max(0, r.bottom - (viewport.offsetTop + viewport.height)));
        }
        overlap = Math.round(overlap);
        if (overlap !== keyboardOverlap) {
            keyboardOverlap = overlap;
            callbacks.onKeyboard(overlap);
        }
    };
    viewport.addEventListener('resize', update);
    viewport.addEventListener('scroll', update);
    window.addEventListener('scroll', update);
    document.addEventListener('focusin', update);
    // After focus has moved on (to another field's input, or the canvas).
    document.addEventListener('focusout', () => setTimeout(update, 0));
}

export function writeClipboard(text) { navigator.clipboard?.writeText(text).catch(() => {}); }

export async function readClipboard() {
    try { return await navigator.clipboard.readText(); } catch { return null; }
}

// ── Assets ───────────────────────────────────────────────────────────────

export async function fetchBytes(url) {
    const response = await fetch(new URL(url, document.baseURI));
    if (!response.ok) return null;
    return new Uint8Array(await response.arrayBuffer());
}

// ── Glyphs the bundled fonts lack ────────────────────────────────────────

let glyphCanvas = null;

/// Draws a grapheme (an emoji, a script the app's fonts lack) with the browser's own fonts, at `px` device pixels,
/// and returns its pixels (RGBA, unpremultiplied) with its metrics in the same pixels.
export function rasterizeText(text, px, weight, italic, color) {
    glyphCanvas ??= new OffscreenCanvas(1, 1);
    const ctx = glyphCanvas.getContext('2d');
    const font = `${italic ? 'italic ' : ''}${weight} ${px}px system-ui, -apple-system, "Segoe UI", "Apple Color Emoji", "Segoe UI Emoji", "Noto Color Emoji", "Noto Sans CJK JP", sans-serif`;
    ctx.font = font;
    const m = ctx.measureText(text);
    const ascent = Math.ceil(m.fontBoundingBoxAscent ?? m.actualBoundingBoxAscent ?? px * 0.8);
    const descent = Math.ceil(m.fontBoundingBoxDescent ?? m.actualBoundingBoxDescent ?? px * 0.25);
    const width = Math.max(1, Math.ceil(Math.max(m.width, m.actualBoundingBoxRight ?? 0)));
    const height = Math.max(1, ascent + descent);
    glyphCanvas.width = width;
    glyphCanvas.height = height;
    ctx.font = font;
    ctx.fillStyle = color;
    ctx.textBaseline = 'alphabetic';
    ctx.fillText(text, 0, ascent);
    const data = ctx.getImageData(0, 0, width, height).data;
    return { width, height, ascent, advance: m.width, data: new Uint8Array(data.buffer) };
}

// ── Platform views over the canvas (WebView, HybridWebView) ─────────────

let nextFrameId = 1;
const frames = new Map();

/// An iframe floating over the canvas; placeFrame moves it to its node every frame.
export function createFrame(hybrid) {
    const id = nextFrameId++;
    const frame = document.createElement('iframe');
    frame.setAttribute('allow', 'clipboard-write; fullscreen');
    frame.style.cssText = 'position:absolute;left:0;top:0;width:0;height:0;border:0;display:none;background:transparent;z-index:1;';
    host.appendChild(frame);
    frames.set(id, { frame, hybrid: null });
    frame.addEventListener('load', () => {
        let url = null;
        try { url = frame.contentWindow.location.href; } catch { /* cross-origin */ }
        callbacks.onFrameLoaded?.(id, url && url !== 'about:srcdoc' ? url : (frame.dataset.url || ''));
    });
    return id;
}

export function placeFrame(id, x, y, width, height, visible, clipX, clipY, clipWidth, clipHeight) {
    const entry = frames.get(id);
    if (!entry) return;
    const style = entry.frame.style;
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

export function removeFrame(id) {
    frames.get(id)?.frame.remove();
    frames.delete(id);
}

export function frameLoadUrl(id, url) {
    const frame = frames.get(id)?.frame;
    if (!frame) return;
    frame.removeAttribute('srcdoc');
    frame.dataset.url = url;
    frame.src = url;
}

export function frameLoadHtml(id, html, baseUrl) {
    const frame = frames.get(id)?.frame;
    if (!frame) return;
    const base = baseUrl ? `<base href="${baseUrl.replace(/"/g, '&quot;')}">` : '';
    frame.dataset.url = '';
    frame.srcdoc = base + html;
}

export function frameNavigate(id, action) {
    const win = frames.get(id)?.frame.contentWindow;
    try {
        if (action === 0) win?.history.back();
        else if (action === 1) win?.history.forward();
        else win?.location.reload();
    } catch { /* cross-origin pages keep their history to themselves */ }
}

export function frameEval(id, script) {
    try {
        const value = frames.get(id)?.frame.contentWindow.eval(script);
        return value === undefined || value === null ? null : String(value);
    } catch { return null; }
}

// A HybridWebView's page is the app's own content, served from this site, so it runs in a same-origin srcdoc
// iframe. Its <script src="_framework/hybridwebview.js"> is pointed at maui-hybridwebview.js, which defines .NET
// MAUI's window.HybridWebView API and talks to the host object below instead of a native web view's channel.
export async function hybridLoad(id, pageUrl, bridgeUrl) {
    const entry = frames.get(id);
    if (!entry) return;
    const frame = entry.frame;
    const hostObject = {
        onMessage: message => callbacks.onHybridMessage(id, message),
        onInvoke: (requestId, body) => callbacks.onHybridInvoke(id, requestId, body),
        pending: new Map(),
        nextId: 1,
    };
    entry.hybrid = hostObject;
    frame.mauiHybridHost = hostObject;
    let html;
    try {
        const response = await fetch(new URL(pageUrl, document.baseURI));
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        html = await response.text();
    } catch (e) {
        console.error(`[maui-skia] HybridWebView couldn't load ${pageUrl}: ${e.message}`);
        frame.srcdoc = '';
        return;
    }
    const absolutePage = new URL(pageUrl, document.baseURI);
    const absoluteBridge = new URL(bridgeUrl, document.baseURI).href;
    const escape = v => v.replace(/&/g, '&amp;').replace(/"/g, '&quot;');
    const head = `<base href="${escape(new URL('.', absolutePage).href)}">`
        + '<script>window.__mauiHybridHost = window.frameElement && window.frameElement.mauiHybridHost;<\/script>';
    html = html.replace(/(["'])[^"']*_framework\/hybridwebview\.js\1/gi, `"${escape(absoluteBridge)}"`);
    html = /<head[^>]*>/i.test(html) ? html.replace(/<head[^>]*>/i, m => m + head) : head + html;
    await new Promise(resolve => {
        frame.addEventListener('load', () => resolve(), { once: true });
        frame.srcdoc = html;
    });
}

export function hybridInvokeResult(id, requestId, json) {
    const hostObject = frames.get(id)?.hybrid;
    const resolve = hostObject?.pending.get(requestId);
    if (resolve) { hostObject.pending.delete(requestId); resolve(json); }
}

export function hybridSendRaw(id, message) {
    const win = frames.get(id)?.frame.contentWindow;
    win?.dispatchEvent(new win.CustomEvent('HybridWebViewMessageReceived', { detail: { message } }));
}

// Matches the native platforms: the script's value as JSON, or null when it throws or has none.
export function hybridEvaluate(id, script) {
    try {
        const value = frames.get(id)?.frame.contentWindow.eval(script);
        return value === undefined ? null : JSON.stringify(value);
    } catch { return null; }
}

export async function hybridInvoke(id, methodName, argsJson) {
    const win = frames.get(id)?.frame.contentWindow;
    const fn = win?.eval(methodName);
    if (typeof fn !== 'function') throw new Error(`${methodName} is not a function in the HybridWebView page.`);
    const result = await fn.apply(win, JSON.parse(argsJson));
    return result === undefined ? null : JSON.stringify(result);
}

// ── Raster fallback ──────────────────────────────────────────────────────

let context2d = null;

/// Copies the damaged part of a frame Skia drew on the CPU (RGBA, premultiplied) onto the canvas: the view holds whole
/// rows y..y+dirtyHeight, and only columns x..x+dirtyWidth of them are copied. The canvas keeps the rest of the last
/// frame (a resize clears it, but a resize also makes the frame whole). The view is only valid during the call.
export function presentRaster(view, width, height, x, y, dirtyWidth, dirtyHeight) {
    context2d ??= canvas.getContext('2d');
    if (canvas.width !== width) canvas.width = width;
    if (canvas.height !== height) canvas.height = height;
    const rows = new ImageData(new Uint8ClampedArray(view.slice().buffer), width, dirtyHeight);
    context2d.putImageData(rows, 0, y, x, 0, dirtyWidth, dirtyHeight);
}

// ── WebGPU (Skia Graphite over Dawn's emdawnwebgpu port) ─────────────────

let gpu = null;

/// Requests a device and configures the canvas for it. Returns the instance, device and queue handles for
/// SKGraphiteDawnBackendContext, or null when the browser can't do WebGPU.
export async function initWebGpu() {
    try {
        if (!navigator.gpu || !module?.WebGPU || typeof module._wgpuCreateInstance !== 'function') return null;
        const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance' });
        if (!adapter) return null;
        const device = await adapter.requestDevice();
        if (!device) return null;
        const context = canvas.getContext('webgpu');
        if (!context) return null;
        const format = navigator.gpu.getPreferredCanvasFormat();
        // RENDER_ATTACHMENT | TEXTURE_BINDING | COPY_SRC | COPY_DST: what Graphite asks of a render target.
        context.configure({ device, format, alphaMode: 'opaque', usage: 0x10 | 0x04 | 0x01 | 0x02 });
        // Imported objects carry the instance as their event parent, or Dawn's WaitAny asserts on the first async wait.
        const instance = module._wgpuCreateInstance(0);
        const queue = module.WebGPU.importJsQueue(device.queue, instance);
        const deviceId = module.WebGPU.importJsDevice(device, instance);
        gpu = { device, context, format, errors: 0 };
        device.lost.then(info => console.warn(`[maui-skia] WebGPU device lost: ${info.message}`));
        // Validation errors the browser raised for our commands. A frame whose command buffer the browser rejects never
        // reaches the canvas, which then shows an empty texture: Safari rejects Graphite's on most frames, which
        // blinks. The renderer reads this count and gives WebGPU up (for WebGL2) when frames keep failing.
        const counted = gpu;
        device.addEventListener('uncapturederror', e => {
            if (++counted.errors <= 3) console.warn(`[maui-skia] WebGPU error: ${e.error?.message ?? e.error}`);
            // The rejected frame may have been the last one asked for (a still page): draw again, so the renderer sees
            // the errors and the host can fall back.
            requestFrame();
        });
        return { instance, device: deviceId, queue, bgra: format === 'bgra8unorm' };
    } catch (e) {
        console.warn('[maui-skia] WebGPU is unavailable:', e);
        return null;
    }
}

/// The canvas texture for this frame, imported for Skia. Release it with releaseTexture after submitting.
export function acquireTexture() {
    return module.WebGPU.importJsTexture(gpu.context.getCurrentTexture());
}

export function releaseTexture(id) { module._wgpuTextureRelease(id); }

/// How many validation errors the WebGPU device has raised so far (see initWebGpu).
export function webGpuErrorCount() { return gpu?.errors ?? 0; }

// ── WebGL2 (Skia Ganesh) ─────────────────────────────────────────────────

let gl = null;

/// Creates a WebGL2 context through Emscripten's GL object and makes it current. Returns the framebuffer to draw
/// into, or null.
export function initWebGl() {
    try {
        const GL = module?.GL;
        if (!GL) return null;
        const handle = GL.createContext(canvas, {
            alpha: 1, depth: 0, stencil: 8, antialias: 0, premultipliedAlpha: 1, preserveDrawingBuffer: 0,
            majorVersion: 2, minorVersion: 0, enableExtensionsByDefault: 1,
        });
        if (!handle) return null;
        GL.makeContextCurrent(handle);
        const ctx = GL.currentContext.GLctx;
        const fbo = ctx.getParameter(ctx.FRAMEBUFFER_BINDING);
        gl = { GL, handle };
        return { fbo: fbo ? fbo.id : 0, stencil: ctx.getParameter(ctx.STENCIL_BITS), samples: 0 };
    } catch (e) {
        console.warn('[maui-skia] WebGL2 is unavailable:', e);
        return null;
    }
}

export function makeGlCurrent() { gl?.GL.makeContextCurrent(gl.handle); }

// ── Timers for the dispatcher ────────────────────────────────────────────

export function setTimer(callback, delay) { return setTimeout(() => callback(), delay); }

export function clearTimer(id) { clearTimeout(id); }

// ── Accessibility ────────────────────────────────────────────────────────
// The canvas is pixels to a screen reader, so .NET sends the scene's accessibility tree and this keeps a transparent
// element per item over the canvas, in reading order and at the item's bounds (so VoiceOver/NVDA outline the right
// place), nested as the tree is: a list holds its items, a dialog its controls. Activating one (a screen reader's
// click) taps the drawn control at its center.

let semanticsLayer = null;
const semanticElements = new Map();

function ensureSemanticsLayer() {
    if (semanticsLayer?.isConnected)
        return semanticsLayer;
    semanticsLayer = document.createElement('div');
    semanticsLayer.id = 'maui-skia-semantics';
    semanticsLayer.style.cssText = 'position:absolute;inset:0;overflow:hidden;pointer-events:none;color:transparent;';
    host.appendChild(semanticsLayer);
    return semanticsLayer;
}

const semanticActivatable = ['button', 'checkbox', 'radio', 'switch', 'tab', 'link', 'textbox', 'menuitem', 'option'];
const semanticAdjustable = ['slider', 'spinbutton'];
// Roles whose name comes from their text: the element's text is the label (a container's text would be its children).
const semanticTextual = ['text', 'heading', 'listitem', 'option'];

function activates(node) {
    return semanticActivatable.includes(node.role) || (node.activates && node.role === 'listitem');
}

function createSemanticElement(node) {
    const el = document.createElement('div');
    el.dataset.role = node.role;
    el.dataset.act = activates(node) ? '1' : '';
    if (node.role !== 'text')
        el.setAttribute('role', node.role);
    if (activates(node)) {
        el.addEventListener('click', e => {
            // A click on an item inside this one (an option in a listbox) is the inner item's.
            if (e.target !== el)
                return;
            e.preventDefault();
            const b = el._bounds;
            callbacks.onSemanticActivate(b.ax + b.w / 2, b.ay + b.h / 2);
        });
    }
    if (semanticAdjustable.includes(node.role)) {
        // Arrow keys reach the drawn control once it has the scene's focus (below); this covers a reader that sends
        // them before focus followed.
        el.addEventListener('keydown', e => {
            const step = { ArrowUp: 'increment', ArrowRight: 'increment', ArrowDown: 'decrement', ArrowLeft: 'decrement' }[e.key];
            if (step && callbacks.onSemanticAction(el._bounds.id, step)) {
                e.preventDefault();
                e.stopPropagation();
            }
        });
    }
    if (activates(node) || semanticAdjustable.includes(node.role)) {
        el.tabIndex = -1;
        // A screen reader moving its focus here moves the scene's keyboard focus too (sliders then take arrow keys).
        el.addEventListener('focus', e => {
            if (e.target === el)
                callbacks.onSemanticAction(el._bounds.id, 'focus');
        });
    }
    return el;
}

function setAttr(el, name, value) {
    if (value === undefined || value === null || value === false) {
        if (el.hasAttribute(name))
            el.removeAttribute(name);
    } else if (el.getAttribute(name) !== String(value)) {
        el.setAttribute(name, String(value));
    }
}

/// `origin` is the parent element's position in the window: children are placed inside their parent's box.
function applySemantics(el, node, origin) {
    el._bounds = node;
    const container = !!node.container;
    el.style.cssText = `position:absolute;left:${node.ax - origin.x}px;top:${node.ay - origin.y}px;width:${node.w}px;height:${node.h}px;` +
        `margin:0;padding:0;overflow:${container ? 'visible' : 'hidden'};white-space:nowrap;font-size:1px;line-height:1px;outline:none;`;
    const textual = semanticTextual.includes(node.role) && !container;
    if (!container) {
        const text = node.role === 'textbox' ? (node.value ?? '') : textual ? node.label : '';
        if (el.textContent !== text)
            el.textContent = text;
    }
    setAttr(el, 'aria-label', textual ? null : node.label || null);
    setAttr(el, 'aria-level', node.role === 'heading' ? node.level || 2 : null);
    setAttr(el, 'aria-description', node.hint);
    setAttr(el, 'aria-placeholder', node.role === 'textbox' ? node.placeholder : null);
    setAttr(el, 'aria-checked', node.checked === undefined ? null : node.checked ? 'true' : 'false');
    setAttr(el, 'aria-selected', node.selected === undefined ? null : node.selected ? 'true' : 'false');
    const ranged = node.role === 'slider' || node.role === 'progressbar' || node.role === 'spinbutton';
    setAttr(el, 'aria-valuetext', ranged ? node.value : null);
    setAttr(el, 'aria-valuenow', ranged && node.fraction !== undefined ? Math.round(node.fraction * 100) : null);
    setAttr(el, 'aria-valuemin', ranged && node.fraction !== undefined ? 0 : null);
    setAttr(el, 'aria-valuemax', ranged && node.fraction !== undefined ? 100 : null);
    setAttr(el, 'aria-haspopup', node.menu ? 'menu' : null);
    setAttr(el, 'aria-disabled', node.disabled ? 'true' : null);
    // "3 of 200": positions count the whole data set, not just the rows that are realized.
    setAttr(el, 'aria-posinset', node.posinset);
    setAttr(el, 'aria-setsize', node.setsize);
    setAttr(el, 'aria-expanded', node.expanded === undefined ? null : node.expanded ? 'true' : 'false');
    setAttr(el, 'aria-modal', node.modal && (node.role === 'dialog' || node.role === 'alertdialog') ? 'true' : null);
    setAttr(el, 'aria-busy', node.busy ? 'true' : null);
    // UI tests find items by the view's AutomationId (Playwright: page.locator('[data-automation-id=...]')).
    setAttr(el, 'data-automation-id', node.automationId);
}

let liveRegions = null;

/// Speaks `text` through a visually hidden aria-live region in the mirror (polite, or assertive to interrupt). The
/// regions are appended after the items, and updateSemantics keeps the items in front of them.
export function announceSemantics(text, assertive) {
    const layer = ensureSemanticsLayer();
    if (!liveRegions?.polite?.isConnected) {
        const region = politeness => {
            const el = document.createElement('div');
            el.setAttribute('aria-live', politeness);
            el.setAttribute('aria-atomic', 'true');
            el.style.cssText = 'position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%);white-space:nowrap;';
            layer.appendChild(el);
            return el;
        };
        liveRegions = { polite: region('polite'), assertive: region('assertive'), toggle: false };
    }
    // Screen readers ignore an unchanged region: vary it so a repeated message is spoken again.
    liveRegions.toggle = !liveRegions.toggle;
    const region = assertive ? liveRegions.assertive : liveRegions.polite;
    region.textContent = liveRegions.toggle ? text : text + ' ';
}

/// Moves DOM focus to the mirror element of item `id` (SetSemanticFocus): the screen reader's cursor follows.
export function focusSemantics(id) {
    const el = semanticElements.get(id);
    if (!el)
        return false;
    if (!el.hasAttribute('tabindex'))
        el.tabIndex = -1;
    el.focus({ preventScroll: true });
    return document.activeElement === el;
}

/// Replaces the mirror with `json`: an array of { id, parent?, container?, role, label, hint?, value?, placeholder?,
/// checked?, selected?, level?, disabled?, fraction?, menu?, activates?, posinset?, setsize?, expanded?, modal?, busy?,
/// x, y, w, h } in reading order, a parent before its items. Elements are kept by id, so a screen reader's place
/// survives updates; an item whose parent changed moves into the new one.
export function updateSemantics(json) {
    const layer = ensureSemanticsLayer();
    const nodes = JSON.parse(json);
    const seen = new Set();
    const placed = new Map(); // parent element -> how many items it holds so far
    for (const node of nodes) {
        node.ax = node.x;
        node.ay = node.y;
        let el = semanticElements.get(node.id);
        if (!el || el.dataset.role !== node.role || el.dataset.act !== (activates(node) ? '1' : '')) {
            const old = el;
            el = createSemanticElement(node);
            // Items of the replaced element move over (they are placed again below, but keep them out of the old one).
            if (old) {
                while (old.firstElementChild)
                    el.appendChild(old.firstElementChild);
                old.remove();
            }
            semanticElements.set(node.id, el);
        }
        const parentEl = (node.parent && seen.has(node.parent) && semanticElements.get(node.parent)) || layer;
        const origin = parentEl === layer ? { x: 0, y: 0 } : { x: parentEl._bounds.ax, y: parentEl._bounds.ay };
        applySemantics(el, node, origin);
        const index = placed.get(parentEl) ?? 0;
        if (el.parentNode !== parentEl || parentEl.children[index] !== el)
            parentEl.insertBefore(el, parentEl.children[index] ?? null);
        placed.set(parentEl, index + 1);
        seen.add(node.id);
    }
    for (const [id, el] of semanticElements) {
        if (!seen.has(id)) {
            // Its items that are still in the tree were moved out above; whatever is left inside goes with it.
            el.remove();
            semanticElements.delete(id);
        }
    }
}

// ---- browser history (Shared/Web/DrawnBrowserHistory.cs) ------------------
// One history entry per step Back can take inside the app (pushed pages, modals, an open popover flyout), each tagged
// with its depth. Entries are added as the app navigates, normally while the user's tap still counts as user
// activation, so browsers don't skip them as a back-button trap. Browser Back lands on a shallower entry and asks .NET
// to go back; in-app back makes the app shallower and history.go() steps back to match. From the root entry, Back
// leaves the page. Forward is ignored: it lands on an entry deeper than the app and steps straight back.
const historyState = { entryDepth: 0, appDepth: 0, settling: false, onBack: null };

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

export function historyInit(onBack) {
    const h = historyState;
    if (h.onBack) { h.onBack = onBack; return; }
    h.onBack = onBack;
    // A fresh load or a reload always starts the app at its root.
    history.replaceState({ ...history.state, mauiDepth: 0 }, '');

    addEventListener('popstate', e => {
        const depth = e.state?.mauiDepth;
        if (typeof depth !== 'number') {
            // An entry that isn't ours (the user edited the URL's hash): adopt it at the app's depth.
            history.replaceState({ ...(e.state ?? {}), mauiDepth: h.appDepth }, '');
            h.entryDepth = h.appDepth;
            return;
        }
        const ours = h.settling;
        h.settling = false;
        h.entryDepth = depth;
        if (!ours && depth < h.appDepth) {
            // Back, or a jump back several entries from the history menu. Count the app at the target depth until
            // .NET reports otherwise, so a second quick Back isn't taken as two.
            const steps = h.appDepth - depth;
            h.appDepth = depth;
            h.onBack?.(steps);
            return;
        }
        // Our own history.go() settled, or Forward onto an entry deeper than the app: line up again.
        historyReconcile();
    });

    // Restored from the back/forward cache: the entries are still ours.
    addEventListener('pageshow', e => {
        if (!e.persisted) return;
        h.entryDepth = Number(history.state?.mauiDepth ?? 0);
        h.settling = false;
        historyReconcile();
    });
}

export function historySync(depth) {
    historyState.appDepth = depth;
    historyReconcile();
}
