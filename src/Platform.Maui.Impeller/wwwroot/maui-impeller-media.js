// Video for Platform.Maui.Impeller's browser host: <video> elements as decoders whose frames Skia draws inside the scene.
// Loaded on first use (apps without media never fetch it). Every export is bound by Interop/SkiaMediaJs.cs through
// [JSImport]; keep them in sync.
//
// A player's <video> is parked in the DOM (1x1, transparent, not display:none, so it keeps decoding and presenting
// frames). requestVideoFrameCallback marks the player dirty and tells .NET a frame exists; .NET then pulls the frame
// while drawing, into whatever the renderer can sample:
//   WebGPU: copyExternalImageToTexture into a per-player GPUTexture, imported into Dawn (Skia Graphite wraps it)
//   WebGL2: texImage2D into a GL texture registered in Emscripten's GL table (Skia Ganesh wraps it)
//   CPU:    drawImage onto an OffscreenCanvas at the size it's shown, getImageData, copied into a .NET buffer
// Cross-origin media without CORS headers can't be read; such a player reopens without crossOrigin and is shown as
// the <video> itself, placed over the canvas (placeVideo).

// The same URL the backend imported maui-impeller-web.js with (its content version, "?v=...", is this module's too), so this
// is the one instance of it rather than a second copy with no host.
const { getHost, getModule, getGpuDevice, getGl } = await import('./maui-impeller-web.js' + new URL(import.meta.url).search);

let onEvent = null;

// Event kinds: 0..14 match SkiaMediaEventKind; FRAME and READABLE are the source's own.
const E = {
    opened: 0, duration: 1, size: 2, playing: 3, paused: 4, buffering: 5, ended: 6, blocked: 7, progress: 8,
    error: 9, pip: 10, remotePlay: 11, remotePause: 12, remoteStop: 13, remoteSeek: 14, frame: 100, readable: 101,
};

export async function init(api) {
    const exports = await api.getAssemblyExports('Platform.Maui.Impeller.dll');
    onEvent = exports.Microsoft.Maui.Platform.Impeller.Web.Interop.ImpellerMediaExports.OnMediaEvent;
}

let parking = null;

function park() {
    if (!parking?.isConnected) {
        parking = document.createElement('div');
        parking.dataset.mauiSkiaMedia = '';
        parking.style.cssText = 'position:fixed;left:0;top:0;width:1px;height:1px;overflow:hidden;opacity:0;pointer-events:none;z-index:-1;';
        document.body.appendChild(parking);
    }
    return parking;
}

const players = new Map();
let nextId = 1;

function send(p, kind, value, text) { onEvent?.(p.id, kind, value ?? 0, text ?? null); }

export function createPlayer() {
    const id = nextId++;
    const video = document.createElement('video');
    video.playsInline = true;
    video.preload = 'auto';
    video.disableRemotePlayback = true;
    video.style.cssText = 'position:absolute;left:0;top:0;width:1px;height:1px;display:block;object-fit:contain;background:#000;';
    park().appendChild(video);
    const p = {
        id, video, dirty: false, readable: true, url: null, corsRetried: false, objectUrl: null,
        tex: null, texHandle: 0, glTex: null, glId: 0, w: 0, h: 0, cpu: null,
        wakeLock: null, keepScreenOn: false, overlay: false,
    };
    players.set(id, p);

    const duration = () => Number.isFinite(video.duration) ? video.duration : 0;
    const frame = () => { p.dirty = true; send(p, E.frame); };
    video.addEventListener('loadedmetadata', () => send(p, E.opened, duration()));
    video.addEventListener('durationchange', () => send(p, E.duration, duration()));
    video.addEventListener('resize', () => { send(p, E.size); frame(); });
    video.addEventListener('loadeddata', frame);
    video.addEventListener('seeked', frame);
    video.addEventListener('playing', () => { send(p, E.playing); syncWakeLock(p); startPolling(p); });
    video.addEventListener('pause', () => { if (!video.ended) send(p, E.paused); syncWakeLock(p); });
    video.addEventListener('waiting', () => send(p, E.buffering));
    video.addEventListener('ended', () => { send(p, E.ended); syncWakeLock(p); });
    video.addEventListener('progress', () => send(p, E.progress, buffered(video)));
    video.addEventListener('error', () => onError(p));
    video.addEventListener('enterpictureinpicture', () => send(p, E.pip, 1));
    video.addEventListener('leavepictureinpicture', () => send(p, E.pip, 0));

    // Presented frames only: none while paused (except after a seek), so a paused video costs no redraws.
    if ('requestVideoFrameCallback' in video) {
        const arm = () => { p.rvfc = video.requestVideoFrameCallback(() => { if (players.has(id)) { frame(); arm(); } }); };
        arm();
    }
    return id;
}

// Without requestVideoFrameCallback (older Firefox): poll once per animation frame while playing.
function startPolling(p) {
    if ('requestVideoFrameCallback' in p.video || p.polling) return;
    p.polling = true;
    const tick = () => {
        if (!players.has(p.id) || p.video.paused || p.video.ended) { p.polling = false; return; }
        p.dirty = true;
        send(p, E.frame);
        requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
}

function buffered(video) {
    const d = video.duration;
    if (!Number.isFinite(d) || d <= 0 || video.buffered.length === 0) return 0;
    return Math.min(1, video.buffered.end(video.buffered.length - 1) / d);
}

function isCrossOrigin(url) {
    try {
        const u = new URL(url, document.baseURI);
        return (u.protocol === 'http:' || u.protocol === 'https:') && u.origin !== location.origin;
    } catch { return false; }
}

function setReadable(p, readable) {
    if (p.readable === readable) return;
    p.readable = readable;
    if (!readable) console.log(`[maui-impeller] video falls back to an overlay: ${p.url} can't be read (no CORS headers)`);
    send(p, E.readable, readable ? 1 : 0);
}

function onError(p) {
    const v = p.video;
    // A cross-origin source without CORS headers fails when asked for with crossOrigin: play it unreadable instead.
    if (v.crossOrigin && !p.corsRetried && p.url && isCrossOrigin(p.url)) {
        p.corsRetried = true;
        v.removeAttribute('crossorigin');
        setReadable(p, false);
        v.src = p.url;
        v.load();
        return;
    }
    send(p, E.error, v.error?.code ?? 0, errorMessage(v));
}

function errorMessage(video) {
    const e = video.error;
    if (!e) return 'Playback failed';
    const kind = ['', 'aborted', 'network error', 'decode error', 'source not supported'][e.code] ?? 'error';
    return e.message ? `Media ${kind}: ${e.message}` : `Media ${kind}`;
}

function revokeObjectUrl(p) {
    if (p.objectUrl) { URL.revokeObjectURL(p.objectUrl); p.objectUrl = null; }
}

export function setSource(id, url) {
    const p = players.get(id);
    if (!p) return;
    const v = p.video;
    revokeObjectUrl(p);
    p.url = url || null;
    p.corsRetried = false;
    p.dirty = false;
    setReadable(p, true);
    if (url && isCrossOrigin(url)) v.crossOrigin = 'anonymous';
    else v.removeAttribute('crossorigin');
    if (url) v.src = url;
    else v.removeAttribute('src');
    v.load();
}

export function setBytesSource(id, bytes, mime) {
    const p = players.get(id);
    if (!p) return;
    // The MemoryView is only valid during the call: slice() copies it out of the wasm heap.
    const url = URL.createObjectURL(new Blob([bytes.slice()], mime ? { type: mime } : undefined));
    setSource(id, url);
    p.objectUrl = url;
}

export function play(id) {
    const p = players.get(id);
    // play() rejects when the autoplay policy wants a user gesture first: report it, the transport bar offers play again.
    p?.video.play()?.catch(err => send(p, err?.name === 'NotAllowedError' ? E.blocked : E.paused));
}

export function pause(id) { players.get(id)?.video.pause(); }

export function stop(id) {
    const v = players.get(id)?.video;
    if (!v) return;
    v.pause();
    if (v.readyState > 0) v.currentTime = 0;
}

export function seek(id, seconds) {
    const v = players.get(id)?.video;
    if (!v || !Number.isFinite(seconds)) return;
    const d = v.duration;
    v.currentTime = Number.isFinite(d) ? Math.max(0, Math.min(d, seconds)) : Math.max(0, seconds);
}

export function currentTime(id) { return players.get(id)?.video.currentTime || 0; }
export function videoWidth(id) { return players.get(id)?.video.videoWidth || 0; }
export function videoHeight(id) { return players.get(id)?.video.videoHeight || 0; }
export function setVolume(id, volume) { const v = players.get(id)?.video; if (v) v.volume = Math.max(0, Math.min(1, volume)); }
export function setMuted(id, muted) { const v = players.get(id)?.video; if (v) { v.muted = !!muted; v.defaultMuted = !!muted; } }
export function setRate(id, rate) { const v = players.get(id)?.video; if (v && rate > 0) v.playbackRate = rate; }
export function setLoop(id, loop) { const v = players.get(id)?.video; if (v) v.loop = !!loop; }

// ── Frames into Skia ─────────────────────────────────────────────────────

const hasFrame = v => v.readyState >= 2 && v.videoWidth > 0 && v.videoHeight > 0;

/// The player's frame as a Dawn texture handle for Graphite, copied only when a new frame was presented.
/// 0: no frame yet. -1: the frame can't be read (the player switched to an overlay).
export function frameToDawn(id) {
    const p = players.get(id);
    const device = getGpuDevice();
    const module = getModule();
    if (!p || !device || !p.readable) return p?.readable === false ? -1 : 0;
    const v = p.video;
    if (!hasFrame(v)) return p.texHandle;
    const w = v.videoWidth, h = v.videoHeight;
    if (!p.tex || p.w !== w || p.h !== h) {
        releaseDawn(p);
        // COPY_DST | TEXTURE_BINDING | RENDER_ATTACHMENT (copyExternalImageToTexture needs it) | COPY_SRC.
        p.tex = device.createTexture({ size: [w, h], format: 'rgba8unorm', usage: 0x02 | 0x04 | 0x10 | 0x01 });
        p.texHandle = module.WebGPU.importJsTexture(p.tex);
        p.w = w; p.h = h;
        p.dirty = true;
    }
    if (p.dirty) {
        try {
            device.queue.copyExternalImageToTexture({ source: v }, { texture: p.tex, premultipliedAlpha: true }, [w, h]);
            p.dirty = false;
        } catch (e) {
            if (e?.name === 'SecurityError') { setReadable(p, false); return -1; }
            console.warn('[maui-impeller] video frame copy failed:', e);
        }
    }
    return p.texHandle;
}

function releaseDawn(p) {
    // Graphite holds its own reference to a texture it still samples; this drops the import's.
    if (p.texHandle) getModule()?._wgpuTextureRelease(p.texHandle);
    p.tex = null;
    p.texHandle = 0;
}

/// The player's frame as a GL texture name (in Emscripten's GL table) for Ganesh. 0: no frame. -1: unreadable.
export function frameToGl(id) {
    const p = players.get(id);
    const gl = getGl();
    if (!p || !gl || !p.readable) return p?.readable === false ? -1 : 0;
    const v = p.video;
    if (!hasFrame(v)) return p.glId;
    const GL = gl.GL;
    const ctx = GL.currentContext?.GLctx;
    if (!ctx) return 0;
    const w = v.videoWidth, h = v.videoHeight;
    if (!p.glTex) {
        p.glTex = ctx.createTexture();
        p.glId = GL.getNewId(GL.textures);
        p.glTex.name = p.glId;
        GL.textures[p.glId] = p.glTex;
        p.dirty = true;
    }
    if (p.dirty || p.w !== w || p.h !== h) {
        try {
            ctx.bindTexture(ctx.TEXTURE_2D, p.glTex);
            // Skia leaves unpack state of its own; a DOM upload wants the defaults.
            ctx.bindBuffer(ctx.PIXEL_UNPACK_BUFFER, null);
            ctx.pixelStorei(ctx.UNPACK_FLIP_Y_WEBGL, false);
            ctx.pixelStorei(ctx.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
            ctx.pixelStorei(ctx.UNPACK_ALIGNMENT, 4);
            ctx.pixelStorei(ctx.UNPACK_ROW_LENGTH, 0);
            ctx.pixelStorei(ctx.UNPACK_SKIP_ROWS, 0);
            ctx.pixelStorei(ctx.UNPACK_SKIP_PIXELS, 0);
            ctx.texImage2D(ctx.TEXTURE_2D, 0, ctx.RGBA8, w, h, 0, ctx.RGBA, ctx.UNSIGNED_BYTE, v);
            ctx.texParameteri(ctx.TEXTURE_2D, ctx.TEXTURE_MIN_FILTER, ctx.LINEAR);
            ctx.texParameteri(ctx.TEXTURE_2D, ctx.TEXTURE_MAG_FILTER, ctx.LINEAR);
            ctx.texParameteri(ctx.TEXTURE_2D, ctx.TEXTURE_WRAP_S, ctx.CLAMP_TO_EDGE);
            ctx.texParameteri(ctx.TEXTURE_2D, ctx.TEXTURE_WRAP_T, ctx.CLAMP_TO_EDGE);
            p.w = w; p.h = h;
            p.dirty = false;
        } catch (e) {
            if (e?.name === 'SecurityError') { setReadable(p, false); return -1; }
            console.warn('[maui-impeller] video frame upload failed:', e);
        }
    }
    return p.glId;
}

/// Width and height of the texture frameToGl / frameToDawn last filled.
export function frameWidth(id) { return players.get(id)?.w || 0; }
export function frameHeight(id) { return players.get(id)?.h || 0; }

/// The frame scaled to width x height, RGBA (unpremultiplied), copied into `view`. False: no frame (or unreadable).
export function frameToPixels(id, view, width, height) {
    const p = players.get(id);
    if (!p || !p.readable || !hasFrame(p.video)) return false;
    p.cpu ??= new OffscreenCanvas(width, height);
    if (p.cpu.width !== width) p.cpu.width = width;
    if (p.cpu.height !== height) p.cpu.height = height;
    const ctx = p.cpu.getContext('2d', { willReadFrequently: true });
    try {
        ctx.drawImage(p.video, 0, 0, width, height);
        const data = ctx.getImageData(0, 0, width, height).data;
        // .NET's MemoryView takes a Uint8Array (getImageData gives a Uint8ClampedArray over the same bytes).
        view.set(new Uint8Array(data.buffer, data.byteOffset, data.byteLength));
        return true;
    } catch (e) {
        if (e?.name === 'SecurityError') setReadable(p, false);
        else if (!p.cpuWarned) { p.cpuWarned = true; console.warn('[maui-impeller] video frame read failed:', e); }
        return false;
    }
}

// ── Overlay fallback (unreadable sources) ────────────────────────────────

/// Shows the <video> itself over the canvas at (x, y, width, height) CSS pixels, clipped to the clip rect, or parks it.
export function placeVideo(id, x, y, width, height, visible, clipX, clipY, clipWidth, clipHeight, fit, mirror) {
    const p = players.get(id);
    if (!p) return;
    const v = p.video;
    if (!visible) {
        if (p.overlay) {
            park().appendChild(v);
            v.style.cssText = 'position:absolute;left:0;top:0;width:1px;height:1px;display:block;object-fit:contain;background:#000;';
            p.overlay = false;
        }
        return;
    }
    const host = getHost() || document.body;
    if (v.parentElement !== host) host.appendChild(v);
    p.overlay = true;
    const top = Math.max(0, clipY - y), left = Math.max(0, clipX - x);
    const bottom = Math.max(0, (y + height) - (clipY + clipHeight)), right = Math.max(0, (x + width) - (clipX + clipWidth));
    v.style.cssText = `position:absolute;left:${x}px;top:${y}px;width:${width}px;height:${height}px;display:block;z-index:1;pointer-events:none;background:#000;`
        + `object-fit:${fit};${mirror ? 'transform:scaleX(-1);' : ''}${top || left || bottom || right ? `clip-path:inset(${top}px ${right}px ${bottom}px ${left}px);` : ''}`;
}

// ── Picture-in-picture, wake lock, Media Session ─────────────────────────

export function supportsPictureInPicture() { return !!document.pictureInPictureEnabled; }

export async function enterPictureInPicture(id) {
    const v = players.get(id)?.video;
    if (!v || !document.pictureInPictureEnabled || v.disablePictureInPicture) return false;
    try { await v.requestPictureInPicture(); return true; } catch { return false; }
}

export async function exitPictureInPicture(id) {
    const v = players.get(id)?.video;
    if (v && document.pictureInPictureElement === v) {
        try { await document.exitPictureInPicture(); } catch { }
    }
}

export function setKeepScreenOn(id, on) {
    const p = players.get(id);
    if (!p) return;
    p.keepScreenOn = !!on;
    syncWakeLock(p);
}

async function syncWakeLock(p) {
    if (!('wakeLock' in navigator)) return;
    const v = p.video;
    const want = p.keepScreenOn && !v.paused && !v.ended && players.has(p.id);
    if (want && !p.wakeLock) {
        try {
            p.wakeLock = await navigator.wakeLock.request('screen');
            p.wakeLock.addEventListener('release', () => { p.wakeLock = null; });
        } catch { p.wakeLock = null; }
    } else if (!want && p.wakeLock) {
        const lock = p.wakeLock;
        p.wakeLock = null;
        try { await lock.release(); } catch { }
    }
}

export function supportsMediaSession() { return 'mediaSession' in navigator; }

let sessionOwner = 0;

export function setMediaSession(id, enabled, title, artist, album, artwork) {
    if (!('mediaSession' in navigator)) return;
    const session = navigator.mediaSession;
    const actions = ['play', 'pause', 'stop', 'seekto'];
    if (!enabled) {
        if (sessionOwner !== id) return;
        sessionOwner = 0;
        session.metadata = null;
        for (const a of actions) { try { session.setActionHandler(a, null); } catch { } }
        return;
    }
    const p = players.get(id);
    if (!p) return;
    sessionOwner = id;
    session.metadata = new MediaMetadata({ title: title ?? '', artist: artist ?? '', album: album ?? '', artwork: artwork ? [{ src: artwork }] : [] });
    const handlers = {
        play: () => send(p, E.remotePlay),
        pause: () => send(p, E.remotePause),
        stop: () => send(p, E.remoteStop),
        seekto: d => { if (Number.isFinite(d.seekTime)) { p.video.currentTime = d.seekTime; send(p, E.remoteSeek, d.seekTime); } },
    };
    for (const a of actions) { try { session.setActionHandler(a, handlers[a]); } catch { } }
}

export function disposePlayer(id) {
    const p = players.get(id);
    if (!p) return;
    players.delete(id);
    if (sessionOwner === id) setMediaSession(id, false);
    p.keepScreenOn = false;
    p.wakeLock?.release().catch(() => { });
    p.wakeLock = null;
    releaseDawn(p);
    if (p.glTex) {
        const gl = getGl();
        try { gl?.GL.currentContext?.GLctx.deleteTexture(p.glTex); } catch { }
        if (gl) gl.GL.textures[p.glId] = null;
        p.glTex = null;
    }
    revokeObjectUrl(p);
    stopRecorder(p);
    p.stream?.getTracks().forEach(t => t.stop());
    p.stream = null;
    p.audio?.getTracks().forEach(t => t.stop());
    p.audio = null;
    const v = p.video;
    v.pause();
    v.srcObject = null;
    v.removeAttribute('src');
    v.load();
    v.remove();
}

// ── Cameras (getUserMedia) ───────────────────────────────────────────────
// A camera is a player whose <video> shows a MediaStream: the same frame pump draws its preview.

export async function cameraPermission(audio) {
    try {
        const stream = await navigator.mediaDevices.getUserMedia({ video: true, audio: !!audio });
        stream.getTracks().forEach(t => t.stop());
        return true;
    } catch { return false; }
}

/// Video inputs as JSON [{ id, label }] (labels are empty until the user has granted access).
export async function cameraList() {
    const devices = await navigator.mediaDevices.enumerateDevices();
    return JSON.stringify(devices.filter(d => d.kind === 'videoinput').map(d => ({ id: d.deviceId, label: d.label })));
}

/// Opens a camera into a new player. JSON { id, facingMode, zoomMin, zoomMax, torch, width, height }.
export async function cameraOpen(deviceId, facingMode) {
    const video = deviceId ? { deviceId: { exact: deviceId } } : facingMode ? { facingMode: { ideal: facingMode } } : true;
    const stream = await navigator.mediaDevices.getUserMedia({ video, audio: false });
    const id = createPlayer();
    const p = players.get(id);
    p.stream = stream;
    p.video.muted = true;
    p.video.srcObject = stream;
    await p.video.play().catch(() => { });
    const track = stream.getVideoTracks()[0];
    const caps = track?.getCapabilities?.() ?? {};
    const settings = track?.getSettings?.() ?? {};
    track?.addEventListener('ended', () => send(p, E.error, 0, 'The camera stopped.'));
    return JSON.stringify({
        id, facingMode: settings.facingMode ?? '', zoomMin: caps.zoom?.min ?? 1, zoomMax: caps.zoom?.max ?? 1, torch: !!caps.torch,
        width: settings.width ?? p.video.videoWidth, height: settings.height ?? p.video.videoHeight,
    });
}

/// The current frame's luminance for frame analyzers, drawn at width x height (the browser averages when it scales
/// down) into `view` as 8-bit grey: (77 R + 150 G + 29 B) / 256. Never mirrored (the preview mirrors when it draws).
export function cameraLuma(id, view, width, height) {
    const p = players.get(id);
    if (!p || !hasFrame(p.video) || width <= 0 || height <= 0) return false;
    p.luma ??= new OffscreenCanvas(width, height);
    if (p.luma.width !== width) p.luma.width = width;
    if (p.luma.height !== height) p.luma.height = height;
    const ctx = p.luma.getContext('2d', { willReadFrequently: true });
    try {
        ctx.drawImage(p.video, 0, 0, width, height);
        const d = ctx.getImageData(0, 0, width, height).data;
        const out = new Uint8Array(width * height);
        for (let i = 0, j = 0; i < out.length; i++, j += 4)
            out[i] = (77 * d[j] + 150 * d[j + 1] + 29 * d[j + 2]) >> 8;
        view.set(out);
        return true;
    } catch (e) {
        if (!p.lumaWarned) { p.lumaWarned = true; console.warn('[maui-impeller] camera luminance read failed:', e); }
        return false;
    }
}

export async function cameraZoom(id, zoom) {
    const track = players.get(id)?.stream?.getVideoTracks()[0];
    if (track) await track.applyConstraints({ advanced: [{ zoom }] });
}

export async function cameraTorch(id, on) {
    const track = players.get(id)?.stream?.getVideoTracks()[0];
    if (track) await track.applyConstraints({ advanced: [{ torch: !!on }] });
}

const buffers = new Map();
let nextBuffer = 1;

function keep(bytes) {
    const id = nextBuffer++;
    buffers.set(id, bytes);
    return id;
}

/// Copies a kept buffer into `view` (sized from the length the producer reported) and forgets it.
export function takeBuffer(id, view) {
    const bytes = buffers.get(id);
    buffers.delete(id);
    if (bytes) view.set(bytes);
}

/// A JPEG of the current frame at the camera's resolution. JSON { buffer, length, width, height }.
export async function cameraCapture(id, quality) {
    const p = players.get(id);
    if (!p || !hasFrame(p.video)) throw new Error('The camera has no picture yet.');
    const w = p.video.videoWidth, h = p.video.videoHeight;
    const canvas = new OffscreenCanvas(w, h);
    canvas.getContext('2d').drawImage(p.video, 0, 0, w, h);
    const blob = await canvas.convertToBlob({ type: 'image/jpeg', quality });
    const bytes = new Uint8Array(await blob.arrayBuffer());
    return JSON.stringify({ buffer: keep(bytes), length: bytes.length, width: w, height: h });
}

export async function recordStart(id, audio) {
    const p = players.get(id);
    if (!p?.stream) throw new Error('The camera is not open.');
    stopRecorder(p);
    const tracks = [...p.stream.getVideoTracks()];
    if (audio) {
        p.audio = await navigator.mediaDevices.getUserMedia({ audio: true });
        tracks.push(...p.audio.getAudioTracks());
    }
    const types = ['video/mp4;codecs=avc1', 'video/webm;codecs=vp9,opus', 'video/webm;codecs=vp8,opus', 'video/webm', 'video/mp4'];
    const mimeType = types.find(t => MediaRecorder.isTypeSupported(t));
    const recorder = new MediaRecorder(new MediaStream(tracks), mimeType ? { mimeType } : undefined);
    const chunks = [];
    recorder.addEventListener('dataavailable', e => { if (e.data.size) chunks.push(e.data); });
    p.recorder = { recorder, chunks, started: performance.now() };
    recorder.start(1000);
}

/// Stops recording. JSON { buffer, length, mime, durationMs }.
export async function recordStop(id) {
    const p = players.get(id);
    const r = p?.recorder;
    if (!r) throw new Error('Not recording.');
    p.recorder = null;
    await new Promise(resolve => { r.recorder.addEventListener('stop', resolve, { once: true }); r.recorder.stop(); });
    p.audio?.getTracks().forEach(t => t.stop());
    p.audio = null;
    const mime = (r.recorder.mimeType || 'video/webm').split(';')[0];
    const bytes = new Uint8Array(await new Blob(r.chunks, { type: mime }).arrayBuffer());
    return JSON.stringify({ buffer: keep(bytes), length: bytes.length, mime, durationMs: performance.now() - r.started });
}

function stopRecorder(p) {
    const r = p.recorder;
    p.recorder = null;
    if (r && r.recorder.state !== 'inactive') { try { r.recorder.stop(); } catch { } }
}
