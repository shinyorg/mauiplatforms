import { test, expect, type App } from '../fixtures';
import type { Page } from '@playwright/test';

// Push, pop and modal transitions (Platform/WebPageTransition.cs, maui-web.js pageTransition). Each step taps a
// button from inside the page and reads the DOM as soon as the transition starts (in the same turn for a
// NavigationPage, whose tap navigates synchronously; a frame or so later for Shell's GoToAsync), so the snapshot sees
// it however slow the test machine is.

/** What a page element looks like at a moment of a transition. */
type PageState = {
  text: string;
  /** The translate keyframes of its running animations, first and last. */
  translate: string[];
  inert: boolean;
  ariaHidden: string | null;
  pointerEvents: string;
  zIndex: string;
  transitioning: boolean;
};

type Snapshot = { pages: PageState[]; layers: PageState[] };

/**
 * Clicks the visible button named `name` and snapshots the content area of `host` (and the modal layers) once
 * something there animates or comes or goes; after a second when nothing does.
 */
function clickAndSnapshot(page: Page, name: string, host = '.maui-nav-content'): Promise<Snapshot> {
  return page.evaluate(async ({ name, host }) => {
    const visible = (e: Element) => (e as HTMLElement).offsetParent !== null || getComputedStyle(e).position === 'fixed';
    const button = [...document.querySelectorAll<HTMLElement>('button, [role="button"]')]
      .filter(b => visible(b) && !b.closest('[inert]'))
      .find(b => (b.getAttribute('aria-label') ?? b.textContent ?? '').trim() === name);
    if (!button) throw new Error(`no button '${name}'`);
    const content = [...document.querySelectorAll(host)].filter(visible).pop()!;
    const elements = () => [...content.children, ...document.querySelectorAll('.maui-modal-layer, .maui-modal-backdrop')];
    const before = elements();
    const started = () => {
      const now = elements();
      return now.length !== before.length || now.some((e, i) => e !== before[i])
        || now.some(e => e.getAnimations().some(a => a.playState === 'running'));
    };
    button.click();
    for (const end = performance.now() + 1000; !started() && performance.now() < end;)
      await new Promise(requestAnimationFrame);

    const state = (e: Element): PageState => {
      const el = e as HTMLElement;
      const translate = el.getAnimations()
        .filter(a => a.playState === 'running')
        .flatMap(a => {
          const frames = (a.effect as KeyframeEffect).getKeyframes();
          return [frames[0], frames[frames.length - 1]].map(f => String(f.translate ?? ''));
        });
      return {
        text: el.innerText.slice(0, 200),
        translate,
        inert: el.inert,
        ariaHidden: el.getAttribute('aria-hidden'),
        pointerEvents: el.style.pointerEvents,
        zIndex: el.style.zIndex,
        transitioning: el.classList.contains('maui-page-transition'),
      };
    };
    return {
      pages: [...content.children].map(state),
      layers: [...document.querySelectorAll('.maui-modal-layer, .maui-modal-backdrop')].map(state),
    };
  }, { name, host });
}

/** The pages in the content area: none animating, none left disabled. */
async function settledPages(page: Page, host = '.maui-nav-content') {
  return page.evaluate(host => {
    const visible = (e: Element) => (e as HTMLElement).offsetParent !== null;
    const content = [...document.querySelectorAll(host)].filter(visible).pop()!;
    return [...content.children].map(e => {
      const el = e as HTMLElement;
      const busy = el.getAnimations().length > 0 || el.inert || el.style.pointerEvents === 'none'
        || el.classList.contains('maui-page-transition') || el.hasAttribute('aria-hidden');
      return busy ? 'busy' : 'idle';
    });
  }, host);
}

async function openNavigationDemo(app: App) {
  await app.open();
  await app.navigate('Navigation');
  await expect(app.title).toHaveText('Nav Depth 1');
  await expect.poll(() => settledPages(app.page)).toEqual(['idle']);
}

test.describe('page transitions', () => {
  test('push slides the new page in over the old one, which takes no input', async ({ app, page }) => {
    await openNavigationDemo(app);
    const snapshot = await clickAndSnapshot(page, 'Push Page (→ Depth 2)');
    expect(snapshot.pages).toHaveLength(2);
    const [outgoing, incoming] = snapshot.pages;
    expect(outgoing.text).toContain('Depth 1');
    expect(outgoing.translate).toEqual(['0px', '-30%']);
    expect(outgoing.inert).toBe(true);
    expect(outgoing.ariaHidden).toBe('true');
    expect(outgoing.pointerEvents).toBe('none');
    expect(incoming.text).toContain('Depth 2');
    expect(incoming.translate).toEqual(['100%', '0px']);
    expect(incoming.inert).toBe(false);

    // Once it ends the old page is gone and nothing is left disabled or styled.
    await expect.poll(() => settledPages(page)).toEqual(['idle']);
    await expect(app.title).toHaveText('Nav Depth 2');
  });

  test('pop slides the top page out over the one it reveals', async ({ app, page }) => {
    await openNavigationDemo(app);
    await app.button('Push Page (→ Depth 2)').click();
    await expect.poll(() => settledPages(page)).toEqual(['idle']);

    const snapshot = await clickAndSnapshot(page, 'Back');
    expect(snapshot.pages).toHaveLength(2);
    const [outgoing, incoming] = snapshot.pages;
    expect(outgoing.text).toContain('Depth 2');
    expect(outgoing.translate).toEqual(['0px', '100%']);
    // The page leaving was appended first, so it is raised to stay on top.
    expect(outgoing.zIndex).toBe('1');
    expect(outgoing.inert).toBe(true);
    expect(incoming.text).toContain('Depth 1');
    expect(incoming.translate).toEqual(['-30%', '0px']);

    await expect.poll(() => settledPages(page)).toEqual(['idle']);
    await expect(app.title).toHaveText('Nav Depth 1');
  });

  test('a push waits for the one before it to finish', async ({ app, page }) => {
    await openNavigationDemo(app);
    await clickAndSnapshot(page, 'Push Page (→ Depth 2)');
    // Depth 2 is already interactive while it slides in; its push is queued until the first one is done.
    const snapshot = await clickAndSnapshot(page, 'Push Page (→ Depth 3)');
    expect(snapshot.pages.map(p => p.text.match(/Depth (\d)/)?.[1])).toEqual(['1', '2']);
    await expect(app.title).toHaveText('Nav Depth 3');
    await expect.poll(() => settledPages(page)).toEqual(['idle']);
  });

  test('quick browser Backs leave only the root page', async ({ app, page }) => {
    await openNavigationDemo(app);
    await app.button('Push Page (→ Depth 2)').click();
    await app.button('Push Page (→ Depth 3)').click();
    await expect(app.title).toHaveText('Nav Depth 3');
    await expect.poll(() => page.evaluate(() => history.state?.mauiDepth ?? null)).toBe(2);

    await page.goBack({ waitUntil: 'commit' });
    await page.goBack({ waitUntil: 'commit' });
    await expect(app.title).toHaveText('Nav Depth 1');
    await expect.poll(() => settledPages(page)).toEqual(['idle']);
    await expect(app.label('📍 Page at Depth 1')).toBeVisible();
  });

  test('right to left mirrors the slide', async ({ app, page }) => {
    await openNavigationDemo(app);
    // What WindowHandler does for FlowDirection.RightToLeft.
    await page.evaluate(() => document.querySelector('.maui-window')!.setAttribute('dir', 'rtl'));
    const snapshot = await clickAndSnapshot(page, 'Push Page (→ Depth 2)');
    expect(snapshot.pages[0].translate).toEqual(['0px', '30%']);
    expect(snapshot.pages[1].translate).toEqual(['-100%', '0px']);
    await expect.poll(() => settledPages(page)).toEqual(['idle']);
  });

  test('no animation when the user prefers reduced motion', async ({ app, page }) => {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await openNavigationDemo(app);
    const snapshot = await clickAndSnapshot(page, 'Push Page (→ Depth 2)');
    expect(snapshot.pages).toHaveLength(1);
    expect(snapshot.pages[0].text).toContain('Depth 2');
    expect(snapshot.pages[0].translate).toEqual([]);
  });

  test('Shell push and pop slide', async ({ app, page }) => {
    await app.open();
    await app.navigate('Shell Navigation');
    await app.button('Launch Shell App').click();
    await expect(app.label('🏠 Welcome Home')).toBeVisible();
    const backdrop = page.locator('.maui-flyout-backdrop').filter({ visible: true });
    await backdrop.click({ position: { x: 1200, y: 400 } });
    await expect(backdrop).toBeHidden();
    const host = '.maui-shell .maui-nav-content';
    await expect.poll(() => settledPages(page, host)).toEqual(['idle']);

    let snapshot = await clickAndSnapshot(page, 'GoToAsync → Details?id=42&name=Widget', host);
    expect(snapshot.pages.map(p => p.translate)).toEqual([['0px', '-30%'], ['100%', '0px']]);
    await expect.poll(() => settledPages(page, host)).toEqual(['idle']);
    await expect(app.label('ID: 42')).toBeVisible();

    snapshot = await clickAndSnapshot(page, 'Back', host);
    expect(snapshot.pages.map(p => p.translate)).toEqual([['0px', '100%'], ['-30%', '0px']]);
    await expect.poll(() => settledPages(page, host)).toEqual(['idle']);
    await expect(app.label('🏠 Welcome Home')).toBeVisible();
  });
});

test.describe('modal transitions', () => {
  test.beforeEach(async ({ app }) => {
    await app.open();
    await app.navigate('Modal Pages');
  });

  test('a full-window modal slides up, and down when dismissed', async ({ app, page }) => {
    let snapshot = await clickAndSnapshot(page, 'Full-Window Modal');
    expect(snapshot.layers).toHaveLength(1);
    expect(snapshot.layers[0].translate).toEqual(['0px 100%', '0px']);
    await app.settled('.maui-modal-layer');

    snapshot = await clickAndSnapshot(page, 'Dismiss');
    // Still on screen while it slides away, but no longer taking input.
    expect(snapshot.layers).toHaveLength(1);
    expect(snapshot.layers[0].translate).toEqual(['0px', '0px 100%']);
    expect(snapshot.layers[0].pointerEvents).toBe('none');
    await expect(page.locator('.maui-modal-layer')).toHaveCount(0);
    await expect(app.label(/was dismissed/)).toBeVisible();
  });

  test('a dialog modal fades in and out', async ({ app, page }) => {
    let snapshot = await clickAndSnapshot(page, 'Dialog Modal (Default)');
    expect(snapshot.layers).toHaveLength(1);
    await app.settled('.maui-modal-backdrop');
    await page.locator('.maui-modal-backdrop').click({ position: { x: 5, y: 5 } });
    await expect(page.locator('.maui-modal-backdrop')).toHaveCount(0);
    await expect(app.label('Default dialog was dismissed.')).toBeVisible();
  });
});
