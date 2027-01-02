// Tours a published gallery head (SampleWeb or a drawn backend's web head) in headless Chrome: serves the wwwroot, opens
// it with ?maui-gallery-tour=1 (see samples/SampleGallery/GalleryTour.cs), and reports what the console said while each
// page was open. With --essentials it runs the gallery's EssentialsCheck instead and prints its lines. No npm dependencies
// (Node 22+).
//
//   dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -p:RunAOTCompilation=false -o artifacts/skia-web
//   node tests/browser/gallery-tour.mjs artifacts/skia-web/wwwroot [--essentials] [--timeout 900]
//
// Exit code 1 when a page logged an error or an exception, failed to open, or the tour didn't finish.
// CHROME may point at a Chrome/Chromium binary; the default is the macOS install location.

import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { readFile, mkdtemp } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { tmpdir } from 'node:os';

const args = process.argv.slice(2);
const root = args.find((a, i) => !a.startsWith('--') && !['--timeout', '--query'].includes(args[i - 1]));
if (!root) { console.error('usage: node gallery-tour.mjs <published wwwroot> [--essentials] [--timeout seconds]'); process.exit(2); }
const essentials = args.includes('--essentials');
const timeoutAt = args.indexOf('--timeout');
const timeout = (timeoutAt >= 0 ? Number(args[timeoutAt + 1]) : essentials ? 240 : 900) * 1000;
const chromePath = process.env.CHROME ?? '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
  '.wasm': 'application/wasm', '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.ttf': 'font/ttf', '.txt': 'text/plain',
  '.dat': 'application/octet-stream', '.mp4': 'video/mp4', '.webm': 'video/webm', '.sse': 'text/event-stream' };

const missing = new Set();
const server = createServer(async (req, res) => {
  const path = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
  const file = join(root, path.endsWith('/') ? path + 'index.html' : path);
  try {
    const body = await readFile(file);
    res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(body);
  } catch { missing.add(path); res.writeHead(404).end(); }
}).listen(0);
const queryAt = args.indexOf('--query');
const query = queryAt >= 0 ? args[queryAt + 1] : essentials ? '?maui-gallery-essentials=1' : '?maui-gallery-tour=1';
const url = `http://127.0.0.1:${server.address().port}/${query}`;

const sleep = ms => new Promise(r => setTimeout(r, ms));
const profile = await mkdtemp(join(tmpdir(), 'maui-gallery-tour-'));
const port = 9300 + Math.floor(Math.random() * 500);
const chrome = spawn(chromePath, ['--headless=new', '--enable-unsafe-webgpu', '--use-angle=metal', '--autoplay-policy=no-user-gesture-required',
  '--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream',
  // A tour runs for many minutes; Chrome otherwise throttles the page's timers as if it were a background tab.
  '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows',
  '--disable-features=IntensiveWakeUpThrottling', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, 'about:blank'],
  { stdio: 'ignore' });

// page title -> messages logged while it was the current page
const byPage = new Map([['(startup)', []]]);
let current = '(startup)';
const started = new Map([['(startup)', Date.now()]]);
let finished = null;
const essentialLines = [];
const failedToOpen = [];
const text = args => args.map(a => a.value ?? a.description ?? '').join(' ');
const note = message => byPage.get(current).push(message);

try {
  let targets;
  for (let i = 0; i < 100 && !targets; i++) { try { targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json(); } catch { await sleep(100); } }
  const ws = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  await new Promise(r => ws.onopen = r);
  let id = 0;
  ws.onmessage = m => {
    const d = JSON.parse(m.data);
    if (d.method === 'Runtime.exceptionThrown') {
      const e = d.params.exceptionDetails;
      note(`exception: ${e.exception?.description ?? e.text}`);
    } else if (d.method === 'Runtime.consoleAPICalled') {
      const line = text(d.params.args);
      const tour = /^\[tour\] (.*)$/.exec(line);
      if (tour && tour[1].startsWith('done:')) finished = tour[1];
      else if (tour && / failed to open: /.test(tour[1])) failedToOpen.push(tour[1]);
      else if (tour) { current = tour[1]; byPage.set(current, []); started.set(current, Date.now()); }
      else if (line.startsWith('[essentials]')) { essentialLines.push(line); if (line === '[essentials] done') finished = 'essentials'; }
      else if (/^\[maui-(skia|impeller|mg)\] Drawing with/.test(line)) console.log(line);
      else if (d.params.type === 'error' || d.params.type === 'assert') note(`console.${d.params.type}: ${line}`);
      // .NET writes Console.Error to console.error and unhandled exceptions as "Unhandled exception" text.
      else if (/unhandled exception|\bexception\b.*\bat\b/i.test(line)) note(`console: ${line}`);
    } else if (d.method === 'Log.entryAdded' && d.params.entry.level === 'error') {
      const e = d.params.entry;
      // Remote resources (map tiles, avatars, sample videos, example.com) failing or blocked by CORS aren't the app's
      // problem, and the Image Showcase page loads does_not_exist.png on purpose.
      const remote = (e.source === 'network' && !e.url?.startsWith('http://127.0.0.1')) || /blocked by CORS policy/.test(e.text);
      if (!remote && !e.url?.endsWith('/does_not_exist.png')) note(`log: ${e.text} ${e.url ?? ''}`.trim());
    }
  };
  const send = (method, params = {}) => ws.send(JSON.stringify({ id: ++id, method, params }));
  send('Runtime.enable');
  send('Log.enable');
  send('Emulation.setFocusEmulationEnabled', { enabled: true });
  send('Emulation.setDeviceMetricsOverride', { width: 1280, height: 860, deviceScaleFactor: 1, mobile: false });
  send('Page.navigate', { url });
  for (const end = Date.now() + timeout; !finished && Date.now() < end;) await sleep(250);
} finally {
  chrome.kill();
  server.close();
}

let problems = 0;
if (essentials) {
  for (const line of essentialLines) console.log(line);
  const bad = essentialLines.filter(l => /NotImplementedInReferenceAssembly|threw (?!FeatureNotSupported|PermissionException|NotSupported)/.test(l));
  for (const line of bad) console.log(`PROBLEM ${line}`);
  problems += bad.length;
} else {
  for (const [page, messages] of byPage) {
    if (messages.length === 0) continue;
    problems++;
    console.log(`\n### ${page}`);
    for (const m of [...new Set(messages)].slice(0, 12)) console.log(`  ${m.split('\n').slice(0, 6).join('\n    ')}`);
  }
  for (const f of failedToOpen) { problems++; console.log(`FAILED TO OPEN ${f.split('\n')[0]}`); }
  const times = [...started.entries()].map(([page, at], i, all) => [page, ((all[i + 1]?.[1] ?? Date.now()) - at) / 1000]);
  console.log(`\nslowest pages: ${times.sort((a, b) => b[1] - a[1]).slice(0, 8).map(([p, t]) => `${p} ${t.toFixed(1)} s`).join(', ')}`);
  console.log(`${byPage.size - 1} pages visited; ${problems} with problems`);
}
const local404 = [...missing].filter(p => !p.endsWith('favicon.ico') && !p.endsWith('does_not_exist.png'));
if (local404.length) console.log(`404s: ${local404.join(', ')}`);
if (!finished) { console.log(`DID NOT FINISH within ${timeout / 1000} s (last page: ${current})`); problems++; }
else console.log(essentials ? 'essentials check finished' : `tour ${finished}`);
process.exit(problems ? 1 : 0);
