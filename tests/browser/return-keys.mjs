// Return keys, ReturnCommand and Tab order on the gallery's Controls page ("Sign-in form"), in a published web head:
// the DOM backend (SampleWeb) or a drawn one (Skia, Impeller, Maui.Graphics), in headless Chrome with a mouse and
// keyboard. The email field's return key is Next (Return moves on to the password, past the "Forgot password?"
// button), the password's is Go (Return runs ReturnCommand: "Signed in as ..."). On the DOM backend the fields'
// tabindex comes from WebSemanticProperties and Tab skips the button that is no tab stop.
// No npm dependencies (Node 22+).
//
//   dotnet publish samples/SampleWeb/SampleWeb.csproj -c Release -p:RunAOTCompilation=false -o artifacts/dom-web
//   node tests/browser/return-keys.mjs artifacts/dom-web/wwwroot <screenshot folder>
//
// Exit code 1 when a check fails. CHROME may point at a Chrome/Chromium binary.

import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, writeFile, mkdtemp, mkdir } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const [root, shots = join(tmpdir(), 'return-keys')] = process.argv.slice(2);
if (!root) { console.error('usage: node return-keys.mjs <published wwwroot> [screenshot folder]'); process.exit(2); }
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
const profile = await mkdtemp(join(tmpdir(), 'return-keys-'));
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

async function shot(name) {
  const { result } = await send('Page.captureScreenshot', { format: 'png' });
  await writeFile(join(shots, `${name}.png`), Buffer.from(result.data, 'base64'));
}

const fieldText = id => evaluate(`(() => { const e = document.querySelector('[data-automation-id="${id}"]'); return e?.value ?? e?.getAttribute('aria-valuetext') ?? e?.textContent; })()`);

async function rectOf(id) {
  const { result } = await send('Runtime.evaluate', { returnByValue: true, expression:
    `(() => { const e = document.querySelector('[data-automation-id="${id}"]'); if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x + 30, y: r.y + r.height / 2, top: r.top, bottom: r.bottom }; })()` });
  return result.result.value;
}
const evaluate = async expression => (await send('Runtime.evaluate', { returnByValue: true, expression })).result.result.value;


const key = async (k, code, keyCode, modifiers = 0) => {
  await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', key: k, code, windowsVirtualKeyCode: keyCode, modifiers });
  if (k === 'Enter') await send('Input.dispatchKeyEvent', { type: 'char', text: '\r', key: k, code, windowsVirtualKeyCode: keyCode });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: k, code, windowsVirtualKeyCode: keyCode, modifiers });
  await sleep(400);
};
const click = async (x, y) => {
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', buttons: 1, clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', buttons: 0, clickCount: 1 });
  await sleep(400);
};
// What has the keyboard: the DOM backend's own element, or the drawn backends' hidden input (its enterKeyHint and type).
const active = () => evaluate(`(() => { const e = document.activeElement; if (!e) return null;
  return { id: e.getAttribute('data-automation-id'), hint: e.enterKeyHint || e.getAttribute('enterkeyhint') || '', type: e.type || e.tagName.toLowerCase() }; })()`);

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
  await send('Emulation.setDeviceMetricsOverride', { width: 1100, height: 900, deviceScaleFactor: 1, mobile: false });
  await send('Page.navigate', { url: `${base}?maui-gallery-page=Controls` });
  for (let i = 0; i < 120 && !(await rectOf('signin-user')); i++) await sleep(250);
  await sleep(2000);
  const dom = await evaluate(`document.querySelector('[data-automation-id="signin-user"]')?.tagName === 'INPUT'`);
  console.log(dom ? 'DOM backend' : (lines.find(l => /Drawing with/.test(l)) ?? 'drawn backend'));

  // Bring the form into view: the DOM page scrolls its element in, the drawn page takes the wheel.
  if (dom) await evaluate(`document.querySelector('[data-automation-id="signin-user"]').scrollIntoView({ block: 'center' })`);
  for (let i = 0; i < 40; i++) {
    const r = await rectOf('signin-status');
    if (r && r.bottom < 860 && r.top > 40) break;
    await send('Input.dispatchMouseEvent', { type: 'mouseWheel', x: 500, y: 450, deltaX: 0, deltaY: 300 });
    await sleep(250);
  }
  await sleep(800);
  const user = await rectOf('signin-user');
  check(!!user && user.top > 0 && user.bottom < 900, `the form is on screen (${JSON.stringify(user)})`);
  await click(user.x, user.y);
  let a = await active();
  check(a?.hint === 'next', `the email field's return key is Next (${JSON.stringify(a)})`);
  await send('Input.insertText', { text: 'allan@example.com' });
  await sleep(300);
  await key('Enter', 'Enter', 13);
  a = await active();
  check(a?.hint === 'go' && a?.type === 'password', `Return moved on to the password, past the button (${JSON.stringify(a)})`);
  await send('Input.insertText', { text: 'pw' });
  await sleep(300);
  await key('Enter', 'Enter', 13);
  await sleep(600);
  const status = await fieldText('signin-status');
  check(/Signed in as allan@example\.com/.test(status ?? ''), `Go ran ReturnCommand (${status})`);
  await shot('signed-in');

  if (dom) {
    const tabs = await evaluate(`['signin-user', 'signin-forgot', 'signin-password', 'signin-submit'].map(id => {
      const e = document.querySelector('[data-automation-id="' + id + '"]'); const f = e?.matches('button, input') ? e : e?.querySelector('button, input');
      return f?.getAttribute('tabindex'); })`);
    check(JSON.stringify(tabs) === JSON.stringify(['1', '-1', '2', '3']), `tabindex from WebSemanticProperties (${JSON.stringify(tabs)})`);
    await click(user.x, user.y);
    await key('Tab', 'Tab', 9);
    a = await active();
    check(a?.type === 'password', `Tab goes from the email to the password, skipping the button (${JSON.stringify(a)})`);
  }

  const errors = lines.filter(l => /exception|\[Drawn\]/i.test(l));
  check(errors.length === 0, `no exceptions${errors.length ? `: ${errors[0]}` : ''}`);
} finally {
  ws?.close();
  chrome.kill();
  server.close();
}
console.log(problems.length ? `${problems.length} failed` : 'all passed');
process.exit(problems.length ? 1 : 0);
