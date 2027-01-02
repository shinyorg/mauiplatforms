// Drives the gallery's "Drawn Control" page (a DrawnView written once on Platform.Maui.Drawn) in a published drawn
// backend's web head, in headless Chrome, with real input: a press and drag around the knob, the mouse wheel over it,
// and Tab then the arrow, Home and End keys. Checks the [drawn-knob] lines the page logs, and saves screenshots of the
// page and of the Shiny pages the drawn layer now serves (Frosted Glass, Staggered Grid, Carousel Gallery, Virtualized
// Grid, Gantt). No npm dependencies (Node 22+).
//
//   dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -p:RunAOTCompilation=false -o artifacts/skia-web
//   node tests/browser/drawn-controls.mjs artifacts/skia-web/wwwroot <screenshot folder>
//
// The knob's position comes from the semantic DOM (data-automation-id="DrawnKnob") where the head has one; otherwise
// from KNOB_X / KNOB_Y. Exit code 1 when a check fails. CHROME may point at a Chrome/Chromium binary.

import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, writeFile, mkdtemp, mkdir } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const [root, shots = join(tmpdir(), 'drawn-controls')] = process.argv.slice(2);
if (!root) { console.error('usage: node drawn-controls.mjs <published wwwroot> [screenshot folder]'); process.exit(2); }
await mkdir(shots, { recursive: true });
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
const profile = await mkdtemp(join(tmpdir(), 'drawn-controls-'));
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
const knobLines = () => lines.filter(l => l.startsWith('[drawn-knob]'));
const lastValue = () => { const m = /value (\d+)/.exec(knobLines().at(-1) ?? ''); return m ? Number(m[1]) : null; };

async function open(page) {
  lines.length = 0;
  await send('Page.navigate', { url: `${base}?maui-gallery-page=${encodeURIComponent(page)}` });
  // Startup, then the gallery opens the page a second after it starts.
  for (let i = 0; i < 120 && !lines.some(l => /Drawing with|\[maui-/.test(l)); i++) await sleep(250);
  await sleep(4000);
}

async function shot(name) {
  const { result } = await send('Page.captureScreenshot', { format: 'png' });
  await writeFile(join(shots, `${name}.png`), Buffer.from(result.data, 'base64'));
}

async function knobCentre() {
  if (process.env.KNOB_X && process.env.KNOB_Y) return { x: Number(process.env.KNOB_X), y: Number(process.env.KNOB_Y) };
  const { result } = await send('Runtime.evaluate', { returnByValue: true, expression:
    `(() => { const e = document.querySelector('[data-automation-id="DrawnKnob"]'); if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2, w: r.width }; })()` });
  return result.result.value;
}

const mouse = (type, x, y, extra = {}) => send('Input.dispatchMouseEvent', { type, x, y, button: 'left', buttons: type === 'mouseReleased' ? 0 : 1, clickCount: 1, ...extra });
const key = (k, code = k, keyCode = 0) => Promise.all([
  send('Input.dispatchKeyEvent', { type: 'rawKeyDown', key: k, code, windowsVirtualKeyCode: keyCode }),
  send('Input.dispatchKeyEvent', { type: 'keyUp', key: k, code, windowsVirtualKeyCode: keyCode }),
]);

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
  await send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await send('Emulation.setDeviceMetricsOverride', { width: 1280, height: 860, deviceScaleFactor: 1, mobile: false });

  // ── The DrawnView ──────────────────────────────────────────────────────
  await open('Drawn Control');
  console.log(lines.find(l => /Drawing with/.test(l)) ?? '(no backend line)');
  await shot('drawn-control');
  const c = await knobCentre();
  check(!!c, `knob found${c ? ` at ${Math.round(c.x)},${Math.round(c.y)}` : ''}`);
  if (c) {
    // Press on the left of the track (about 9 o'clock) and drag over the top to 3 o'clock.
    const r = 60;
    await mouse('mouseMoved', c.x - r, c.y, { buttons: 0 });
    await mouse('mousePressed', c.x - r, c.y);
    for (let a = 180; a <= 360; a += 15) {
      const rad = a * Math.PI / 180;
      await mouse('mouseMoved', c.x + Math.cos(rad) * r, c.y + Math.sin(rad) * r);
      await sleep(16);
    }
    await mouse('mouseReleased', c.x + r, c.y);
    await sleep(500);
    const dragged = lastValue();
    check(dragged !== null && dragged >= 75 && dragged <= 90, `drag around the knob sets ~83 (got ${dragged})`);
    await shot('drawn-control-dragged');

    await send('Input.dispatchMouseEvent', { type: 'mouseWheel', x: c.x, y: c.y, deltaX: 0, deltaY: -120 });
    await sleep(500);
    const wheeled = lastValue();
    check(wheeled !== null && wheeled !== dragged, `the wheel changes the value (${dragged} -> ${wheeled})`);

    // The press focused the knob: the keys go to it.
    await key('Home', 'Home', 36);
    await sleep(300);
    check(lastValue() === 0, `Home sets 0 (got ${lastValue()})`);
    await key('ArrowUp', 'ArrowUp', 38);
    await key('ArrowUp', 'ArrowUp', 38);
    await sleep(300);
    check(lastValue() === 2, `ArrowUp twice sets 2 (got ${lastValue()})`);
    await key('End', 'End', 35);
    await sleep(300);
    check(lastValue() === 100, `End sets 100 (got ${lastValue()})`);
    check(/focused True/.test(knobLines().at(-1) ?? ''), 'the knob has the keyboard focus');
    await shot('drawn-control-keys');
  }
  const errors = lines.filter(l => /exception|\[Drawn\]/i.test(l));
  check(errors.length === 0, `no exceptions or [Drawn] reports${errors.length ? `: ${errors[0]}` : ''}`);

  // ── The Shiny controls on the layer ────────────────────────────────────
  for (const page of ['Frosted Glass', 'Staggered Grid', 'Carousel Gallery', 'Virtualized Grid', 'Gantt']) {
    await open(page);
    await shot(page.toLowerCase().replaceAll(' ', '-'));
    const bad = lines.filter(l => /exception|\[Drawn\]|No drawn renderer/i.test(l));
    check(bad.length === 0, `${page} opens without errors${bad.length ? `: ${bad[0].slice(0, 200)}` : ''}`);
  }
} finally {
  chrome.kill();
  server.close();
}
console.log(`screenshots in ${shots}`);
process.exit(problems.length ? 1 : 0);
