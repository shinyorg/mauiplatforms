// The LG webOS remote (Platform.Maui.Web.WebOS) in samples/SampleWebOS, loaded the way a TV loads it: the webOS app
// folder that goes into the .ipk, opened from file:// with a webOS user agent and a stand-in PalmSystem. Arrows move
// focus between the tiles, OK opens one, Back closes an alert and then the page, a slider keeps left and right, the red
// key reaches .NET, and Back from the first page leaves the app. No npm dependencies (Node 22+).
//
//   dotnet publish samples/SampleWebOS -f net11.0-browser -c Release
//   node tests/browser/webos-remote.mjs samples/SampleWebOS/obj/Release/net11.0-browser/webos/app <screenshot folder>
//
// Exit code 1 when a check fails. CHROME may point at a Chrome/Chromium binary (an old Chromium shows whether the app
// runs in a webOS version's web engine: webOS 22 has Chromium 87, 23 has 94, 24 has 108).

import { spawn, execFileSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { writeFile, mkdtemp, mkdir } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { tmpdir } from 'node:os';
import { pathToFileURL } from 'node:url';

const [app, shots = join(tmpdir(), 'webos-remote')] = process.argv.slice(2);
if (!app || !existsSync(join(app, 'appinfo.json'))) { console.error('usage: node webos-remote.mjs <webOS app folder (with appinfo.json)> [screenshot folder]'); process.exit(2); }
await mkdir(shots, { recursive: true });
const chromePath = process.env.CHROME
  ?? ['/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', '/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge'].find(existsSync);
const url = pathToFileURL(join(resolve(app), 'index.html')).href;
const webOSAgent = 'Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/87.0.4280.88 Safari/537.36 WebAppManager';

const sleep = ms => new Promise(r => setTimeout(r, ms));
const profile = await mkdtemp(join(tmpdir(), 'webos-remote-'));
const port = 9800 + Math.floor(Math.random() * 500);
// Chromium before 112 has only the original headless mode.
const major = Number(/(\d+)\./.exec(execFileSync(chromePath, ['--version']).toString())?.[1] ?? 0);
// A webOS app reads its own files from file://, as --allow-file-access-from-files lets a page do here.
const chrome = spawn(chromePath, [major >= 112 ? '--headless=new' : '--headless', '--disable-gpu', '--allow-file-access-from-files', '--autoplay-policy=no-user-gesture-required',
  `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, 'about:blank'], { stdio: 'ignore' });

let failures = 0;
const errors = [];
try {
  let targets;
  for (let i = 0; i < 200 && !targets?.some(t => t.type === 'page'); i++) { try { targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json(); } catch { } await sleep(100); }
  const ws = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  await new Promise(r => ws.onopen = r);
  let id = 0; const pending = new Map();
  ws.onmessage = m => {
    const d = JSON.parse(m.data);
    if (d.id) { pending.get(d.id)?.(d); pending.delete(d.id); }
    else if (d.method === 'Runtime.exceptionThrown') errors.push(d.params.exceptionDetails.exception?.description ?? d.params.exceptionDetails.text);
    else if (d.method === 'Runtime.consoleAPICalled' && (d.params.type === 'error' || d.params.type === 'warning')) errors.push(d.params.args.map(a => a.value ?? a.description).join(' '));
    else if (d.method === 'Log.entryAdded' && d.params.entry.level === 'error') errors.push(`${d.params.entry.text} ${d.params.entry.url ?? ''}`);
  };
  const send = (method, params = {}) => new Promise(r => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
  const evaluate = async expr => (await send('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true })).result?.result?.value;
  const waitFor = async (expr, timeout = 15000) => { for (const end = Date.now() + timeout; Date.now() < end; await sleep(100)) if (await evaluate(expr)) return true; return false; };
  const check = async (name, fn) => {
    try { const ok = await fn(); console.log(`${ok ? 'PASS' : 'FAIL'} ${name}`); if (!ok) failures++; }
    catch (e) { console.log(`FAIL ${name}: ${e.message}`); failures++; }
  };
  // A remote key: the key name the TV gives it (where it has one) and its keyCode.
  const press = async (key, keyCode, text) => {
    await send('Input.dispatchKeyEvent', { type: text ? 'keyDown' : 'rawKeyDown', key, code: key, windowsVirtualKeyCode: keyCode, text });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key, code: key, windowsVirtualKeyCode: keyCode });
    await sleep(250);
  };
  const keys = {
    up: () => press('ArrowUp', 38), down: () => press('ArrowDown', 40), left: () => press('ArrowLeft', 37), right: () => press('ArrowRight', 39),
    ok: () => press('Enter', 13, '\r'), back: () => press('Unidentified', 461),
    red: () => press('Unidentified', 403), green: () => press('Unidentified', 404), yellow: () => press('Unidentified', 405), blue: () => press('Unidentified', 406),
    play: () => press('MediaPlay', 415), pause: () => press('MediaPause', 19),
  };
  // The expressions run in the page, so they use no syntax newer than Chromium 79 (webOS 6).
  // The focused control's text, or its accessible name (a card is an ImageButton named after its title).
  const focused = `(document.activeElement && document.activeElement.matches('button, input, select, textarea') ? document.activeElement.innerText || document.activeElement.getAttribute('aria-label') || '' : '').trim()`;
  // A label with this text on screen (pages further down the navigation stack aren't).
  const onScreen = text => `Array.prototype.some.call(document.querySelectorAll('.maui-label'), function (l) { var r = l.getBoundingClientRect(); return r.width > 0 && r.right > 0 && r.left < innerWidth && r.bottom > 0 && r.top < innerHeight && l.textContent === ${JSON.stringify(text)}; })`;
  const dialogOpen = `!!document.querySelector('dialog.maui-dialog[open]')`;
  const shot = name => send('Page.captureScreenshot', { format: 'png' }).then(r => writeFile(join(shots, name), Buffer.from(r.result.data, 'base64')));
  const home = () => waitFor(onScreen('Continue watching'), 3000);
  const titlePage = () => waitFor(onScreen('More like this'), 3000);

  await send('Runtime.enable');
  await send('Log.enable');
  await send('Page.enable');
  await send('Emulation.setUserAgentOverride', { userAgent: webOSAgent });
  // The TV's web app manager: Back from the first page calls PalmSystem.platformBack().
  await send('Page.addScriptToEvaluateOnNewDocument', { source: 'window.PalmSystem = { platformBack() { window.__webOSExited = true; } };' });
  await send('Emulation.setDeviceMetricsOverride', { width: 1920, height: 1080, deviceScaleFactor: 1, mobile: false });
  // A TV app's window has focus from the start; headless Chromium's only gets it with input, and until then :focus and
  // focus events wait.
  await send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await send('Page.navigate', { url });

  const started = await waitFor(onScreen('Northern Lights'), 60000);
  await check('app starts from file:// on the home page', () => started);
  if (!started) {
    await shot('webos-start.png');
    console.log('page errors:'); errors.slice(0, 15).forEach(e => console.log('  ' + String(e).split('\n').slice(0, 3).join(' | ')));
    chrome.kill();
    process.exit(1);
  }
  await check('the remote is installed', async () => evaluate(`document.documentElement.classList.contains('maui-webos')`));
  await check('DeviceInfo reports a TV running webOS', () => waitFor(`Array.prototype.some.call(document.querySelectorAll('.maui-label'), function (l) { return l.textContent.indexOf('TV · webOS') === 0 && l.textContent.indexOf('webOS app') > 0; })`, 3000));
  await check('the featured title\'s Play button has focus, with the ring, lifted', async () =>
    await waitFor(`${focused}.indexOf('Play') >= 0`, 3000)
    && await waitFor(`getComputedStyle(document.activeElement).outlineStyle === 'solid' && /scale|matrix/.test(getComputedStyle(document.activeElement).transform)`, 3000));
  await sleep(600);
  await shot('webos-home.png');

  let opened = '';
  await check('Down reaches the first row, left and right move along it', async () => {
    await keys.down();
    const first = await evaluate(focused);
    await keys.right();
    const second = await evaluate(focused);
    await keys.right();
    const third = await evaluate(focused);
    await keys.left();
    opened = await evaluate(focused);
    console.log(`     Play -> down ${first} -> right ${second} -> right ${third} -> left ${opened}`);
    return first === 'Reef Life' && second === 'City of Light' && third === 'Nebula' && opened === 'City of Light';
  });
  await check('Down moves to the next row, and Up returns to the same card', async () => {
    await keys.down();
    const below = await evaluate(focused);
    await keys.up();
    const back = await evaluate(focused);
    console.log(`     down ${below} -> up ${back}`);
    return ['Fire Mountain', 'Tides', 'Savanna'].indexOf(below) >= 0 && back === 'City of Light';
  });
  await check('OK opens the focused title', async () => { await keys.ok(); return await titlePage() && await evaluate(onScreen(opened)); });
  await check('the title page focuses Play', () => waitFor(`/Play|Resume/.test(${focused})`, 3000));
  await sleep(600);
  await shot('webos-details.png');

  await check('OK on ••• opens the options sheet', async () => {
    await keys.right();
    await keys.right();
    if ((await evaluate(focused)) !== '•••') return false;
    await keys.ok();
    return waitFor(dialogOpen, 3000);
  });
  await shot('webos-options.png');
  await check('Back closes the sheet and stays on the title', async () => { await keys.back(); return await waitFor(`!${dialogOpen}`, 3000) && await titlePage(); });

  await check('OK on Play opens the player', async () => {
    await keys.left();
    await keys.left();
    await keys.ok();
    return waitFor(onScreen('NOW PLAYING'), 3000);
  });
  await check('the Pause key pauses, the Play key plays', async () => {
    await keys.pause();
    const paused = await waitFor(onScreen('PAUSED'), 3000);
    await sleep(300);
    await shot('webos-player.png');
    await keys.play();
    return paused && await waitFor(onScreen('NOW PLAYING'), 3000);
  });
  await check('Back returns to the title, then home', async () => { await keys.back(); if (!(await titlePage())) return false; await keys.back(); return home(); });
  await check('focus comes back to the card the title was opened from', () => waitFor(`${focused} === ${JSON.stringify(opened)}`, 3000));

  await check('the yellow key opens Settings', async () => { await keys.yellow(); return waitFor(onScreen('Autoplay next episode'), 3000); });
  await check('the slider keeps left and right, up and down move on', async () => {
    const slider = `document.querySelector('input[type=range]')`;
    for (let i = 0; i < 6 && !(await evaluate(`document.activeElement === ${slider}`)); i++) await keys.down();
    if (!(await evaluate(`document.activeElement === ${slider}`))) return false;
    const before = Number(await evaluate(`${slider}.value`));
    await keys.right();
    const after = Number(await evaluate(`${slider}.value`));
    await shot('webos-settings.png');
    await keys.up();
    return after > before && !(await evaluate(`document.activeElement === ${slider}`));
  });
  await check('Back returns home', async () => { await keys.back(); return home(); });

  await check('the red key opens a surprise title', async () => { await keys.red(); return titlePage(); });
  await check('Back returns home again', async () => { await keys.back(); return home(); });
  await check('the blue key shows About, Back closes it', async () => {
    await keys.blue();
    if (!(await waitFor(dialogOpen, 3000))) return false;
    await keys.back();
    return waitFor(`!${dialogOpen}`, 3000);
  });
  await check('the green key opens Search, with the field focused', async () => {
    await keys.green();
    const ok = await waitFor(onScreen('Everything to watch'), 3000) && await waitFor(`document.activeElement && document.activeElement.tagName === 'INPUT'`, 3000);
    await sleep(400);
    await shot('webos-search.png');
    await keys.back();
    return ok && await home();
  });

  await check('Back on the first page leaves the app', async () => { await keys.back(); return waitFor(`window.__webOSExited === true`, 3000); });

  console.log(`     browser: Chromium ${major}`);
  if (errors.length) { console.log('page errors:'); errors.slice(0, 10).forEach(e => console.log('  ' + String(e).split('\n')[0])); }
  ws.close();
} finally {
  chrome.kill();
}
console.log(failures ? `${failures} check(s) failed` : 'all checks passed');
process.exit(failures ? 1 : 0);
