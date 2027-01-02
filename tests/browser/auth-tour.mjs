// WebAuthenticator in a published gallery head (SampleWeb or a drawn backend's web head), in headless Chrome. Serves
// the wwwroot on one origin and a fake identity provider on another, then runs one sign-in per case through the
// gallery's ?maui-gallery-auth= hook (samples/SampleGallery/GalleryTour.cs) and checks the [auth] line it logs.
// No npm dependencies (Node 22+).
//
//   dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -p:RunAOTCompilation=false -o artifacts/skia-web
//   node tests/browser/auth-tour.mjs artifacts/skia-web/wwwroot
//
// Cases: a code in the query, a token in the fragment, a provider that sends Cross-Origin-Opener-Policy: same-origin
// (which severs window.opener, as Google's and Microsoft's do), a blocked popup (no user activation), a cancelled
// sign-in (the provider never answers) and redirect mode. Exit code 1 when any case fails.
// CHROME may point at a Chrome/Chromium binary; the default is the macOS install location.

import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, mkdtemp } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const root = process.argv[2];
if (!root) { console.error('usage: node auth-tour.mjs <published wwwroot>'); process.exit(2); }
const chromePath = process.env.CHROME ?? '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
  '.wasm': 'application/wasm', '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.ttf': 'font/ttf', '.txt': 'text/plain',
  '.dat': 'application/octet-stream' };

const app = createServer(async (req, res) => {
  const path = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
  const file = join(root, path.endsWith('/') ? path + 'index.html' : path);
  try {
    const body = await readFile(file);
    res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(body);
  } catch { res.writeHead(404).end(); }
}).listen(0, '127.0.0.1');

// The identity provider: a page that sends the browser back to redirect_uri after a moment, as a provider does once
// the user has signed in. kind=code|fragment|coop|hang.
const provider = createServer((req, res) => {
  const url = new URL(req.url, 'http://x');
  const kind = url.searchParams.get('kind') ?? 'code';
  const redirect = url.searchParams.get('redirect_uri') ?? '';
  const state = url.searchParams.get('state') ?? '';
  const target = kind === 'fragment'
    ? `${redirect}#access_token=tok-123&token_type=bearer&state=${encodeURIComponent(state)}`
    : `${redirect}?code=abc-123&state=${encodeURIComponent(state)}`;
  const headers = { 'content-type': 'text/html' };
  if (kind === 'coop')
    headers['cross-origin-opener-policy'] = 'same-origin';
  const script = kind === 'hang' ? '' : `<script>setTimeout(() => location.replace(${JSON.stringify(target)}), 300)</script>`;
  res.writeHead(200, headers).end(`<!DOCTYPE html><title>Fake identity provider</title><p>Signing in…</p>${script}`);
}).listen(0, 'localhost');

await Promise.all([app, provider].map(server => server.listening ? null : new Promise(r => server.once('listening', r))));
const appUrl = `http://127.0.0.1:${app.address().port}/`;
const providerUrl = kind => `http://localhost:${provider.address().port}/authorize?kind=${kind}`;

const cases = [
  { name: 'popup, code in the query', mode: 'popup', kind: 'code', click: true, expect: /^\[auth\] result: .*code=abc-123.*state=tour/ },
  { name: 'popup, token in the fragment', mode: 'popup', kind: 'fragment', click: true, expect: /^\[auth\] result: .*access_token=tok-123.*state=tour/ },
  { name: 'popup, provider severs the opener (COOP)', mode: 'popup', kind: 'coop', click: true, expect: /^\[auth\] result: .*code=abc-123/ },
  { name: 'popup blocked without a gesture', mode: 'blocked', kind: 'code', click: false, expect: /^\[auth\] failed: \S*WebAuthenticatorPopupBlockedException:/ },
  { name: 'cancelled while the provider waits', mode: 'cancel', kind: 'hang', click: true, expect: /^\[auth\] failed: System\.Threading\.Tasks\.TaskCanceledException:/, popupClosed: true },
  { name: 'redirect mode', mode: 'redirect', kind: 'code', click: false, expect: /^\[auth\] redirect result: .*code=abc-123.*state=tour/ },
];

const sleep = ms => new Promise(r => setTimeout(r, ms));
const profile = await mkdtemp(join(tmpdir(), 'maui-auth-tour-'));
const port = 9300 + Math.floor(Math.random() * 500);
const chrome = spawn(chromePath, ['--headless=new', '--enable-unsafe-webgpu', '--use-angle=metal', '--window-size=1200,800',
  '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows',
  `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, 'about:blank'], { stdio: 'ignore' });

let targets;
for (let i = 0; i < 100 && !targets; i++) {
  await sleep(200);
  try { targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json(); } catch { }
}
if (!targets) { console.error('Chrome did not start'); chrome.kill(); process.exit(1); }
const ws = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
await new Promise(r => ws.onopen = r);
let id = 0;
const pending = new Map();
const listeners = new Set();
ws.onmessage = e => {
  const m = JSON.parse(e.data);
  if (m.id && pending.has(m.id)) { pending.get(m.id)(m.result ?? m.error); pending.delete(m.id); }
  if (m.method === 'Runtime.consoleAPICalled') {
    const text = m.params.args.map(a => a.value ?? a.description ?? '').join(' ');
    for (const l of listeners) l(text);
  }
};
const send = (method, params = {}) => new Promise(r => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
await send('Runtime.enable');
await send('Page.enable');

async function click() {
  // Text in the page's main column: nothing to activate, but it gives the page user activation.
  for (const type of ['mousePressed', 'mouseReleased'])
    await send('Input.dispatchMouseEvent', { type, x: 760, y: 700, button: 'left', clickCount: 1 });
}

async function providerTabs() {
  const list = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
  return list.filter(t => t.type === 'page' && t.url.includes(`localhost:${provider.address().port}`)).length;
}

let failures = 0;
for (const c of cases) {
  const lines = [];
  let ready = false;
  let outcome = null;
  const listener = text => {
    if (!text.startsWith('[auth]'))
      return;
    lines.push(text);
    if (text === '[auth] ready')
      ready = true;
    else if (/^\[auth\] (result|failed|redirect result):/.test(text))
      outcome = text;
  };
  listeners.add(listener);
  const query = `?maui-gallery-auth=${c.mode}&maui-gallery-auth-provider=${encodeURIComponent(providerUrl(c.kind))}`;
  await send('Page.navigate', { url: appUrl + query });

  const started = Date.now();
  let clicked = false;
  while (!outcome && Date.now() - started < 90_000) {
    if (ready && c.click && !clicked) {
      clicked = true;
      await click();
    }
    await sleep(100);
  }
  listeners.delete(listener);

  let ok = !!outcome && c.expect.test(outcome);
  let note = outcome ?? `no outcome (log: ${lines.join(' | ') || 'nothing'})`;
  if (ok && c.popupClosed) {
    await sleep(500);
    const open = await providerTabs();
    if (open > 0) { ok = false; note += ` — but ${open} provider popup(s) still open`; }
  }
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${c.name}: ${note} (${((Date.now() - started) / 1000).toFixed(1)} s)`);
  if (!ok) failures++;
}

chrome.kill();
app.close();
provider.close();
console.log(failures ? `${failures} of ${cases.length} failed` : `all ${cases.length} passed`);
process.exit(failures ? 1 : 0);
