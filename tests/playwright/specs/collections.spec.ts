import { test, expect } from '../fixtures';

test.describe('CollectionView', () => {
  test.beforeEach(async ({ app }) => {
    await app.open();
    await app.navigate('Collection View');
  });

  test('selection raises SelectionChanged', async ({ app }) => {
    await app.button('Item 3 — 🟡 Pending review').click();
    await expect(app.label(/^Selected: Item 3/)).toBeVisible();
  });

  test('filtering rebuilds the list', async ({ app, page }) => {
    await expect(app.label('Showing 50 items')).toBeVisible();
    await page.getByPlaceholder('Filter items...').fill('Item 4');
    await expect(app.label('Showing 11 items')).toBeVisible();
  });

  test('10,000 items are virtualized and ScrollTo reaches either end', async ({ app, page }) => {
    await page.locator('select.maui-picker').first().selectOption('10K Virtual');
    await expect(app.label(/^10,000 items generated/)).toBeVisible();
    await expect(app.label('Item #1')).toBeInViewport();
    // Only the rows near the viewport exist in the DOM.
    await expect.poll(() => app.content.locator('.maui-collection-item').count()).toBeLessThan(200);
    const list = app.content.locator('.maui-collection');
    await expect(list.locator('[aria-posinset="1"]')).toHaveAttribute('aria-setsize', '10000');

    await app.button('Jump to #10000').click();
    await expect(app.label('Position: #10000')).toBeVisible();
    await expect(app.label('Item #10000')).toBeInViewport();
    await expect(app.label('Total: 10,000 items')).toBeAttached();
    await expect.poll(() => app.content.locator('.maui-collection-item').count()).toBeLessThan(200);

    // A recycled row still selects the item it now shows.
    await app.label('Item #9990').click();
    await expect(app.label('Selected: Item #9990')).toBeVisible();

    await app.button('Jump to #1').click();
    await expect(app.label('Item #1')).toBeInViewport();
  });

  test('scrolling through 10,000 items keeps rows contiguous', async ({ app, page }) => {
    await page.locator('select.maui-picker').first().selectOption('10K Virtual');
    await expect(app.label('Item #1')).toBeInViewport();
    const list = app.content.locator('.maui-collection');
    for (const fraction of [0.25, 0.5, 0.75, 1]) {
      await list.evaluate((el, f) => { el.scrollTop = (el.scrollHeight - el.clientHeight) * f; }, fraction);
      // Whatever is on screen is a run of consecutive items with no gaps or overlaps.
      await expect.poll(() => list.evaluate(el => {
        const box = el.getBoundingClientRect();
        const rows = [...el.querySelectorAll(':scope > .maui-collection-item')]
          .map(r => ({ r: r.getBoundingClientRect(), i: Number(r.getAttribute('aria-posinset')) }))
          .filter(({ r }) => r.height > 0 && r.bottom > box.top && r.top < box.bottom)
          .sort((a, b) => a.i - b.i);
        if (rows.length < 5) return 'too few rows: ' + rows.length;
        for (let k = 1; k < rows.length; k++) {
          if (rows[k].i !== rows[k - 1].i + 1) return `gap between #${rows[k - 1].i} and #${rows[k].i}`;
          if (Math.abs(rows[k].r.top - rows[k - 1].r.bottom) > 1.5) return `rows #${rows[k - 1].i}/#${rows[k].i} don't meet`;
        }
        return 'ok';
      })).toBe('ok');
    }
  });

  test('a short list asks only for the height of its rows', async ({ page }) => {
    await page.locator('select.maui-picker').first().selectOption('Sized to Content');
    const card = page.locator('[data-automation-id="shortListCard"]');
    await expect(card.locator('.maui-collection-item')).toHaveCount(3);
    // The card is centered in a much taller area; it should wrap the rows (plus its padding and
    // border), not stretch to the space the list was offered.
    await expect.poll(() => card.evaluate(c => {
      const items = [...c.querySelectorAll('.maui-collection-item')];
      const rows = items.at(-1)!.getBoundingClientRect().bottom - items[0].getBoundingClientRect().top;
      return Math.round(c.getBoundingClientRect().height - rows);
    })).toBeLessThanOrEqual(24);
  });

  test('MeasureFirstItem gives every row the first row\'s height', async ({ page }) => {
    await page.locator('select.maui-picker').first().selectOption('Measure First Item');
    const list = page.locator('[data-automation-id="measureFirstList"]');
    const heights = () => list.locator('.maui-collection-item:not(.maui-recycled)').evaluateAll(rows =>
      [...new Set(rows.map(r => Math.round(r.getBoundingClientRect().height)))]);
    await expect(list.getByText('Row 2', { exact: true })).toBeVisible();
    expect(await heights()).toEqual([42]);

    // Recycled rows too.
    await list.evaluate(el => { el.scrollTop = 42 * 100; });
    await expect(list.getByText('Row 102', { exact: true })).toBeVisible();
    expect(await heights()).toEqual([42]);
  });

  // A list with a HeightRequest inside a page ScrollView (the .NET MAUI Gallery's "Load more as people
  // scroll"). It is offered infinite height, and used to measure as unbounded: every item was realized,
  // the arrange at 320px released all but the visible ones, and the churn re-measured the page in a
  // loop, leaving rows stacked unpositioned at the top, the list jumping, or blank.
  test('a load-more list in a scrolling page stays virtualized while scrolled quickly', async ({ app, page }) => {
    await page.locator('select.maui-picker').first().selectOption('Load More');
    const list = page.locator('[data-automation-id="load-more-collection"]');
    await expect(list.getByText('Order #1001', { exact: true })).toBeVisible();
    await list.scrollIntoViewIfNeeded();
    const box = (await list.boundingBox())!;
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);

    // Quick wheel scrolling to the end, through every page load.
    const live = list.locator('.maui-collection-item:not(.maui-recycled)');
    let most = 0;
    await expect(async () => {
      for (let i = 0; i < 20; i++) {
        await page.mouse.wheel(0, 240);
        await page.waitForTimeout(10);
      }
      most = Math.max(most, await live.count());
      await expect(app.label('All 100 orders loaded')).toBeVisible({ timeout: 1000 });
    }).toPass({ timeout: 30_000 });

    // The list rests on its last rows (the page around it may have scrolled on: wheel scrolling chains
    // to it once the list reaches its end).
    const last = list.locator('.maui-collection-item:not(.maui-recycled)', { hasText: 'Order #1100' });
    await expect(async () => {
      await page.mouse.wheel(0, 600);
      expect(await last.evaluate(row => {
        const r = row.getBoundingClientRect(), l = row.parentElement!.getBoundingClientRect();
        return r.top >= l.top - 1 && r.bottom <= l.bottom + 1;
      }, undefined, { timeout: 1000 })).toBe(true);
    }).toPass({ timeout: 15_000 });
    await page.waitForTimeout(500);

    // About a viewport's worth of rows (320px at ~55px, plus overscan), never the whole list.
    expect(most).toBeLessThanOrEqual(30);
    expect(await live.count()).toBeLessThanOrEqual(30);
    // Every live row is positioned, and no two share a position.
    const tops = await live.evaluateAll(rows => rows.map(r => (r as HTMLElement).style.top));
    expect(tops.filter(t => !t)).toEqual([]);
    expect(new Set(tops).size).toBe(tops.length);
    // Once per page: 20, 40, 60 and 80 items, plus once at 100, where the sample has nothing left to load.
    await expect(app.label(/^Threshold reached [45] time\(s\)$/)).toBeVisible();
  });

  test('grouped lists show group headers and the footer', async ({ app, page }) => {
    await page.locator('select.maui-picker').first().selectOption('Grouped');
    await expect(app.label('🐱 Cats')).toBeVisible();
    await app.label('Siamese').click();
    await expect(app.label('Selected: Siamese')).toBeVisible();
    const list = app.content.locator('.maui-collection');
    await list.evaluate(el => { el.scrollTop = el.scrollHeight; });
    await expect(app.label('🐠 Fish')).toBeAttached();
    await expect(app.label('17 animals in 4 groups')).toBeInViewport();
  });
});

test.describe('CarouselView & IndicatorView', () => {
  test('indicator dots move the carousel', async ({ app, page }) => {
    await app.open();
    await app.navigate('Carousel & Indicators');
    const dots = page.locator('.maui-indicator-view button').filter({ visible: true });
    await expect.poll(() => dots.count()).toBeGreaterThan(1);
    await dots.nth(2).click();
    await expect(dots.nth(2)).toHaveAttribute('aria-selected', 'true');
  });

  test('swiping updates Position, and Loop wraps past either end', async ({ app, page }) => {
    await app.open();
    await app.navigate('Carousel & Indicators');
    const carousel = app.content.locator('.maui-carousel');
    const swipe = (pages: number) => carousel.evaluate((el, n) => el.scrollBy({ left: el.clientWidth * n, behavior: 'instant' }), pages);
    // The text of the slide at the carousel's centre (Loop realizes several copies of each slide).
    const shown = () => carousel.evaluate(el => {
      const r = el.getBoundingClientRect();
      return document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2)?.closest('.maui-collection-item')?.textContent ?? '';
    });

    await swipe(1);
    await expect(app.label('Position: 1')).toBeVisible();
    await swipe(-1);
    await expect(app.label('Position: 0')).toBeVisible();

    await app.content.getByRole('switch').click();
    // Looping starts from the middle copy of the slides.
    await expect.poll(() => carousel.evaluate(el => el.scrollLeft / el.clientWidth)).toBeGreaterThan(4);
    await swipe(-1);
    await expect(app.label('Position: 3')).toBeVisible();
    await expect.poll(shown).toContain('🚀 Deploy');
    await app.button('Next ▶').click();
    await expect(app.label('Position: 0')).toBeVisible();
    await expect.poll(shown).toContain('🌄 Welcome');
    // Five copies of four slides, but only the pages within two of the current one have views.
    await expect.poll(() => carousel.locator('.maui-collection-item:not(.maui-recycled)').count()).toBeLessThanOrEqual(6);
  });
});
