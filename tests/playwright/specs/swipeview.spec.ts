import { test, expect, type Page, type Locator } from '../fixtures';

// SwipeView on the Refresh & Swipe page: Archive on the left, Delete and Flag on the right. The
// swipes are genuine mouse drags, as a desktop user would make them.

async function drag(page: Page, target: Locator, dx: number, dy = 0) {
  const box = (await target.boundingBox())!;
  const x = box.x + box.width / 2, y = box.y + box.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x + dx, y + dy, { steps: 12 });
  await page.mouse.up();
}

const selectedText = (page: Page) => page.evaluate(() => window.getSelection()?.toString() ?? '');

test.describe('SwipeView', () => {
  test.beforeEach(async ({ app }) => {
    await app.open();
    await app.navigate('Refresh & Swipe');
  });

  test('a drag reveals the items without selecting text, and an item runs and closes', async ({ app, page }) => {
    const swipe = page.locator('.maui-swipe-view');
    const archive = swipe.getByRole('button', { name: 'Archive' });
    await expect(archive).toBeHidden();

    await drag(page, swipe, 200);
    await expect(archive).toBeVisible();
    await expect(swipe).toHaveClass(/maui-swipe-open/);
    expect(await selectedText(page)).toBe('');

    await archive.click();
    await expect(app.label('✅ Archived!')).toBeVisible();
    await expect(swipe).not.toHaveClass(/maui-swipe-open/);
    await expect(archive).toBeHidden();
  });

  test('the other side reveals its items, and a short drag springs back', async ({ page }) => {
    const swipe = page.locator('.maui-swipe-view');
    await drag(page, swipe, -30);
    await expect(swipe).not.toHaveClass(/maui-swipe-open/);

    await drag(page, swipe, -220);
    await expect(swipe.getByRole('button', { name: 'Delete' })).toBeVisible();
    await expect(swipe.getByRole('button', { name: 'Flag' })).toBeVisible();
    expect(await selectedText(page)).toBe('');

    // A tap on the content closes the open view rather than reaching the content.
    await swipe.locator('.maui-swipe-surface').click();
    await expect(swipe).not.toHaveClass(/maui-swipe-open/);
  });

  test('dragging an open view back past closed stops there instead of opening the other side', async ({ page }) => {
    const swipe = page.locator('.maui-swipe-view');
    await drag(page, swipe, -220);
    await expect(swipe.getByRole('button', { name: 'Delete' })).toBeVisible();
    await drag(page, swipe, 400);
    await expect(swipe).not.toHaveClass(/maui-swipe-open/);
    await expect(swipe.getByRole('button', { name: 'Archive' })).toBeHidden();
  });

  test('a vertical drag does not swipe', async ({ page }) => {
    const swipe = page.locator('.maui-swipe-view');
    await drag(page, swipe, 10, 60);
    await expect(swipe).not.toHaveClass(/maui-swipe-open/);
  });

  test('Open and Close work from code', async ({ app, page }) => {
    const swipe = page.locator('.maui-swipe-view');
    await app.button('Open right items').click();
    await expect(swipe.getByRole('button', { name: 'Delete' })).toBeVisible();
    await app.button('Close').click();
    await expect(swipe).not.toHaveClass(/maui-swipe-open/);
    await expect(swipe.getByRole('button', { name: 'Delete' })).toBeHidden();
  });
});
