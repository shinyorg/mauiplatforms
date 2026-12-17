import { test, expect, type App } from '../fixtures';
import type { Locator, Page } from '@playwright/test';

// SwipeView (issue #74). Every swipe here is a real mouse drag through page.mouse, so the browser's
// own text selection, pointer capture and click-after-drag behavior are all in play; synthetic event
// dispatch would skip exactly the parts that broke.

/** Presses in the middle of the element, drags by (dx, dy) in small steps and releases. */
async function drag(page: Page, target: Locator, dx: number, dy: number, steps = 15) {
  await target.scrollIntoViewIfNeeded();
  const box = (await target.boundingBox())!;
  const x = box.x + box.width / 2, y = box.y + box.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x + dx, y + dy, { steps });
  await page.mouse.up();
}

/** How far the content surface has moved from its resting place. */
async function offset(swipe: Locator) {
  return swipe.evaluate(el => {
    const surface = el.querySelector(':scope > .maui-swipe-surface')!;
    const a = el.getBoundingClientRect(), b = surface.getBoundingClientRect();
    return { x: Math.round(b.left - a.left), y: Math.round(b.top - a.top) };
  });
}

const selection = (page: Page) => page.evaluate(() => window.getSelection()?.toString() ?? '');

async function settle(app: App, swipe: Locator) {
  await app.settled('.maui-swipe-view');
  return swipe;
}

test.describe('SwipeView', () => {
  let card: Locator;

  test.beforeEach(async ({ app, page }) => {
    await app.open();
    await app.navigate('Refresh & Swipe');
    await expect(app.title).toHaveText('Refresh & Swipe');
    card = page.locator('[data-automation-id="swipe-card"]');
    await card.scrollIntoViewIfNeeded();
  });

  test('dragging left reveals the right items without selecting text', async ({ app, page }) => {
    await drag(page, card, -220, 0);
    await settle(app, card);

    await expect(card).toHaveAttribute('data-swipe-open', 'true');
    await expect(card.locator('.maui-swipe-item', { hasText: 'Delete' })).toBeVisible();
    await expect(card.locator('.maui-swipe-item', { hasText: 'Flag' })).toBeVisible();
    expect((await offset(card)).x).toBeLessThan(-100);
    expect(await selection(page)).toBe('');
    await expect(app.label('SwipeEnded: Left, open: True')).toBeVisible();
  });

  test('the items are uncovered as the content slides, not shown whole', async ({ app, page }) => {
    // The card's content has no background: only the strip the surface has left may show the items.
    const box = (await card.boundingBox())!;
    const x = box.x + box.width / 2, y = box.y + box.height / 2;
    await page.mouse.move(x, y);
    await page.mouse.down();
    await page.mouse.move(x - 40, y, { steps: 8 });
    await expect.poll(async () => (await offset(card)).x).toBeLessThan(-20);
    const hits = await page.evaluate(([right, mid]) => ({
      revealed: !!document.elementFromPoint(right - 5, mid)?.closest('.maui-swipe-items'),
      covered: !!document.elementFromPoint(right - 120, mid)?.closest('.maui-swipe-items'),
    }), [box.x + box.width, y]);
    await page.mouse.up();
    expect(hits.revealed).toBe(true);
    expect(hits.covered).toBe(false);
  });

  test('invoking an item runs its command and closes the view', async ({ app, page }) => {
    await drag(page, card, -220, 0);
    await settle(app, card);
    await card.locator('.maui-swipe-item', { hasText: 'Delete' }).click();

    await expect(app.label('🗑️ Deleted!')).toBeVisible();
    await expect(card).not.toHaveAttribute('data-swipe-open', 'true');
    await settle(app, card);
    expect(await offset(card)).toEqual({ x: 0, y: 0 });
    await expect(card.locator('.maui-swipe-items')).toBeHidden();
  });

  test('dragging right reveals the left items', async ({ app, page }) => {
    await drag(page, card, 200, 0);
    await settle(app, card);
    await expect(card.locator('.maui-swipe-item', { hasText: 'Archive' })).toBeVisible();
    expect((await offset(card)).x).toBeGreaterThan(40);

    await card.locator('.maui-swipe-item', { hasText: 'Archive' }).click();
    await expect(app.label('✅ Archived!')).toBeVisible();
  });

  test('a short drag snaps back closed', async ({ app, page }) => {
    await drag(page, card, -20, 0);
    await settle(app, card);
    await expect(card).not.toHaveAttribute('data-swipe-open', 'true');
    expect(await offset(card)).toEqual({ x: 0, y: 0 });
  });

  test('dragging an open view back past closed stops there', async ({ app, page }) => {
    await drag(page, card, -220, 0);
    await settle(app, card);
    await drag(page, card, 440, 0);
    await settle(app, card);
    await expect(card).not.toHaveAttribute('data-swipe-open', 'true');
    expect(await offset(card)).toEqual({ x: 0, y: 0 });
    await expect(card.locator('.maui-swipe-item', { hasText: 'Archive' })).toHaveCount(0);
  });

  test('a drag along an axis without items reaches a pan around the SwipeView', async ({ app, page }) => {
    const nested = page.locator('[data-automation-id="swipe-in-pan"]');
    // A quick drag: its first move passes both the SwipeView's slop and the outer pan's (smaller)
    // one, so the SwipeView decides first and has to hand the vertical drag on.
    await drag(page, nested, 0, 50, 4);
    await expect(app.label(/^Outer pan: \d+ px down$/)).toBeVisible();
    await expect(nested).not.toHaveAttribute('data-swipe-open', 'true');

    // Along the swipe axis the SwipeView takes the drag and the outer pan never starts.
    const before = await app.label(/^Outer pan:/).textContent();
    await drag(page, nested, -200, 0);
    await settle(app, nested);
    await expect(nested).toHaveAttribute('data-swipe-open', 'true');
    await expect(app.label(/^Outer pan:/)).toHaveText(before!);
  });

  test('a vertical drag is left to the page', async ({ app, page }) => {
    // Only horizontal items: touch screens keep vertical scrolling, and a vertical drag never opens it.
    await expect(card.locator(':scope > .maui-swipe-surface')).toHaveCSS('touch-action', 'pan-y');
    await drag(page, card, 0, 60);
    await settle(app, card);
    await expect(card).not.toHaveAttribute('data-swipe-open', 'true');
    expect(await offset(card)).toEqual({ x: 0, y: 0 });
  });

  test('a tap on the open content closes it without clicking through', async ({ app, page }) => {
    await drag(page, card, -220, 0);
    await settle(app, card);
    await card.locator(':scope > .maui-swipe-surface').click({ position: { x: 20, y: 20 } });
    await settle(app, card);
    await expect(card).not.toHaveAttribute('data-swipe-open', 'true');
    await expect(app.label('🗑️ Deleted!')).toHaveCount(0);
  });

  test('a press outside closes it', async ({ app, page }) => {
    await drag(page, card, 200, 0);
    await settle(app, card);
    await expect(card).toHaveAttribute('data-swipe-open', 'true');
    await app.label('SwipeView').click();
    await expect(card).not.toHaveAttribute('data-swipe-open', 'true');
  });

  test('Open and Close from code', async ({ app }) => {
    await app.button('Open right').click();
    await settle(app, card);
    await expect(card.locator('.maui-swipe-item', { hasText: 'Delete' })).toBeVisible();
    expect((await offset(card)).x).toBeLessThan(-100);

    await app.button('Open left').click();
    await settle(app, card);
    await expect(card.locator('.maui-swipe-item', { hasText: 'Archive' })).toBeVisible();
    expect((await offset(card)).x).toBeGreaterThan(40);

    await app.button('Close').click();
    await settle(app, card);
    expect(await offset(card)).toEqual({ x: 0, y: 0 });
    await expect(card).not.toHaveAttribute('data-swipe-open', 'true');
  });

  test('Execute mode runs the first item on a full swipe', async ({ app, page }) => {
    const row = page.locator('[data-automation-id="swipe-execute"]');
    const box = (await row.boundingBox())!;
    await drag(page, row, box.width * 0.8, 0);
    await expect(app.label('Removed by a full swipe')).toBeVisible();
    await settle(app, row);
    expect(await offset(row)).toEqual({ x: 0, y: 0 });
  });

  test('a SwipeItemView hosts working buttons and RemainOpen keeps it open', async ({ app, page }) => {
    const row = page.locator('[data-automation-id="swipe-execute"]');
    await drag(page, row, -200, 0);
    await settle(app, row);
    const increase = row.locator('[data-automation-id="swipe-increase"]');
    await increase.click();
    await increase.click();
    await expect(app.label('Quantity: 3')).toBeVisible();
    await expect(row).toHaveAttribute('data-swipe-open', 'true');
  });

  test('text outside a SwipeView stays selectable', async ({ app, page }) => {
    await drag(page, card, -220, 0);
    await settle(app, card);
    // Selected with a mouse drag across the heading, like a person would.
    const heading = app.label('RefreshView');
    await heading.scrollIntoViewIfNeeded();
    const box = (await heading.boundingBox())!;
    await page.mouse.move(box.x + 1, box.y + box.height / 2);
    await page.mouse.down();
    await page.mouse.move(box.x + box.width - 1, box.y + box.height / 2, { steps: 8 });
    await page.mouse.up();
    expect(await selection(page)).toContain('RefreshView');
  });
});
