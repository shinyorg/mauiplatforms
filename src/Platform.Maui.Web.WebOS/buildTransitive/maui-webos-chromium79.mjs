// For webOS 6 (Chromium 79), run by Platform.Maui.Web.WebOS.targets on the webOS app folder after esbuild has lowered
// its JavaScript and CSS: Chromium 79 drops a whole CSS rule whose selector has :focus-visible (Chromium 86), which
// Platform.Maui.Web's focus rings use. On a TV focus comes from the remote, so :focus is what :focus-visible would be.
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

function cssFiles(dir) {
    return readdirSync(dir, { withFileTypes: true }).flatMap(entry =>
        entry.isDirectory() ? cssFiles(join(dir, entry.name))
            : entry.name.endsWith('.css') ? [join(dir, entry.name)] : []);
}

for (const file of cssFiles(process.argv[2])) {
    const css = readFileSync(file, 'utf8');
    const lowered = css.replaceAll(':focus-visible', ':focus');
    if (lowered !== css) writeFileSync(file, lowered);
}
