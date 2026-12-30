import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { navigate } from './navigation';

declare const axe: typeof axeCore;

test.use({ hasTouch: true, viewport: { width: 320, height: 720 } });

test('supplier number help preserves a valid draft with keyboard and touch (mock API)', async ({ page }) => {
  const tenant = { id: 'fixture', name: 'Testbetrieb', canManage: true, members: ['owner'], revision: 1 };
  const responses = new Map<string, unknown>([
    ['/tenants', { userId: 'owner', tenantIds: [tenant.id] }],
    ['/users/me', { account: { id: 'owner', displayName: 'Test' }, theme: 'light', density: 'standard' }],
    ['/tenants/choices', { items: [tenant], next: null }], ['/tenants/fixture', tenant],
    ['/workspace', { suppliers: true }],
    ['/purchasing/suppliers', { items: [], next: null, companies: [], today: '2026-12-26',
      rights: { edit: true, rate: false, readAgreements: false, editAgreements: false, catalog: false } }]
  ]);
  const requests: string[] = [];
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.replace(/^\/api\/v1(\/tenants\/fixture(?=\/))?/, '');
    requests.push(request.method() + ' ' + path);
    if (request.method() !== 'GET' || !responses.has(path)) return route.fulfill({ status: 403 });
    await route.fulfill({ json: responses.get(path) });
  });

  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByLabel(name, { exact: true });
  await page.goto('/mandanten');
  await field('Lokaler Zugang').fill('synthetic-ui-only');
  await button('Verbinden').click();
  await field('Aktiver Mandant').selectOption(tenant.id);
  await navigate(page, 'Lieferanten');
  await button('Lieferant anlegen').click();
  await field('Firmenname').fill('Testbetrieb');
  await field('Straße und Hausnummer').fill('Testweg 1');
  await field('Postleitzahl').fill('12345');
  await field('Ort').fill('Testort');
  const number = field('Lieferantennummer');
  await number.fill('GH-104');
  const form = page.locator('form').filter({ has: number });
  const draft = () => form.evaluate(el => Array.from(new FormData(el as HTMLFormElement).entries()));
  expect(await form.evaluate(el => (el as HTMLFormElement).checkValidity())).toBe(true);
  const before = await draft();
  const calls = requests.slice();
  const help = button('Hilfe: Lieferantennummer');
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  await page.keyboard.press('Tab');
  await expect(help).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(help).toHaveAccessibleDescription(/bleibt.*fest.*Artikelstamm.*Lieferantenschlüssel.*Lieferantenartikelnummer.*Artikel/);
  await page.keyboard.press('Escape');
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  await expect(help).toBeFocused();
  await help.tap();
  await expect(page.getByText(/Gibt es im Artikelstamm schon einen Lieferantenschlüssel/)).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
  await page.addScriptTag({ content: axeCore.source });
  expect(await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
  })).violations.map(v => v.id))).toEqual([]);
  await help.tap();
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  expect(await draft()).toEqual(before);
  expect(requests).toEqual(calls);
});
