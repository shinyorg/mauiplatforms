// Files and text dragged in from outside the page onto a published drawn backend's web head (Skia, Impeller or
// Maui.Graphics), in headless Chrome: the gallery's Refresh & Swipe page has a drop box that takes them. The drags are
// DragEvents with a DataTransfer carrying a File, dispatched on the canvas inside the page (what the browser sends when
// a file from the desktop is dragged over it). Checks that dragover is always canceled, that its dropEffect is what
// the view under it accepts (copy over the box, none elsewhere), and that the drop reaches the box's Drop with the
// file, whose bytes it reads (OpenReadAsync), or with the text. No npm dependencies (Node 22+).
//
//   dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -p:RunAOTCompilation=false -o artifacts/skia-web
//   node tests/browser/drawn-drop.mjs artifacts/skia-web/wwwroot
//
// Exit code 1 when a check fails. CHROME may point at a Chrome/Chromium binary.

import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, mkdtemp } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const [root] = process.argv.slice(2);
if (!root) { console.error('usage: node drawn-drop.mjs <published wwwroot>'); process.exit(2); }
const chromePath = process.env.CHROME ?? '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
  '.wasm': 'application/wasm', '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.ttf': 'font/ttf', '.txt': 'text/plain',
  '.dat': 'application/octet-stream' };
const server = createServer(async (req, res) => {
  const path = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
  const file = join(root, path.endsWith('/') ? path + 'index.html' : path);
  let body;
  try { body = await readFile(file); } catch { res.writeHead(404).end(); return; }
  res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(body);
}).listen(0);
const base = `http://127.0.0.1:${server.address().port}/`;

const sleep = ms => new Promise(r => setTimeout(r, ms));
const profile = await mkdtemp(join(tmpdir(), 'drawn-drop-'));
const port = 9300 + Math.floor(Math.random() * 500);
const chrome = spawn(chromePath, ['--headless=new', '--enable-unsafe-webgpu', '--use-angle=metal',
  '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows',
  `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, 'about:blank'], { stdio: 'ignore' });

const lines = [];
const problems = [];
let id = 0;
const pending = new Map();
let ws;
const send = (method, params = {}) => new Promise(resolve => { const n = ++id; pending.set(n, resolve); ws.send(JSON.stringify({ id: n, method, params })); });
const check = (ok, what) => { console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) problems.push(what); };
const evaluate = async expression => (await send('Runtime.evaluate', { returnByValue: true, expression })).result.result.value;

// The drop box's center in the viewport, from the semantic DOM (its AutomationId, or its "Drop here" label), once
// it's on screen; null when it isn't.
const boxCenter = () => evaluate(`(() => {
  const e = document.querySelector('[data-automation-id="drop-box"]')
    ?? [...document.querySelectorAll('*')].find(e => e.children.length === 0 && (e.textContent || e.getAttribute('aria-label') || '').trim() === 'Drop here');
  if (!e) return null;
  const r = e.getBoundingClientRect();
  if (r.width <= 0 || r.top < 0 || r.bottom > innerHeight - 60) return null;
  return { x: r.x + r.width / 2, y: r.y + r.height / 2 };
})()`);

// The drop status label's text (data-automation-id="drop-status", or the text that starts with "Dropped").
const status = () => evaluate(`(() => {
  const e = document.querySelector('[data-automation-id="drop-status"]');
  if (e) return (e.textContent || e.getAttribute('aria-label') || '').trim();
  const t = [...document.querySelectorAll('*')].filter(e => e.children.length === 0).map(e => (e.textContent || e.getAttribute('aria-label') || '').trim()).find(t => t.startsWith('Dropped'));
  return t ?? null;
})()`);

// Dispatches drag events at (x, y) on the canvas, carrying a file and/or text. Returns, for each event, whether it was
// canceled and the dropEffect it left.
const drag = (types, x, y, { file, text } = {}) => evaluate(`(() => {
  const canvas = document.querySelector('canvas');
  const data = new DataTransfer();
  // A script-made DataTransfer ignores dropEffect (Chrome keeps it 'none'); record what the page's handler sets.
  let effect = 'none';
  Object.defineProperty(data, 'dropEffect', { get: () => effect, set: v => { effect = v; } });
  ${file ? `data.items.add(new File([${JSON.stringify(file.body)}], ${JSON.stringify(file.name)}, { type: 'text/plain' }));` : ''}
  ${text ? `data.setData('text/plain', ${JSON.stringify(text)});` : ''}
  return ${JSON.stringify(types)}.map(type => {
    const e = new DragEvent(type, { bubbles: true, cancelable: true, clientX: ${x}, clientY: ${y}, dataTransfer: data });
    canvas.dispatchEvent(e);
    return { type, canceled: e.defaultPrevented, effect: data.dropEffect };
  });
})()`);

async function waitFor(predicate, ms = 4000) {
  for (let t = 0; t < ms; t += 100) { if (await predicate()) return true; await sleep(100); }
  return false;
}

try {
  let targets;
  for (let i = 0; i < 100 && !targets; i++) { try { targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json(); } catch { await sleep(100); } }
  ws = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  await new Promise(r => ws.onopen = r);
  ws.onmessage = m => {
    const d = JSON.parse(m.data);
    if (d.id && pending.has(d.id)) { pending.get(d.id)(d); pending.delete(d.id); return; }
    if (d.method === 'Runtime.consoleAPICalled') lines.push(d.params.args.map(a => a.value ?? a.description ?? '').join(' '));
    else if (d.method === 'Runtime.exceptionThrown') lines.push(`exception: ${d.params.exceptionDetails.exception?.description ?? d.params.exceptionDetails.text}`);
  };
  await send('Runtime.enable');
  await send('Page.enable');
  await send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await send('Emulation.setDeviceMetricsOverride', { width: 1280, height: 860, deviceScaleFactor: 1, mobile: false });

  await send('Page.navigate', { url: `${base}?maui-gallery-page=${encodeURIComponent('Refresh & Swipe')}` });
  for (let i = 0; i < 120 && !lines.some(l => /Drawing with|\[maui-/.test(l)); i++) await sleep(250);
  console.log(lines.find(l => /Drawing with/.test(l)) ?? '(no backend line)');
  await sleep(3000);

  // Scroll the page (the mouse wheel over its middle) until the drop box is on screen.
  let box = await boxCenter();
  for (let i = 0; i < 40 && !box; i++) {
    await send('Input.dispatchMouseEvent', { type: 'mouseWheel', x: 640, y: 500, deltaX: 0, deltaY: 200 });
    await sleep(300);
    box = await boxCenter();
  }
  // Let the scroll settle, then read where the box is now.
  await sleep(1500);
  box = await boxCenter();
  check(!!box, 'the drop box is on screen');
  if (box) {
    // Away from the box, nothing takes it: dragover is still canceled (the browser mustn't open the file in place of
    // the app), with no drop effect.
    const away = await drag(['dragenter', 'dragover'], 20, 20, { file: { name: 'notes.txt', body: 'hello' } });
    check(away.every(e => e.canceled && e.effect === 'none'), `away from the box: canceled, dropEffect none (${JSON.stringify(away)})`);
    await drag(['dragleave'], 20, 20, { file: { name: 'notes.txt', body: 'hello' } });

    // Over the box: copy.
    const over = await drag(['dragenter', 'dragover'], box.x, box.y, { file: { name: 'notes.txt', body: 'hello' } });
    check(over.every(e => e.canceled && e.effect === 'copy'), `over the box: canceled, dropEffect copy (${JSON.stringify(over)})`);

    // The drop: the box reads the file's bytes.
    const dropped = await drag(['dragover', 'drop'], box.x, box.y, { file: { name: 'notes.txt', body: 'hello' } });
    check(dropped.at(-1).canceled, 'the drop is canceled (the app took it)');
    check(await waitFor(async () => await status() === 'Dropped files: notes.txt (5 bytes)'), `the box got the file and read 5 bytes (status: ${await status()})`);

    // Text from another app.
    await drag(['dragenter', 'dragover', 'drop'], box.x, box.y, { text: 'Hello from outside' });
    check(await waitFor(async () => await status() === 'Dropped: Hello from outside'), `the box got the text (status: ${await status()})`);

    // A drop away from the box drops nothing.
    await drag(['dragenter', 'dragover', 'drop'], 20, 20, { text: 'Nowhere' });
    await sleep(800);
    check(await status() === 'Dropped: Hello from outside', `a drop away from the box drops nothing (status: ${await status()})`);
  }

  const errors = lines.filter(l => /exception|unhandled/i.test(l));
  check(errors.length === 0, `no exceptions${errors.length ? `: ${errors[0]}` : ''}`);
} finally {
  ws?.close();
  chrome.kill();
  server.close();
}
console.log(problems.length ? `${problems.length} check(s) failed` : 'all checks passed');
process.exit(problems.length ? 1 : 0);
