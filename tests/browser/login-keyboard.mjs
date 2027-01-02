// Login fields and the on-screen keyboard in a published drawn backend's web head (Skia, Impeller, Maui.Graphics),
// in headless Chrome emulating a phone (touch, coarse pointer). On the gallery's "Accessibility conformance" page:
// the password field focuses a hidden <input type=password autocomplete=current-password> and the field before it
// one with autocomplete=username (what password AutoFill looks for), other fields keep the <textarea>; typing still
// goes in; an AutoFill of the form (both inputs filled at once) lands in the username field beside the focused
// password field; and when a stand-in visual viewport shrinks as a keyboard would, the focused field scrolls above it.
// No npm dependencies (Node 22+).
//
//   dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -p:RunAOTCompilation=false -o artifacts/skia-web
//   node tests/browser/login-keyboard.mjs artifacts/skia-web/wwwroot <screenshot folder>
//
// Exit code 1 when a check fails. CHROME may point at a Chrome/Chromium binary.

import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, writeFile, mkdtemp, mkdir } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const [root, shots = join(tmpdir(), 'login-keyboard')] = process.argv.slice(2);
if (!root) { console.error('usage: node login-keyboard.mjs <published wwwroot> [screenshot folder]'); process.exit(2); }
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
const profile = await mkdtemp(join(tmpdir(), 'login-keyboard-'));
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
const tap = async (x, y) => {
  await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] });
  await sleep(60);
  await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  await sleep(400);
};
const active = () => evaluate(`(() => { const e = document.activeElement; return e ? e.tagName.toLowerCase() + (e.type ? ':' + e.type : '') + ':' + (e.getAttribute('autocomplete') || '') : null; })()`);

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
  await send('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2, mobile: true });
  await send('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
  await send('Emulation.setEmitTouchEventsForMouse', { enabled: true, configuration: 'mobile' });
  // A stand-in visual viewport the test can shrink, as an on-screen keyboard does.
  await send('Page.addScriptToEvaluateOnNewDocument', { source: `(() => {
    const vv = new EventTarget(); let keyboard = 0;
    for (const [k, get] of Object.entries({ width: () => innerWidth, height: () => innerHeight - keyboard, offsetTop: () => 0, offsetLeft: () => 0, pageTop: () => 0, pageLeft: () => 0, scale: () => 1 }))
      Object.defineProperty(vv, k, { get });
    Object.defineProperty(window, 'visualViewport', { value: vv, configurable: true });
    window.__keyboard = h => { keyboard = h; vv.dispatchEvent(new Event('resize')); };
  })()` });

  await send('Page.navigate', { url: `${base}?maui-gallery-page=${encodeURIComponent('Accessibility conformance')}` });
  for (let i = 0; i < 120 && !lines.some(l => /Drawing with|\[maui-/.test(l)); i++) await sleep(250);
  await sleep(4000);
  console.log(lines.find(l => /Drawing with/.test(l)) ?? '(no backend line)');
  console.log('coarse pointer:', await evaluate(`matchMedia('(pointer: coarse)').matches`));
  await shot('page');

  let user = await rectOf('conf-entry'), pass = await rectOf('conf-password');
  check(!!user && !!pass, `fields found: entry ${JSON.stringify(user)} password ${JSON.stringify(pass)}`);

  await tap(pass.x, pass.y);
  check(await active() === 'input:password:current-password', `password field focuses the password input (${await active()})`);
  await tap(user.x, user.y);
  check(await active() === 'input:text:username', `the field before it focuses the username input (${await active()})`);
  const search = await rectOf('conf-entry-placeholder');
  await tap(search.x, search.y);
  check(await active() === 'textarea:textarea:off', `an ordinary field keeps the textarea (${await active()})`);

  // Typing still goes in a character at a time, in the textarea and in the password input.
  await send('Input.insertText', { text: 'abc' });
  await sleep(1200);
  await shot('typed');
  const typed = await fieldText('conf-entry-placeholder');
  check(/abc/.test(typed ?? ''), `typing reaches an ordinary field (${typed})`);
  // The textarea holds the text before the caret, so the keyboard can capitalize and correct; its edits reach the field.
  const area = await evaluate(`(() => { const t = document.querySelector('textarea'); return { value: t.value, cap: t.getAttribute('autocapitalize'), correct: t.getAttribute('autocorrect') }; })()`);
  check(area.value === 'abc' && area.cap === 'sentences' && area.correct === 'on', `the textarea holds the text before the caret, capitalizes sentences (${JSON.stringify(area)})`);
  const keyboardEdit = (value, inputType) => evaluate(`(() => { const t = document.querySelector('textarea'); t.value = ${JSON.stringify(value)}; t.dispatchEvent(new InputEvent('input', { inputType: '${inputType}', bubbles: true })); })()`);
  await keyboardEdit('Abd x', 'insertReplacementText');
  await sleep(1200);
  const corrected = await fieldText('conf-entry-placeholder');
  check(corrected === 'Abd x', `a keyboard correction replaces the word in the field (${corrected})`);
  await keyboardEdit('Ab', 'deleteContentBackward');
  await sleep(1200);
  const deleted = await fieldText('conf-entry-placeholder');
  check(deleted === 'Ab', `a keyboard deletion deletes in the field (${deleted})`);
  await tap(user.x, user.y);
  await send('Input.insertText', { text: 'x' });
  await sleep(1200);
  const typedUser = await fieldText('conf-entry');
  check(/x/.test(typedUser ?? ''), `typing reaches the username field (${typedUser})`);

  // AutoFill from the password field: Safari fills the form's username and password inputs.
  await tap(pass.x, pass.y);
  await evaluate(`(() => { const [u, p] = document.querySelectorAll('form input'); u.value = 'allan@example.com'; u.dispatchEvent(new Event('input', { bubbles: true })); p.value = 'hunter22'; p.dispatchEvent(new Event('input', { bubbles: true })); })()`);
  await sleep(500);
  const entryText = await evaluate(`(() => { const e = document.querySelector('[data-automation-id="conf-entry"]'); return e?.value ?? e?.getAttribute('aria-valuetext') ?? e?.textContent; })()`);
  check(/allan@example\.com/.test(entryText ?? ''), `the username field got the filled username (${entryText})`);
  const passHtml = await evaluate(`document.querySelector('[data-automation-id="conf-password"]')?.outerHTML.slice(0, 300)`);
  console.log('password node:', passHtml);
  await shot('filled');

  // The keyboard comes up over the password field: the app scrolls it above the keyboard.
  const keyboard = 380;
  pass = await rectOf('conf-password');
  console.log(`password field before keyboard: ${Math.round(pass.top)}..${Math.round(pass.bottom)}, keyboard top ${844 - keyboard}`);
  await evaluate(`window.__keyboard(${keyboard})`);
  await sleep(800);
  pass = await rectOf('conf-password');
  check(pass.bottom <= 844 - keyboard, `password field above the keyboard after it opens (${Math.round(pass.top)}..${Math.round(pass.bottom)})`);
  await shot('keyboard');
  await evaluate(`window.__keyboard(0)`);
  await sleep(500);

  const errors = lines.filter(l => /exception|\[Drawn\]|\[skia\].*error/i.test(l));
  check(errors.length === 0, `no exceptions${errors.length ? `: ${errors[0]}` : ''}`);
} finally {
  ws?.close();
  chrome.kill();
  server.close();
}
console.log(problems.length ? `${problems.length} failed` : 'all passed');
process.exit(problems.length ? 1 : 0);
