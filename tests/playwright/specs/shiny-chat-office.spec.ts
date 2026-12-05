import { readFileSync } from 'node:fs';
import { test, expect, type App } from '../fixtures';

// The Shiny ChatView, and the Shiny Office viewers drawn by Skia through Platform.Maui.Web.SkiaSharp.

async function openShiny(app: App, title: string) {
  await app.open();
  await app.page.locator('.maui-flyout-pane').getByText('Shiny Controls', { exact: true }).click();
  await app.navigate(title);
}

/** True once a canvas has painted at least one non-transparent pixel. */
const hasPixels = (canvas: HTMLCanvasElement) => {
  if (!canvas.width || !canvas.height) return false;
  const data = canvas.getContext('2d')!.getImageData(0, 0, canvas.width, canvas.height).data;
  for (let i = 3; i < data.length; i += 4) if (data[i]) return true;
  return false;
};

test.describe('Shiny ChatView', () => {
  test('shows the conversation with every bubble tall enough for its text', async ({ app, page }) => {
    await openShiny(app, 'ChatView');
    const content = app.content;
    await expect(content.getByText('Yes! The TableView is really nice.', { exact: true })).toBeVisible();
    // Regression: a Border with MaximumWidthRequest measured its Label as one long line, then
    // arranged it narrower, so the label wrapped to two lines inside a one-line bubble that clipped
    // the second. Every label must end inside the nearest view that clips it.
    await expect(content.locator('.maui-label').filter({ hasText: 'The scheduler component is my favorite so far.' })).toBeVisible();
    const clipped = await content.locator('.maui-label').filter({ visible: true }).evaluateAll(labels =>
      labels.filter(l => {
        const clip = l.parentElement?.closest('.maui-clip');
        return clip && l.getBoundingClientRect().bottom > clip.getBoundingClientRect().bottom + 1;
      }).map(l => l.textContent));
    expect(clipped).toEqual([]);
  });

  test('sends a message', async ({ app, page }) => {
    await openShiny(app, 'ChatView');
    const input = app.content.locator('textarea').filter({ visible: true }).first();
    await input.fill('Hello from Playwright');
    await app.button('Send').click();
    await expect(app.content.getByText('Hello from Playwright', { exact: true })).toBeVisible();
    await expect(input).toHaveValue('');
  });
});

test.describe('Shiny Office viewers (SkiaSharp)', () => {
  test('serves the bundled Office fonts', async ({ request }) => {
    for (const file of ['Carlito-Regular.ttf', 'Caladea-Regular.ttf']) {
      const response = await request.get(`OfficeFonts/${file}`);
      expect(response.status(), file).toBe(200);
    }
  });

  for (const title of ['Spreadsheet', 'Document Viewer', 'Slide Viewer']) {
    test(`${title} draws on a Skia canvas`, async ({ app, page }) => {
      await openShiny(app, title);
      const canvas = app.content.locator('canvas.maui-skia-canvas-view').first();
      await expect(canvas).toBeVisible();
      await expect.poll(() => canvas.evaluate(hasPixels)).toBe(true);
    });
  }

  test('Document Viewer zooms', async ({ app }) => {
    await openShiny(app, 'Document Viewer');
    await expect(app.label('100 %')).toBeVisible();
    await app.button('+').click();
    await expect(app.label('110 %')).toBeVisible();
  });

  test('Slide Viewer pages through the deck', async ({ app }) => {
    await openShiny(app, 'Slide Viewer');
    await expect(app.label('1 / 3')).toBeVisible();
    await app.button('›').click();
    await expect(app.label('2 / 3')).toBeVisible();
  });

  test('Spreadsheet selects the cell under a click', async ({ app, page }) => {
    await openShiny(app, 'Spreadsheet');
    const canvas = app.content.locator('canvas.maui-skia-canvas-view').first();
    await expect.poll(() => canvas.evaluate(hasPixels)).toBe(true);
    // Let the fonts arrive and the grid re-flow first, so the only change left is the click's.
    const frame = () => canvas.evaluate(c => (c as HTMLCanvasElement).toDataURL());
    let last = '';
    await expect.poll(async () => { const now = await frame(); const stable = now === last; last = now; return stable; }, { intervals: [500] }).toBe(true);

    // Well inside the grid, away from the A1 selection it starts with.
    const box = (await canvas.boundingBox())!;
    await page.mouse.click(box.x + box.width * 0.5, box.y + box.height * 0.6);
    await expect.poll(frame).not.toBe(last);
  });

  // The grid is a canvas, so its keys come from Shiny.Maui.Controls.Office.Web's canvas handler.
  async function openSettledSheet(app: App) {
    await openShiny(app, 'Spreadsheet');
    const canvas = app.content.locator('canvas.maui-skia-canvas-view').first();
    await expect.poll(() => canvas.evaluate(hasPixels)).toBe(true);
    const frame = () => canvas.evaluate(c => (c as HTMLCanvasElement).toDataURL());
    let last = '';
    await expect.poll(async () => { const now = await frame(); const stable = now === last; last = now; return stable; }, { intervals: [500] }).toBe(true);
    return (await canvas.boundingBox())!;
  }

  /** The value of the focused input, which is the in-cell editor once one is open. */
  const focusedValue = (app: App) => app.page.evaluate(() => {
    const active = document.activeElement;
    return active instanceof HTMLInputElement ? active.value : null;
  });

  test('Spreadsheet: typing on a selected cell edits it in place', async ({ app, page }) => {
    const box = await openSettledSheet(app);
    await page.mouse.click(box.x + box.width * 0.5, box.y + box.height * 0.6);
    await page.keyboard.type('42');
    await expect.poll(() => focusedValue(app)).toBe('42');
  });

  test('Spreadsheet: after Enter, typing edits the next cell', async ({ app, page }) => {
    const box = await openSettledSheet(app);
    await page.mouse.click(box.x + box.width * 0.5, box.y + box.height * 0.6);
    await page.keyboard.type('1');
    await expect.poll(() => focusedValue(app)).toBe('1');
    await page.keyboard.press('Enter');
    await expect.poll(() => focusedValue(app)).toBeNull();
    await page.keyboard.type('2');
    await expect.poll(() => focusedValue(app)).toBe('2');
  });

  test('Spreadsheet: a double-click opens the cell editor', async ({ app, page }) => {
    const box = await openSettledSheet(app);
    await page.mouse.dblclick(box.x + box.width * 0.5, box.y + box.height * 0.6);
    await expect.poll(() => focusedValue(app)).not.toBeNull();
  });
});

// The editors type through a hidden, nearly transparent entry (OfficeTextInput); Shiny.Maui.Controls.Office.Web's
// handler routes the keys a text field can't act on from it into the editor.
test.describe('Shiny Office editors (SkiaSharp)', () => {
  /** Focuses the editor's hidden entry, as a tap on the canvas does. */
  async function focusEditorInput(app: App) {
    // Opacity 0.01, so it can take focus while nothing shows; the page's other entries are visible or collapsed.
    const hidden = app.content.locator('input.maui-entry').filter({ visible: true })
      .and(app.page.locator('input[style*="opacity: 0.01"]'));
    await expect(hidden).toHaveCount(1);
    await hidden.focus();
  }

  /** Records, per key press, whether something cancelled the browser's default action. */
  async function recordPrevented(app: App) {
    await app.page.evaluate(() => {
      const w = window as unknown as { prevented: [string, boolean][] };
      w.prevented = [];
      document.addEventListener('keydown', e => {
        if (!['Control', 'Meta', 'Shift', 'Alt'].includes(e.key))
          setTimeout(() => w.prevented.push([e.key, e.defaultPrevented]));
      }, true);
    });
    return () => app.page.evaluate(() => (window as unknown as { prevented: [string, boolean][] }).prevented);
  }

  for (const title of ['Document Editor', 'Slide Editor', 'Notebook Editor']) {
    test(`${title} opens and draws on a Skia canvas`, async ({ app }) => {
      await openShiny(app, title);
      const canvas = app.content.locator('canvas.maui-skia-canvas-view').first();
      await expect(canvas).toBeVisible();
      await expect.poll(() => canvas.evaluate(hasPixels)).toBe(true);
    });
  }

  test('Document Editor blinks its caret while focused and idle', async ({ app }) => {
    await openShiny(app, 'Document Editor');
    const canvas = app.content.locator('canvas.maui-skia-canvas-view').first();
    await expect.poll(() => canvas.evaluate(hasPixels)).toBe(true);
    await app.page.waitForTimeout(1500);   // fonts and the first layout
    await focusEditorInput(app);
    const frames = new Set<string>();
    for (let i = 0; i < 8; i++) {
      frames.add(await canvas.evaluate(c => (c as HTMLCanvasElement).toDataURL()));
      await app.page.waitForTimeout(300);
    }
    // Caret on and caret off, at least.
    expect(frames.size).toBeGreaterThanOrEqual(2);
  });

  test('Slide Editor pages through the deck with the arrow keys', async ({ app, page }) => {
    await openShiny(app, 'Slide Editor');
    // The page's status line; the editor's own status bar says "Slide 1 of 3" too.
    const status = (n: number) => app.label(new RegExp(`^Slide ${n} of \\d+ · `));
    await expect(status(1)).toBeVisible();
    await focusEditorInput(app);
    await page.keyboard.press('ArrowRight');
    await expect(status(2)).toBeVisible();
    await page.keyboard.press('ArrowLeft');
    await expect(status(1)).toBeVisible();
  });

  test('Document Editor takes Backspace, arrows and shortcuts, and leaves typing to the entry', async ({ app, page }) => {
    await openShiny(app, 'Document Editor');
    const canvas = app.content.locator('canvas.maui-skia-canvas-view').first();
    await expect.poll(() => canvas.evaluate(hasPixels)).toBe(true);
    await focusEditorInput(app);
    const prevented = await recordPrevented(app);

    await page.keyboard.type('Hi');
    await page.keyboard.press('Backspace');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ControlOrMeta+b');
    await page.keyboard.press('ControlOrMeta+z');

    await expect.poll(prevented).toEqual([
      ['H', false], ['i', false],
      ['Backspace', true], ['ArrowLeft', true],
      ['b', true], ['z', true],
    ]);
  });
});

// File ▸ Open / Save through Shiny.Maui.Controls.Office.Web's WebOfficeDocumentStore. Playwright can't
// drive Chromium's File System Access dialogs, so these take the path Safari and Firefox take: a file
// input to open, a download to save.
test.describe('Shiny Office editors: files in the browser', () => {
  test.beforeEach(async ({ page }) => {
    await page.addInitScript(() => {
      delete (window as unknown as Record<string, unknown>).showOpenFilePicker;
      delete (window as unknown as Record<string, unknown>).showSaveFilePicker;
    });
  });

  async function openBackstage(app: App) {
    await openShiny(app, 'Document Editor');
    await expect(app.label('216 words')).toBeVisible();
    await app.label('File').click();
    await expect(app.label('Save As')).toBeVisible();
  }

  test('Save As downloads the document as a .docx', async ({ app, page }) => {
    await openBackstage(app);
    await app.label('Save As').click();
    const download = page.waitForEvent('download');
    await app.label('Word Document (.docx)').click();
    const file = await download;
    expect(file.suggestedFilename()).toMatch(/\.docx$/);
    const bytes = await (await file.createReadStream()).toArray();
    // A .docx is a zip: "PK".
    expect(Buffer.concat(bytes).subarray(0, 2).toString()).toBe('PK');
  });

  test('Open reads a .docx picked from a file input', async ({ app, page }) => {
    await openBackstage(app);
    // Save first, to have a real .docx to open.
    await app.label('Save As').click();
    const download = page.waitForEvent('download');
    await app.label('Word Document (.docx)').click();
    const saved = await (await download).path();

    await expect(app.label('Save As')).toBeHidden();
    await app.label('File').click();
    await app.label('Open').click();
    const chooser = page.waitForEvent('filechooser');
    await app.label(/^Browse/).first().click();
    await (await chooser).setFiles({ name: 'Opened.docx', mimeType: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', buffer: readFileSync(saved) });
    await expect(app.label('Opened')).toBeVisible();
  });
});
