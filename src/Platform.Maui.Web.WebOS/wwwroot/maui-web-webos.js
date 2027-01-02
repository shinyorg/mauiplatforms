// LG webOS TV remote for Platform.Maui.Web (the DOM backend).
//
// The Magic Remote's pointer is a mouse, which the backend already handles. This adds what a TV remote has beyond it:
//   - arrows move focus to the nearest focusable element that way (spatial navigation), after the focused element has
//     had the key: a slider still takes left and right, a text field its caret, a picker up and down;
//   - OK (Enter) presses the focused element, where the browser wouldn't (check boxes, switches, radio buttons);
//   - Back closes the top dialog, menu or popup (what Escape closes), else goes back in the app (MAUI's browser
//     history: pushed pages, modals, an open flyout), else leaves the app for the TV's home screen;
//   - the colour and media keys are passed to .NET (WebOSRemote.KeyPressed).
//
// Started by Platform.Maui.Web.WebOS.lib.module.js before .NET loads, and imported by .NET (Interop/WebOSJs.cs) for
// the key listener and Exit. Written for the web engines of webOS 22 and later (Chromium 87+).

const KEY_BACK = 461;
const NAMED_KEYS = {
    403: 'Red', 404: 'Green', 405: 'Yellow', 406: 'Blue',
    415: 'Play', 19: 'Pause', 413: 'Stop', 412: 'Rewind', 417: 'FastForward',
    427: 'ChannelUp', 428: 'ChannelDown', 457: 'Info',
};
const KEY_NAMES = {
    ColorF0Red: 'Red', ColorF1Green: 'Green', ColorF2Yellow: 'Yellow', ColorF3Blue: 'Blue',
    MediaPlay: 'Play', MediaPause: 'Pause', MediaPlayPause: 'PlayPause', MediaStop: 'Stop',
    MediaRewind: 'Rewind', MediaFastForward: 'FastForward', ChannelUp: 'ChannelUp', ChannelDown: 'ChannelDown', Info: 'Info',
};
const DIRECTIONS = { ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right',
    Up: 'up', Down: 'down', Left: 'left', Right: 'right' };
const DIRECTION_CODES = { 37: 'left', 38: 'up', 39: 'right', 40: 'down' };

const FOCUSABLE = 'a[href], area[href], button, input, select, textarea, iframe, summary, [tabindex], [contenteditable]';
const TEXT_TYPES = ['', 'text', 'search', 'url', 'tel', 'email', 'password', 'number', 'date', 'time', 'datetime-local', 'month', 'week'];

// Shared by every copy of this module: the initializer's import and .NET's may resolve to different URLs.
const shared = globalThis.__mauiWebOS || (globalThis.__mauiWebOS = { installed: false, keyListener: null });

/** True in a webOS app (the TV's web app manager, or its simulator). */
export function isWebOS() {
    return typeof window !== 'undefined' && (!!window.PalmSystem || /Web0S|webOS/.test(navigator.userAgent));
}

/** .NET's listener for the colour and media keys: (name) => handled. */
export function setKeyListener(listener) { shared.keyListener = listener; }

/** The focus ring's colour (a CSS colour; empty hides the ring) and width in pixels (WebOSRemote.SetFocusRingAsync). */
export function setFocusRing(color, width) {
    const root = document.documentElement;
    root.classList.toggle('maui-webos-no-ring', !color);
    if (color) root.style.setProperty('--maui-webos-focus', color);
    root.style.setProperty('--maui-webos-focus-width', `${width}px`);
}

/** Leaves the app for the TV's home screen (what Back does from the app's first page). */
export function exit() {
    if (window.PalmSystem && typeof window.PalmSystem.platformBack === 'function')
        window.PalmSystem.platformBack();
    else
        window.close();
}

export function install() {
    if (shared.installed || typeof document === 'undefined') return;
    shared.installed = true;
    document.documentElement.classList.add('maui-webos');
    addStyles();
    // Bubbling phase on window: the focused element, and the backend's own key handling, see each key first.
    window.addEventListener('keydown', onKeyDown);
}

function onKeyDown(e) {
    const code = e.keyCode;
    if (code === KEY_BACK || e.key === 'GoBack' || e.key === 'BrowserBack') {
        e.preventDefault();
        back();
        return;
    }

    const named = NAMED_KEYS[code] || KEY_NAMES[e.key];
    if (named) {
        if (shared.keyListener && shared.keyListener(named)) e.preventDefault();
        return;
    }

    if (e.defaultPrevented || e.altKey || e.ctrlKey || e.metaKey) return;

    const direction = DIRECTIONS[e.key] || DIRECTION_CODES[code];
    if (direction) {
        const focused = activeElement();
        if (focused && keepsArrow(focused, direction)) return;
        if (moveFocus(direction)) e.preventDefault();
        return;
    }

    if (e.key === 'Enter' || code === 13) {
        const focused = activeElement();
        if (focused && pressesOnEnter(focused)) {
            e.preventDefault();
            focused.click();
        }
    }
}

// ---- Back ------------------------------------------------------------------------------------------------------

function back() {
    // A modal dialog (DisplayAlert, DisplayActionSheet, DisplayPromptAsync): its cancel, as Escape would.
    const dialogs = document.querySelectorAll('dialog[open]');
    if (dialogs.length > 0) {
        const dialog = dialogs[dialogs.length - 1];
        if (dialog.dispatchEvent(new Event('cancel', { cancelable: true })) && dialog.open)
            dialog.close();
        return;
    }

    // A menu, popup or flyout that closes on Escape.
    const target = activeElement() || document.body;
    const escape = new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', keyCode: 27, bubbles: true, cancelable: true });
    if (!target.dispatchEvent(escape)) return;

    // MAUI's browser history: one entry per step back inside the app.
    const state = history.state;
    if (state && Number(state.mauiDepth) > 0) {
        history.back();
        return;
    }
    exit();
}

// ---- Focus -----------------------------------------------------------------------------------------------------

function activeElement() {
    let el = document.activeElement;
    while (el && el.shadowRoot && el.shadowRoot.activeElement) el = el.shadowRoot.activeElement;
    return el && el !== document.body && el !== document.documentElement ? el : null;
}

// The keys the focused element uses itself.
function keepsArrow(el, direction) {
    const horizontal = direction === 'left' || direction === 'right';
    if (el.isContentEditable) return true;
    const tag = el.tagName;
    if (tag === 'TEXTAREA') return !atEdge(el, direction);
    if (tag === 'SELECT') return !horizontal;
    if (tag === 'INPUT') {
        const type = (el.getAttribute('type') || '').toLowerCase();
        if (type === 'range') return horizontal;
        if (TEXT_TYPES.indexOf(type) >= 0) return horizontal && !atEdge(el, direction);
    }
    const role = el.getAttribute('role');
    if (role === 'slider' || role === 'spinbutton') return horizontal;
    return false;
}

// A text field keeps left and right until its caret is at that end (no selection).
function atEdge(el, direction) {
    let start, end;
    try { start = el.selectionStart; end = el.selectionEnd; } catch (_) { return true; }
    if (start === null || start === undefined) return true;
    if (start !== end) return false;
    const length = (el.value || '').length;
    if (direction === 'left') return start === 0;
    if (direction === 'right') return end === length;
    // A multi-line field keeps up and down until its caret is on the first or last line.
    if (direction === 'up') return el.value.lastIndexOf('\n', start - 1) < 0;
    return el.value.indexOf('\n', end) < 0;
}

// OK presses what the browser doesn't on Enter: check boxes, radio buttons, and elements given a role to act like one.
function pressesOnEnter(el) {
    const tag = el.tagName;
    if (tag === 'BUTTON' || tag === 'A' || tag === 'TEXTAREA' || tag === 'SELECT' || el.isContentEditable) return false;
    if (tag === 'INPUT') {
        const type = (el.getAttribute('type') || '').toLowerCase();
        return type === 'checkbox' || type === 'radio';
    }
    const role = el.getAttribute('role');
    return role === 'button' || role === 'tab' || role === 'switch' || role === 'checkbox' || role === 'radio'
        || role === 'menuitem' || role === 'option' || role === 'link' || role === 'listitem';
}

function focusable(el) {
    if (el.disabled || el.tabIndex < 0 || el.closest('[inert], [aria-hidden="true"]')) return false;
    if (el.tagName === 'INPUT' && (el.getAttribute('type') || '').toLowerCase() === 'hidden') return false;
    if (el.getClientRects().length === 0) return false;
    const style = getComputedStyle(el);
    return style.visibility !== 'hidden' && style.pointerEvents !== 'none';
}

// Where focus can go: inside the top modal dialog if one is open, else the whole page.
function scope() {
    const dialogs = document.querySelectorAll('dialog[open], [aria-modal="true"]');
    return dialogs.length > 0 ? dialogs[dialogs.length - 1] : document;
}

function candidates() {
    return Array.prototype.filter.call(scope().querySelectorAll(FOCUSABLE), focusable);
}

/**
 * Moves focus to the nearest focusable element in a direction ('up', 'down', 'left', 'right'), as Android's focus
 * finder does: elements in line with the focused one (overlapping it across the direction) first, nearest first;
 * else the nearest by distance weighted towards the direction. An element counts as beyond the focused one when its
 * centre is past the focused one's far edge. With nothing focused, the first element on screen takes focus.
 * Returns true when focus moved.
 */
export function moveFocus(direction) {
    const all = candidates();
    if (all.length === 0) return false;
    const from = activeElement();
    if (!from || all.indexOf(from) < 0) return focusElement(firstOnScreen(all));

    // Reversing a move goes back to where focus came from (Down then Up returns to the same card), as TV focus engines do.
    const last = shared.lastMove;
    if (last && last.to === from && last.direction === OPPOSITE[direction] && all.indexOf(last.from) >= 0 && last.from.isConnected)
        return moved(from, last.from, direction);

    const a = from.getBoundingClientRect();
    let best = null, bestInLine = false, bestScore = Infinity;
    all.filter(el => el !== from && !from.contains(el) && !el.contains(from)).forEach(el => {
        const score = directionalScore(a, el.getBoundingClientRect(), direction);
        if (!score) return;
        const better = score.inLine && !bestInLine
            || score.inLine === bestInLine && score.distance < bestScore;
        if (better) { best = el; bestInLine = score.inLine; bestScore = score.distance; }
    });
    return best ? moved(from, best, direction) : false;
}

const OPPOSITE = { up: 'down', down: 'up', left: 'right', right: 'left' };

function moved(from, to, direction) {
    const ok = focusElement(to);
    shared.lastMove = ok ? { from, to, direction } : null;
    return ok;
}

function directionalScore(from, to, direction) {
    const cx = to.left + to.width / 2, cy = to.top + to.height / 2;
    let gap, offset;
    switch (direction) {
        case 'right':
            if (cx <= from.right - 1) return null;
            gap = to.left - from.right; offset = apart(from.top, from.bottom, to.top, to.bottom); break;
        case 'left':
            if (cx >= from.left + 1) return null;
            gap = from.left - to.right; offset = apart(from.top, from.bottom, to.top, to.bottom); break;
        case 'down':
            if (cy <= from.bottom - 1) return null;
            gap = to.top - from.bottom; offset = apart(from.left, from.right, to.left, to.right); break;
        default:
            if (cy >= from.top + 1) return null;
            gap = from.top - to.bottom; offset = apart(from.left, from.right, to.left, to.right); break;
    }
    const major = Math.max(0, gap);
    return offset <= 0 ? { inLine: true, distance: major } : { inLine: false, distance: 13 * major * major + offset * offset };
}

// How far apart two ranges are (0 or less when they overlap).
function apart(a0, a1, b0, b1) { return Math.max(a0, b0) - Math.min(a1, b1); }

function firstOnScreen(all) {
    const onScreen = all.filter(el => {
        const r = el.getBoundingClientRect();
        return r.bottom > 0 && r.right > 0 && r.top < innerHeight && r.left < innerWidth;
    });
    const list = onScreen.length > 0 ? onScreen : all;
    return list.reduce((best, el) => {
        const r = el.getBoundingClientRect(), b = best.getBoundingClientRect();
        return r.top < b.top - 1 || Math.abs(r.top - b.top) <= 1 && r.left < b.left ? el : best;
    });
}

function focusElement(el) {
    if (!el) return false;
    el.focus({ preventScroll: true });
    el.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    return document.activeElement === el || el.contains(document.activeElement);
}

const RING = 'outline: var(--maui-webos-focus-width, 4px) solid var(--maui-webos-focus, #4c8dff); outline-offset: 3px;';

// A focus ring that reads from across a room, on :focus rather than :focus-visible: on a TV every focus comes from the
// remote (the browser only shows :focus-visible after a key press, not for the focus an app sets when a page opens).
// Low specificity, so an app's own :focus rules win. Dialogs are desktop-sized in Platform.Maui.Web: zoomed for a TV.
// Scroll views get their own compositor layer: otherwise a TV engine repaints everything in one on every scroll (it
// only gives a scroller a layer itself when that costs no LCD text), which on a TV's GPU takes hundreds of ms.
function addStyles() {
    if (document.getElementById('maui-webos-styles')) return;
    const style = document.createElement('style');
    style.id = 'maui-webos-styles';
    style.textContent = `
.maui-webos :focus { ${RING} }
.maui-webos.maui-webos-no-ring :focus { outline: none; }
.maui-webos .maui-dialog { zoom: var(--maui-webos-dialog-zoom, 1.75); }
.maui-webos .maui-scroll { will-change: transform; }`;
    document.head.appendChild(style);
}
