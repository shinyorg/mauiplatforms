// The start page: no .NET here. It hands the picked file to the renderer page(s) through the Cache API (shared by the
// whole origin) and navigates there: dom/ (Runner.Web), skia/ (Runner.Skia), graphics/ (Runner.Graphics), impeller/ (Runner.Impeller), or both.html
// (an iframe each for HTML and Skia).
const drop = document.getElementById('drop');
const fileInput = document.getElementById('file');
const status = document.getElementById('status');
const radios = [...document.querySelectorAll('input[name="renderer"]')];

const TARGETS = {
    dom: { keys: ['dom'], page: 'dom/?pending=dom' },
    skia: { keys: ['skia'], page: 'skia/?pending=skia' },
    graphics: { keys: ['graphics'], page: 'graphics/?pending=graphics' },
    impeller: { keys: ['impeller'], page: 'impeller/?pending=impeller' },
    both: { keys: ['dom', 'skia'], page: 'both.html' },
};

const pendingUrl = key => `${location.origin}/__mauiwebrunner-pending/${encodeURIComponent(key)}`;

const selected = () => radios.find(r => r.checked)?.value ?? 'dom';

function select(renderer) {
    const radio = radios.find(r => r.value === renderer);
    if (radio) radio.checked = true;
}

// The last renderer used is the default next time.
select(localStorage.getItem('mauiwebrunner.renderer'));
radios.forEach(r => r.addEventListener('change', () => localStorage.setItem('mauiwebrunner.renderer', selected())));

function setStatus(message, isError = false) {
    status.textContent = message;
    status.classList.toggle('error', isError);
}

async function open(file) {
    const target = TARGETS[selected()];
    setStatus(`Opening ${file.name}…`);
    const cache = await caches.open('apk-pending');
    await Promise.all(target.keys.map(key =>
        cache.put(pendingUrl(key), new Response(file, { headers: { 'X-File-Name': encodeURIComponent(file.name) } }))));
    location.href = target.page;
}

async function openUrl(url) {
    setStatus(`Downloading ${url}…`);
    const response = await fetch(url);
    if (!response.ok) throw new Error(`${url}: HTTP ${response.status}`);
    await open(new File([await response.blob()], url.split('/').pop()));
}

const guard = action => action.catch(e => setStatus(`Couldn't open it: ${e?.message ?? e}`, true));

fileInput.addEventListener('change', () => {
    const file = fileInput.files[0];
    fileInput.value = '';
    if (file) guard(open(file));
});

document.querySelectorAll('[data-sample]').forEach(button =>
    button.addEventListener('click', () => guard(openUrl(button.dataset.sample))));

for (const type of ['dragenter', 'dragover']) {
    document.addEventListener(type, e => { e.preventDefault(); drop.classList.add('over'); });
}
document.addEventListener('dragleave', e => { if (!e.relatedTarget) drop.classList.remove('over'); });
document.addEventListener('drop', e => {
    e.preventDefault();
    drop.classList.remove('over');
    const file = e.dataTransfer.files[0];
    if (file) guard(open(file));
});

if (!('caches' in window) || !('serviceWorker' in navigator)) {
    setStatus('This browser lacks the Cache API or service workers, which the runner needs (a private window may turn them off).', true);
}

// ?apk=<url>&renderer=dom|skia|graphics|impeller|both opens an app straight away (a link to share).
const query = new URLSearchParams(location.search);
if (query.has('renderer')) {
    select(query.get('renderer'));
    localStorage.setItem('mauiwebrunner.renderer', selected());
}
if (query.has('apk')) guard(openUrl(query.get('apk')));
