// One cold launch of a bench web head (tests/Benchmarks/bench.py --platform web): serves the published wwwroot, starts
// headless Chrome with a fresh profile (no HTTP cache, no compiled WebAssembly cache), opens the page at a phone's size
// and prints the app's [bench-result] line, with the browser's navigation timing and JS heap added.
//   node web-launch.mjs <wwwroot> [startup|full]
import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, mkdtemp, rm } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const [root, mode = 'startup'] = process.argv.slice(2);
const chromePath = process.env.CHROME || '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
  '.wasm': 'application/wasm', '.svg': 'image/svg+xml', '.png': 'image/png', '.ttf': 'font/ttf', '.dat': 'application/octet-stream' };
// Served compressed when there's a .br file, as a static host would.
const server = createServer(async (req, res) => {
  const path = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
  const file = join(root, path.endsWith('/') ? path + 'index.html' : path);
  const headers = { 'content-type': types[extname(file)] ?? 'application/octet-stream', 'cache-control': 'no-store' };
  let body;
  if ((req.headers['accept-encoding'] ?? '').includes('br')) {
    try { body = await readFile(file + '.br'); headers['content-encoding'] = 'br'; } catch { body = undefined; }
  }
  if (!body) {
    try { body = await readFile(file); } catch { res.writeHead(404).end(); return; }
  }
  res.writeHead(200, headers).end(body);
}).listen(0);
const base = `http://127.0.0.1:${server.address().port}/`;

const sleep = ms => new Promise(r => setTimeout(r, ms));
const profile = await mkdtemp(join(tmpdir(), 'bench-web-'));
const port = 9300 + Math.floor(Math.random() * 600);
const chrome = spawn(chromePath, ['--headless=new', '--enable-unsafe-webgpu', '--use-angle=metal', '--no-first-run',
  '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows',
  `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, 'about:blank'], { stdio: 'ignore' });

let id = 0, ws, result = null;
const pending = new Map();
const send = (method, params = {}) => new Promise(resolve => { const n = ++id; pending.set(n, resolve); ws.send(JSON.stringify({ id: n, method, params })); });
try {
  let targets;
  for (let i = 0; i < 100 && !targets; i++) { try { targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json(); } catch { await sleep(100); } }
  ws = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  await new Promise(r => ws.onopen = r);
  ws.onmessage = m => {
    const d = JSON.parse(m.data);
    if (d.id && pending.has(d.id)) { pending.get(d.id)(d); pending.delete(d.id); return; }
    if (d.method === 'Runtime.consoleAPICalled') {
      const line = d.params.args.map(a => a.value ?? a.description ?? '').join(' ');
      const at = line.indexOf('[bench-result] ');
      if (at >= 0) result = JSON.parse(line.slice(at + 15));
    }
  };
  await send('Runtime.enable');
  await send('Performance.enable');
  await send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await send('Emulation.setDeviceMetricsOverride', { width: 430, height: 932, deviceScaleFactor: 2, mobile: true });
  await send('Page.navigate', { url: `${base}?mode=${mode}` });
  const deadline = Date.now() + (mode === 'full' ? 150000 : 60000);
  while (!result && Date.now() < deadline) await sleep(100);
  if (result) {
    const { result: nav } = await send('Runtime.evaluate', { returnByValue: true, expression:
      `(() => { const n = performance.getEntriesByType('navigation')[0]; return { domContentLoaded: n?.domContentLoadedEventEnd, load: n?.loadEventEnd,
         transferKB: performance.getEntriesByType('resource').reduce((s, r) => s + (r.transferSize || 0), 0) / 1024 }; })()` });
    const { result: metrics } = await send('Performance.getMetrics');
    const m = Object.fromEntries(metrics.metrics.map(x => [x.name, x.value]));
    result.browser = { ...nav.result.value, jsHeapMB: m.JSHeapUsedSize / 1048576 };
    console.log('[bench-result] ' + JSON.stringify(result));
  } else {
    console.log('no result');
  }
} finally {
  chrome.kill('SIGKILL');
  server.close();
  await sleep(300);
  await rm(profile, { recursive: true, force: true }).catch(() => {});
}
process.exit(0);
