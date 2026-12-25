import { test, expect } from '../fixtures';

// UseSkiaSharpWeb starts importing maui-web-skiasharp.js while the app starts, but a page with an SKCanvasView can be
// shown before the import finishes. Mapping the view's properties then asks for a draw.
test('an SKCanvasView shown before its script has loaded draws once it has', async ({ app, page }) => {
  let release!: () => void;
  const held = new Promise<void>(resolve => { release = resolve; });
  await page.route(/maui-web-skiasharp[^/]*\.js/, async route => {
    await held;
    await route.continue();
  });

  await app.open();
  await app.navigate('SkiaSharp');
  const canvas = page.locator('canvas.maui-skia-canvas-view').first();
  await expect(canvas).toBeVisible();

  release();
  await expect.poll(() => canvas.evaluate(c => {
    const { width, height } = c as HTMLCanvasElement;
    if (!width || !height) return false;
    const data = (c as HTMLCanvasElement).getContext('2d')!.getImageData(0, 0, width, height).data;
    return data.some((value, i) => i % 4 === 3 && value > 0);
  })).toBe(true);
});
