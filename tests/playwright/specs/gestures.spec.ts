import { test, expect } from '../fixtures';
import type { CDPSession, Locator, Page } from '@playwright/test';

// Pull-to-refresh, pinch, drag and drop and SwipeTransitionMode on the Refresh & Swipe page. Mouse gestures go through
// page.mouse (real pointer events, text selection, clicks after drags); touch gestures through Chromium's CDP
// Input.dispatchTouchEvent, the closest a headless browser gets to a finger.

async function center(target: Locator) {
  await target.scrollIntoViewIfNeeded();
  const box = (await target.boundingBox())!;
  return { x: box.x + box.width / 2, y: box.y + box.height / 2, box };
}

/** Presses at (x, y), moves by (dx, dy) in steps and, unless told not to, releases. */
async function mouseDrag(page: Page, x: number, y: number, dx: number, dy: number, release = true, steps = 15) {
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x + dx, y + dy, { steps });
  if (release) await page.mouse.up();
}

type TouchPoint = { x: number; y: number; id: number };

async function touch(cdp: CDPSession, type: 'touchStart' | 'touchMove' | 'touchEnd', points: TouchPoint[]) {
  await cdp.send('Input.dispatchTouchEvent', { type, touchPoints: points.map(p => ({ x: p.x, y: p.y, id: p.id })) });
}

test.describe('Gestures', () => {
  test.beforeEach(async ({ app }) => {
    await app.open();
    await app.navigate('Refresh & Swipe');
    await expect(app.title).toHaveText('Refresh & Swipe');
  });

  test('pulling the list down with the mouse refreshes it', async ({ app, page }) => {
    const refresh = page.locator('[data-automation-id="refresh-view"]');
    const { x, box } = await center(refresh);
    await mouseDrag(page, x, box.y + 30, 0, 220, false);
    // The content follows the pull.
    const pulled = await refresh.evaluate(el => parseFloat(getComputedStyle(el).getPropertyValue('--maui-pull')));
    expect(pulled).toBeGreaterThan(72);
    await page.mouse.up();
    await expect(refresh).toHaveAttribute('aria-busy', 'true');
    await expect(app.label('Refreshed 1 time(s) ✅')).toBeVisible();
    await expect(refresh).not.toHaveAttribute('aria-busy', 'true');
    // The content slides back up once IsRefreshing ends.
    await expect.poll(() => refresh.evaluate(el => parseFloat(getComputedStyle(el).getPropertyValue('--maui-pull')))).toBe(0);
    expect(await page.evaluate(() => window.getSelection()?.toString() ?? '')).toBe('');
  });

  test('a short pull springs back without refreshing', async ({ app, page }) => {
    const refresh = page.locator('[data-automation-id="refresh-view"]');
    const { x, box } = await center(refresh);
    await mouseDrag(page, x, box.y + 30, 0, 60);
    await expect.poll(() => refresh.evaluate(el => parseFloat(getComputedStyle(el).getPropertyValue('--maui-pull')))).toBe(0);
    await expect(app.label('Pull the list down to reload its items')).toBeVisible();
  });

  test('pulling a list that is scrolled down scrolls it rather than refreshing', async ({ app, page }) => {
    const refresh = page.locator('[data-automation-id="refresh-view"]');
    const scroller = refresh.locator('.maui-scroll').first();
    await scroller.evaluate(el => { el.scrollTop = 80; });
    const { x, box } = await center(refresh);
    await mouseDrag(page, x, box.y + 30, 0, 200);
    await page.waitForTimeout(300);
    await expect(app.label('Pull the list down to reload its items')).toBeVisible();
    await expect(refresh).not.toHaveAttribute('aria-busy', 'true');
  });

  test('a touch pull refreshes and keeps the page from scrolling', async ({ app, page, browserName }) => {
    test.skip(browserName !== 'chromium', 'touch input goes through the Chrome DevTools Protocol');
    const cdp = await page.context().newCDPSession(page);
    const refresh = page.locator('[data-automation-id="refresh-view"]');
    const { x, box } = await center(refresh);
    const pageScroller = page.locator('.maui-scroll').filter({ has: refresh }).first();
    const before = await pageScroller.evaluate(el => el.scrollTop);
    const y = box.y + 30;
    await touch(cdp, 'touchStart', [{ x, y, id: 1 }]);
    for (let i = 1; i <= 12; i++) await touch(cdp, 'touchMove', [{ x, y: y + i * 18, id: 1 }]);
    await touch(cdp, 'touchEnd', []);
    await expect(app.label('Refreshed 1 time(s) ✅')).toBeVisible();
    expect(await pageScroller.evaluate(el => el.scrollTop)).toBe(before);
  });

  test('Ctrl + wheel pinches the box', async ({ app, page }) => {
    const box = page.locator('[data-automation-id="pinch-box"]');
    const { x, y } = await center(box);
    await page.mouse.move(x, y);
    await page.keyboard.down('Control');
    for (let i = 0; i < 4; i++) await page.mouse.wheel(0, -60);
    await page.keyboard.up('Control');
    await expect(app.label(/^Scale: (1\.[1-9]|[2-3]\.)\d*x$/)).toBeVisible();
    await expect(app.label(/^Done at \d\.\d\dx$/)).toBeVisible();
  });

  test('two fingers pinch the box', async ({ app, page, browserName }) => {
    test.skip(browserName !== 'chromium', 'touch input goes through the Chrome DevTools Protocol');
    const cdp = await page.context().newCDPSession(page);
    const { x, y } = await center(page.locator('[data-automation-id="pinch-box"]'));
    await touch(cdp, 'touchStart', [{ x: x - 10, y, id: 1 }]);
    await touch(cdp, 'touchStart', [{ x: x - 10, y, id: 1 }, { x: x + 10, y, id: 2 }]);
    for (let i = 1; i <= 8; i++)
      await touch(cdp, 'touchMove', [{ x: x - 10 - i * 4, y, id: 1 }, { x: x + 10 + i * 4, y, id: 2 }]);
    await touch(cdp, 'touchEnd', []);
    await expect(app.label(/^Done at (1\.[1-9]|[2-3]\.)\d*x$/)).toBeVisible();
  });

  test('a chip dragged into the box drops its text', async ({ app, page }) => {
    const chip = page.locator('[data-automation-id="chip-banana"]');
    const target = page.locator('[data-automation-id="drop-box"]');
    const from = await center(chip);
    const to = await center(target);
    await page.mouse.move(from.x, from.y);
    await page.mouse.down();
    await page.mouse.move(to.x, to.y, { steps: 20 });
    // The preview follows the pointer, and the box hears DragOver.
    await expect(page.locator('.maui-drag-preview')).toHaveCount(1);
    await page.mouse.up();
    await expect(page.locator('.maui-drag-preview')).toHaveCount(0);
    await expect(app.label('Dropped: Banana')).toBeVisible();
  });

  test('a drag let go elsewhere, or ended with Escape, drops nothing', async ({ app, page }) => {
    const chip = page.locator('[data-automation-id="chip-apple"]');
    const from = await center(chip);
    await mouseDrag(page, from.x, from.y, 0, -120);
    await expect(app.label('Drag canceled')).toBeVisible();

    await mouseDrag(page, from.x, from.y, 40, 80, false);
    await expect(app.label('Dragging Apple…')).toBeVisible();
    await page.keyboard.press('Escape');
    await page.mouse.up();
    await expect(app.label('Drag canceled')).toBeVisible();
    await expect(page.locator('.maui-drag-preview')).toHaveCount(0);
  });

  test('a file dragged in from the desktop drops onto the box', async ({ app, page }) => {
    const target = page.locator('[data-automation-id="drop-box"]');
    const { x, y } = await center(target);
    await target.evaluate((el, [cx, cy]) => {
      const data = new DataTransfer();
      data.items.add(new File(['hello'], 'notes.txt', { type: 'text/plain' }));
      const init = { bubbles: true, cancelable: true, clientX: cx, clientY: cy, dataTransfer: data };
      const inner = document.elementFromPoint(cx, cy)!;
      inner.dispatchEvent(new DragEvent('dragenter', init));
      inner.dispatchEvent(new DragEvent('dragover', init));
      inner.dispatchEvent(new DragEvent('drop', init));
    }, [x, y]);
    await expect(app.label('Dropped files: notes.txt (5 bytes)')).toBeVisible();
  });

  test('Drag mode slides the items in with the row', async ({ app, page }) => {
    const row = page.locator('[data-automation-id="swipe-drag-mode"]');
    await expect(row).toHaveClass(/maui-swipe-drag/);
    const { x, y } = await center(row);
    await mouseDrag(page, x, y, -40, 0, false);
    // Partway: the right items are shifted right by their extent less the swipe, so their leading edge shows.
    const shift = await row.evaluate(el => {
      const items = el.querySelector(':scope > .maui-swipe-items')!;
      return parseFloat(getComputedStyle(items).translate.split(' ')[0]);
    });
    expect(shift).toBeGreaterThan(0);
    await page.mouse.move(x - 260, y, { steps: 10 });
    await page.mouse.up();
    await app.settled('.maui-swipe-view');
    await expect(row).toHaveAttribute('data-swipe-open', 'true');
    const open = await row.evaluate(el => {
      const items = el.querySelector(':scope > .maui-swipe-items')!;
      return parseFloat(getComputedStyle(items).translate.split(' ')[0]) || 0;
    });
    expect(open).toBe(0);
    await expect(row.locator('.maui-swipe-item', { hasText: 'Delete' })).toBeVisible();
  });
});
