import { test, expect } from '../fixtures';

test('The map batches pin additions, replacements and removals', async ({ app, page }) => {
  // Count calls at the interop boundary. The same markers end up on screen
  // whether the backend sends 200 growing lists or just the final one.
  await page.route('**/maui-web-maps.js*', route => {
    const original = new URL(route.request().url());
    original.searchParams.set('original', '1');
    const url = JSON.stringify(original.href);
    return route.fulfill({ contentType: 'text/javascript', body: `
      export * from ${url};
      import { setPins as apply } from ${url};
      export function setPins(host, json) {
        host.dataset.pinSyncs = Number(host.dataset.pinSyncs ?? 0) + 1;
        apply(host, json);
      }
    ` });
  }, { times: 1 });
  await page.route('https://tile.openstreetmap.org/**', route => route.fulfill({ status: 204 }));

  await app.open();
  await app.navigate('Maps');
  const map = page.locator('.maui-map');
  const markers = map.locator('.leaflet-marker-icon');
  await expect(markers).toHaveCount(4);
  await expect(map).toHaveAttribute('data-pin-syncs', /\d+/);
  const initial = Number(await map.getAttribute('data-pin-syncs'));

  const add = page.getByRole('button', { name: 'Add 200 pins' });
  await add.click();
  await expect(markers).toHaveCount(204);
  await expect(map).toHaveAttribute('data-pin-syncs', String(initial + 1));

  // The sample removes the old crowd and adds a new one in the same click.
  await add.click();
  await expect(map).toHaveAttribute('data-pin-syncs', String(initial + 2));
  await expect(markers).toHaveCount(204);

  await page.getByRole('button', { name: 'Remove them' }).click();
  await expect(markers).toHaveCount(4);
  await expect(map).toHaveAttribute('data-pin-syncs', String(initial + 3));

  // Editing a tracked pin should still update that marker on its own.
  const bigBen = markers.and(map.getByTitle('Big Ben'));
  const position = () => bigBen.evaluate(el => getComputedStyle(el).transform);
  const before = await position();
  await page.getByRole('button', { name: 'Move Big Ben' }).click();
  await expect.poll(position).not.toBe(before);
  await expect(map).toHaveAttribute('data-pin-syncs', String(initial + 3));

  await page.getByRole('button', { name: 'Show Big Ben info' }).click();
  await expect(map.locator('.maui-map-info-label')).toHaveText('Big Ben');
});
