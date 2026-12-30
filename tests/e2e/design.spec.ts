import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';

const info = { product: 'CraftOS', apiVersion: 'v1' };
const statusText = {
  loading: 'Verbindung wird geprüft',
  ready: 'System-API bereit. Produkt CraftOS, Schnittstelle v1.',
  degraded: 'System-API erreichbar, nicht bereit. Produkt CraftOS, Schnittstelle v1.',
  unreachable: 'System-API nicht erreichbar'
};

test('keyboard can skip to content and retry without losing focus', async ({ page }) => {
  let requests = 0;
  let release!: () => void;
  const pending = new Promise<void>((resolve) => { release = resolve; });
  await page.route('**/api/v1/system/info', async (route) => {
    requests++;
    if (requests === 1) await route.fulfill({ status: 503, body: 'internal details' });
    else {
      await pending;
      await route.fulfill({ json: info });
    }
  });
  await page.route('**/health/ready', (route) => route.fulfill({ body: 'Healthy' }));
  await page.goto('/');
  const status = page.getByRole('status');
  const retry = page.getByRole('button', { name: 'Verbindung erneut prüfen' });
  try {
    await expect(status).toContainText(statusText.unreachable);
    await expect(page.getByText('internal details')).toHaveCount(0);
    await page.keyboard.press('Tab');
    const skip = page.getByRole('link', { name: 'Zum Inhalt' });
    await expect(skip).toBeFocused();
    expect(await skip.evaluate((el) => getComputedStyle(el).outlineStyle)).toBe('solid');
    await page.keyboard.press('Enter');
    await expect(page.getByRole('main')).toBeFocused();
    await page.keyboard.press('Tab');
    await expect(retry).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(status).toContainText(statusText.loading);
    await expect(retry).toBeDisabled();
    await expect(retry).toBeFocused();
    await page.keyboard.press('Enter');
    await expect.poll(() => requests).toBe(2);
  } finally {
    release();
  }
  await expect(status).toContainText(statusText.ready);
  await expect(retry).toBeEnabled();
  await expect(retry).toBeFocused();
  expect(requests).toBe(2);
});

test('at 320 CSS pixels the status and action fit without horizontal scrolling', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 600 });
  await page.route('**/api/v1/system/info', (route) => route.fulfill({ json: info }));
  await page.route('**/health/ready', (route) => route.fulfill({ status: 503, body: 'Unhealthy' }));
  await page.goto('/');
  await expect(page.getByRole('status')).toContainText(statusText.degraded);
  const action = page.getByRole('button', { name: 'Verbindung erneut prüfen' });
  await expect(action).toBeInViewport();
  expect((await action.boundingBox())!.height).toBeGreaterThanOrEqual(44);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
});

for (const state of ['loading', 'ready', 'degraded', 'unreachable'] as const) {
  test(`axe finds no automated A/AA violations in the ${state} state`, async ({ page }) => {
    let release!: () => void;
    const pending = new Promise<void>((resolve) => { release = resolve; });
    await page.route('**/api/v1/system/info', async (route) => {
      if (state === 'loading') await pending;
      if (state === 'unreachable') await route.fulfill({ status: 503, body: 'internal details' });
      else await route.fulfill({ json: info });
    });
    await page.route('**/health/ready', (route) => state === 'degraded'
      ? route.fulfill({ status: 503, body: 'Unhealthy' }) : route.fulfill({ body: 'Healthy' }));
    try {
      await page.goto('/');
      await expect(page.getByRole('status')).toContainText(statusText[state]);
      await page.addScriptTag({ content: axeCore.source });
      const findings = await page.evaluate(async () => {
        const axe = (window as Window & { axe?: typeof import('axe-core') }).axe;
        if (!axe) throw new Error('axe did not load');
        const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
        return {
          passes: report.passes.length,
          violations: report.violations.map(({ id, nodes }) => ({ id, targets: nodes.map((node) => node.target) })),
          contrastChecked: report.passes.some(({ id }) => id === 'color-contrast')
        };
      });
      expect(findings.passes).toBeGreaterThan(0);
      expect(findings.violations).toEqual([]);
      expect(findings.contrastChecked).toBe(true);
    } finally {
      release();
    }
  });
}

test('keeps the signed-out appearance on reload and across both public pages', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'dark', reducedMotion: 'reduce' });
  await page.setViewportSize({ width: 320, height: 680 });
  await page.goto('/mandanten');
  const mode = page.getByRole('switch', { name: 'Dunkelmodus' });
  await expect(mode).not.toBeChecked();
  await mode.press('Space');
  await expect(mode).toBeChecked();
  await page.reload();
  await expect(mode).toBeChecked();
  await page.addStyleTag({ content: 'html { font-size: 200% }' });
  await expect(page.getByLabel('Lokaler Zugang')).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.getByRole('link', { name: 'Systemstatus' }).click();
  await expect(mode).toBeChecked();
  await mode.click();
  await expect(mode).not.toBeChecked();
});

test('allows theme changes when browser storage is unavailable', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(window, 'localStorage', { get() { throw new Error('Storage disabled'); } });
  });
  await page.goto('/mandanten');
  const mode = page.getByRole('switch', { name: 'Dunkelmodus' });
  await mode.click();
  await expect(mode).toBeChecked();
  await expect(page.getByRole('button', { name: 'Verbinden' })).toBeVisible();
});

test('dashboard opens only current shortcuts directly, without prefetching', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 680 });
  const north = { id: 'north', name: 'Nord' };
  const south = { id: 'south', name: 'Süd' };
  const orders = '/tenants/north/projects/overview?orders=true';
  let allowed = true;
  let release!: () => void;
  const pending = new Promise<void>(resolve => { release = resolve; });
  const requests: string[] = [];
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.slice('/api/v1'.length) + url.search;
    requests.push(request.method() + ' ' + path);
    switch (path) {
      case '/users/me': return route.fulfill({ json: { account: { displayName: 'Test' }, theme: 'light', density: 'normal' } });
      case '/tenants': return route.fulfill({ json: { userId: 'test', tenantIds: ['north', 'south'] } });
      case '/tenants/choices': return route.fulfill({ json: { items: [north, south], next: null } });
      case '/tenants/north': return route.fulfill({ json: north });
      case '/tenants/south': return route.fulfill({ json: south });
      case '/tenants/north/workspace': return route.fulfill({ json: { customers: allowed, orders: allowed } });
      case '/tenants/north/crm/customers/summary': return route.fulfill({ json: [] });
      case '/tenants/south/workspace': return route.fulfill({ json: { calendar: true, board: true } });
      case orders:
        await pending;
        return route.fulfill({ json: { items: [], companies: [], orders: true, listingOrders: true } });
      case '/tenants/south/scheduling/access': return route.fulfill({ status: 403 });
      default: return route.abort();
    }
  });
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill('synthetic');
  await page.getByRole('button', { name: 'Verbinden', exact: true }).click();
  const tenant = page.getByLabel('Aktiver Mandant');
  await expect(tenant).toBeEnabled();
  requests.length = 0;
  await tenant.selectOption('north');
  const nav = page.getByRole('navigation', { name: 'Schnellzugriff' });
  const action = nav.getByRole('button', { name: 'Aufträge öffnen' });
  await expect(nav.getByRole('button')).toHaveCount(1);
  const customers = page.getByRole('heading', { name: 'Kundenstruktur' });
  await expect(customers).toBeVisible();
  await page.getByRole('button', { name: 'Kunden öffnen' }).focus();
  await page.keyboard.press('Tab');
  await expect(action).toBeFocused();
  await expect(action).toHaveCSS('outline-style', 'solid');
  await expect(action).toBeInViewport({ ratio: 1 });
  expect(requests.sort()).toEqual([
    'GET /tenants/north', 'GET /tenants/north/crm/customers/summary', 'GET /tenants/north/workspace'
  ]);
  requests.length = 0;
  try {
    await action.click();
    await expect(action).toBeDisabled();
    await page.keyboard.press('Enter');
  } finally {
    release();
  }
  const register = page.getByRole('heading', { name: 'Auftragsverzeichnis' });
  await expect(register).toBeVisible();
  expect(requests).toEqual(['GET ' + orders]);
  await tenant.selectOption('south');
  const board = nav.getByRole('button', { name: 'Plantafel öffnen' });
  await expect(board).toBeEnabled();
  await expect(nav.getByRole('button')).toHaveCount(2);
  await expect(customers).toHaveCount(0);
  await expect(register).toHaveCount(0);
  await expect(action).toHaveCount(0);
  requests.length = 0;
  await board.press('Enter');
  await expect(tenant).toHaveValue('');
  await expect(nav).toHaveCount(0);
  expect(requests).toEqual(['GET /tenants/south/scheduling/access']);
  allowed = false;
  await tenant.selectOption('north');
  await expect(page.getByRole('button', { name: 'Struktur anzeigen' })).toBeVisible();
  await expect(customers).toHaveCount(0);
  await expect(nav).toHaveCount(0);
});
