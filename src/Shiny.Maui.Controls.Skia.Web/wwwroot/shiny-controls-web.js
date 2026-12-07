// Browser sources for Shiny.Maui.Controls.Web: document-level keys for keyboard shortcuts, and
// window-level file drop. Both listen on the document so they work wherever focus or the pointer is.

// ---- keyboard shortcuts ---------------------------------------------------

let keyListener = null;

function textInputFocused() {
    const a = document.activeElement;
    return !!a && (a.isContentEditable || a.tagName === 'TEXTAREA' || a.tagName === 'SELECT'
        || (a.tagName === 'INPUT' && !/^(button|checkbox|radio|range|color|file|submit|reset|image)$/.test(a.type)));
}

// callback(key, code, flags) returns true to swallow the key.
// flags: 1 ctrl, 2 shift, 4 alt, 8 meta, 16 repeat, 32 text input focused, 64 AltGraph, 128 key up.
export function listenKeys(callback) {
    stopKeys();
    const handler = e => {
        if (e.isComposing || e.keyCode === 229) return;
        const flags = (e.ctrlKey ? 1 : 0) | (e.shiftKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0)
            | (e.repeat ? 16 : 0) | (textInputFocused() ? 32 : 0)
            | (e.getModifierState && e.getModifierState('AltGraph') ? 64 : 0) | (e.type === 'keyup' ? 128 : 0);
        if (callback(e.key ?? '', e.code ?? '', flags)) { e.preventDefault(); e.stopPropagation(); }
    };
    document.addEventListener('keydown', handler, true);
    document.addEventListener('keyup', handler, true);
    keyListener = handler;
}

export function stopKeys() {
    if (!keyListener) return;
    document.removeEventListener('keydown', keyListener, true);
    document.removeEventListener('keyup', keyListener, true);
    keyListener = null;
}

// ---- file drop -------------------------------------------------------------

const droppedFiles = new Map();
let nextFileId = 1;
let dropListeners = null;

function hasFiles(e) {
    return !!e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('Files');
}

// callback(kind, x, y): kind is 'enter' | 'over' | 'leave' | 'drop'. Files are only known on drop;
// takeDroppedFiles() then returns them (with ids to read them by). accept() says whether to show the
// copy cursor.
let lastDrop = '[]';

export function takeDroppedFiles() {
    const files = lastDrop;
    lastDrop = '[]';
    return files;
}

export function listenDrop(callback, accept) {
    stopDrop();
    let depth = 0;
    const enter = e => {
        if (!hasFiles(e)) return;
        e.preventDefault();
        if (depth++ === 0) callback('enter', e.clientX, e.clientY);
    };
    const over = e => {
        if (!hasFiles(e)) return;
        e.preventDefault();
        e.dataTransfer.dropEffect = accept() ? 'copy' : 'none';
        callback('over', e.clientX, e.clientY);
    };
    const leave = e => {
        if (!hasFiles(e)) return;
        if (--depth <= 0) { depth = 0; callback('leave', 0, 0); }
    };
    const drop = e => {
        if (!hasFiles(e)) return;
        e.preventDefault();
        depth = 0;
        const files = Array.from(e.dataTransfer.files || []).map(f => {
            const id = nextFileId++;
            droppedFiles.set(id, f);
            return { id, name: f.name, size: f.size };
        });
        lastDrop = JSON.stringify(files);
        callback('drop', e.clientX, e.clientY);
    };
    document.addEventListener('dragenter', enter, true);
    document.addEventListener('dragover', over, true);
    document.addEventListener('dragleave', leave, true);
    document.addEventListener('drop', drop, true);
    dropListeners = { enter, over, leave, drop };
}

export function stopDrop() {
    if (!dropListeners) return;
    document.removeEventListener('dragenter', dropListeners.enter, true);
    document.removeEventListener('dragover', dropListeners.over, true);
    document.removeEventListener('dragleave', dropListeners.leave, true);
    document.removeEventListener('drop', dropListeners.drop, true);
    dropListeners = null;
}

// A dropped file's bytes, read in two steps (as the camera module does): readFile resolves with the
// length and parks the bytes, copyFile copies them into a .NET buffer of that size. The File itself
// stays readable for as long as the page keeps it, so a file can be opened more than once.
const readBuffers = new Map();

export async function readFile(id) {
    const file = droppedFiles.get(id);
    if (!file) throw new Error('The dropped file is no longer available.');
    const bytes = new Uint8Array(await file.arrayBuffer());
    readBuffers.set(id, bytes);
    return bytes.length;
}

export function copyFile(id, view) {
    const bytes = readBuffers.get(id);
    readBuffers.delete(id);
    if (bytes) view.set(bytes);
}
