// Browser Back and Forward in a published drawn backend's web head (Skia, Impeller or Maui.Graphics), in headless
// Chrome: pushes pages on the gallery's Navigation page with real clicks, then goes Back and Forward the way the
// browser's buttons do (Page.navigateToHistoryEntry). Back pops a page; Forward is ignored (the app stays put and
// the page steps back to the entry that matches it); in-app back removes the entry. No npm dependencies (Node 22+).
//
//   dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -p:RunAOTCompilation=false -o artifacts/skia-web
//   node tests/browser/drawn-back.mjs artifacts/skia-web/wwwroot
//
// Exit code 1 when a check fails. CHROME may point at a Chrome/Chromium binary.

import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, mkdtemp } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const [root] = process.argv.slice(2);
if (!root) { console.error('usage: node drawn-back.mjs <published wwwroot>'); process.exit(2); }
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
const profile = await mkdtemp(join(tmpdir(), 'drawn-back-'));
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

// The depth the page shows ("You are N levels deep"), read from the semantic DOM of the visible page.
const shownDepth = () => evaluate(`(() => {
  const texts = [...document.querySelectorAll('*')].filter(e => e.children.length === 0).map(e => e.textContent || e.getAttribute('aria-label') || '');
  const all = texts.map(t => /You are (\\d+) level/.exec(t)).filter(Boolean).map(m => Number(m[1]));
  return all.length ? Math.max(...all) : null;
})()`);
const entryDepth = () => evaluate('history.state?.mauiDepth ?? null');

async function click(textStart) {
  const at = await evaluate(`(() => {
    const e = [...document.querySelectorAll('*')].reverse().find(e => (e.textContent || e.getAttribute('aria-label') || '').trim().startsWith(${JSON.stringify(textStart)})
      && e.getBoundingClientRect().width > 0);
    if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 };
  })()`);
  if (!at) return false;
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: at.x, y: at.y, buttons: 0 });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x: at.x, y: at.y, button: 'left', buttons: 1, clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: at.x, y: at.y, button: 'left', buttons: 0, clickCount: 1 });
  return true;
}

// The browser's own Back and Forward buttons.
async function go(delta) {
  const { result } = await send('Page.getNavigationHistory');
  const index = result.currentIndex + delta;
  if (index < 0 || index >= result.entries.length) return false;
  await send('Page.navigateToHistoryEntry', { entryId: result.entries[index].id });
  return true;
}

async function waitFor(what, predicate, ms = 4000) {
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

  await send('Page.navigate', { url: `${base}?maui-gallery-page=Navigation` });
  for (let i = 0; i < 120 && !lines.some(l => /Drawing with|\[maui-/.test(l)); i++) await sleep(250);
  console.log(lines.find(l => /Drawing with/.test(l)) ?? '(no backend line)');
  check(await waitFor('depth 1', async () => await shownDepth() === 1, 15000), 'the Navigation page shows depth 1');
  check(await entryDepth() === 0, `the page starts on the root entry (got ${await entryDepth()})`);

  // Push twice with real clicks: two entries.
  check(await click('Push Page'), 'push button found');
  check(await waitFor('depth 2', async () => await shownDepth() === 2), `a push shows depth 2 (got ${await shownDepth()})`);
  check(await waitFor('entry 1', async () => await entryDepth() === 1), `a push adds an entry (entry depth ${await entryDepth()})`);
  await sleep(500);
  await click('Push Page');
  check(await waitFor('depth 3', async () => await shownDepth() === 3), `a second push shows depth 3 (got ${await shownDepth()})`);
  check(await waitFor('entry 2', async () => await entryDepth() === 2), `a second entry (entry depth ${await entryDepth()})`);
  await sleep(500);

  // Browser Back pops one page.
  await go(-1);
  check(await waitFor('back to 2', async () => await shownDepth() === 2), `Back pops to depth 2 (got ${await shownDepth()})`);
  check(await entryDepth() === 1, `on entry 1 (got ${await entryDepth()})`);
  await sleep(800);

  // Browser Forward is ignored: the app stays on depth 2 and the page steps back onto entry 1.
  await go(1);
  await sleep(1500);
  check(await shownDepth() === 2, `Forward leaves the app on depth 2 (got ${await shownDepth()})`);
  check(await entryDepth() === 1, `Forward steps back onto entry 1 (got ${await entryDepth()})`);

  // In-app back removes the entry.
  await click('Pop Page');
  check(await waitFor('pop to 1', async () => await shownDepth() === 1), `the in-app pop shows depth 1 (got ${await shownDepth()})`);
  check(await waitFor('entry 0', async () => await entryDepth() === 0), `the in-app pop steps the history back to entry 0 (got ${await entryDepth()})`);
  await sleep(800);

  // Forward after an in-app pop is ignored too.
  await go(1);
  await sleep(1500);
  check(await shownDepth() === 1, `Forward after the in-app pop leaves depth 1 (got ${await shownDepth()})`);
  check(await entryDepth() === 0, `and the page is back on entry 0 (got ${await entryDepth()})`);

  // Two quick Backs pop two pages.
  await click('Push Page');
  await waitFor('depth 2', async () => await shownDepth() === 2);
  await sleep(500);
  await click('Push Page');
  await waitFor('depth 3', async () => await shownDepth() === 3);
  await waitFor('entry 2', async () => await entryDepth() === 2);
  await sleep(500);
  await go(-1);
  await sleep(60);
  await go(-1);
  check(await waitFor('back to 1', async () => await shownDepth() === 1, 6000), `two quick Backs pop to depth 1 (got ${await shownDepth()})`);
  check(await entryDepth() === 0, `on entry 0 (got ${await entryDepth()})`);

  const errors = lines.filter(l => /exception|Browser back failed/i.test(l));
  check(errors.length === 0, `no exceptions${errors.length ? `: ${errors[0]}` : ''}`);
} finally {
  ws?.close();
  chrome.kill();
  server.close();
}
console.log(problems.length ? `${problems.length} check(s) failed` : 'all checks passed');
process.exit(problems.length ? 1 : 0);
