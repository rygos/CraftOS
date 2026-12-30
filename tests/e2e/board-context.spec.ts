import { expect, test, type Page } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ hasTouch: true });
const tenant = 'Plantafel · Holstenweg';
const day = '2031-02-14';
const capacity = /\/scheduling\/companies\/[^/]+\/resources\?/;
const choice = (page: Page, name: string) => page.getByRole('combobox', { name, exact: true });

async function daily(page: Page) {
  const button = await openPlanning(page, tenant, 'Plantafel');
  await page.getByLabel('Datum', { exact: true }).fill(day);
  await button('Anzeigen').click();
  await page.locator('[data-placement="' + day + '"] .board-date').click();
  await expect(button('14:00 Uhr · Einsatz planen')).toBeVisible();
  return button;
}

test('plans from a displayed hour with explicit preview and booking after migration', async ({ page }) => {
  const button = await daily(page);
  const site = choice(page, 'Einsatzort');
  const date = page.getByLabel('Datum', { exact: true });
  const at = page.getByLabel('Beginn in Berlin');
  const reads: string[] = [];
  const writes: string[] = [];
  page.on('request', request => {
    const path = new URL(request.url()).pathname;
    if (request.method() === 'GET' && path.includes('/scheduling/')) reads.push(path.split('/').at(-1)!);
    if (request.method() === 'POST' && path.includes('/scheduling/')) writes.push(path.split('/').at(-1)!);
  });
  await site.selectOption({ label: 'Kiel' });
  // A typed but unapplied date must not silently replace the displayed day.
  await date.fill('2031-02-15');
  await button('14:00 Uhr · Einsatz planen').press('Enter');
  await expect(page.locator('#work-plan')).toBeFocused();
  expect(reads).toEqual(['resources']);
  await expect(date).toHaveValue(day);
  await expect(at).toHaveValue('14:00');
  await expect(site.locator('option:checked')).toHaveText('Kiel');
  await expect(choice(page, 'Team')).toHaveValue('');
  await expect(choice(page, 'Verantwortlich')).toHaveValue('');
  await expect(button('Zeiten prüfen')).toHaveAttribute('aria-disabled', 'true');
  await button('Abbrechen').click();
  await page.setViewportSize({ width: 390, height: 844 });
  await site.selectOption({ label: 'Hamburg' });
  await checkPlanning(page);
  await button('15:00 Uhr · Einsatz planen').tap();
  await expect(date).toHaveValue(day);
  await expect(at).toHaveValue('15:00');
  await expect(site.locator('option:checked')).toHaveText('Hamburg');
  expect(reads).toEqual(['resources', 'resources']);
  expect(writes).toEqual([]);
  await page.getByLabel('Einsatz', { exact: true }).fill('Probeeinsatz');
  await choice(page, 'Verantwortlich').selectOption({ label: 'Mira Thiel · NH-012' });
  await page.getByLabel('Zeitfenster', { exact: true }).fill('1');
  const branchId = await site.inputValue();
  const preview = page.waitForRequest(r => r.url().endsWith('/resources/preview'));
  await button('Zeiten prüfen').click();
  expect((await preview).postDataJSON()).toMatchObject({
    work: { branchId }, first: { day, at: '15:00', minutes: 60 }
  });
  await page.getByRole('button', { name: /^Auswählen .*15:00 Uhr$/ }).click();
  await expect(page.locator('#work-confirm')).toBeFocused();
  expect(writes).toEqual(['preview']);
  await page.route('**/resources/book', route => route.fulfill({ status: 409 }), { times: 1 });
  await button('Einsatz buchen').click();
  await expect(page.getByRole('alert')).toContainText('Bedingungen geändert');
  await expect(page.locator('#board-result')).toHaveCount(0);
  expect(writes).toEqual(['preview', 'book']);
});

test('clears neutral or withdrawn sites and rejects a stale window after migration', async ({ page }) => {
  const button = await daily(page);
  const site = choice(page, 'Einsatzort');
  for (const filter of ['', 'all']) {
    await site.selectOption(filter);
    await button('Einsatz planen').click();
    await expect(page.locator('#work-plan')).toBeVisible();
    await expect(page.getByLabel('Beginn in Berlin')).toHaveValue('09:00');
    await expect(site).toHaveValue('');
    await button('Abbrechen').click();
  }
  await site.selectOption({ label: 'Kiel' });
  await page.route(capacity, async route => {
    const response = await route.fetch();
    await route.fulfill({ response, json: { ...await response.json(), branches: [] } });
  }, { times: 1 });
  await button('14:00 Uhr · Einsatz planen').click();
  await expect(page.locator('#work-plan')).toBeVisible();
  await expect(site).toHaveValue('');
  await button('Abbrechen').click();
  await page.route(capacity, async route => {
    const response = await route.fetch();
    const body = await response.json();
    await route.fulfill({ response, json: { ...body, window: { ...body.window, at: '09:00' } } });
  }, { times: 1 });
  await button('14:00 Uhr · Einsatz planen').click();
  await expect(page.getByRole('alert')).toContainText('erneut');
  await expect(page.locator('#work-plan')).toHaveCount(0);
});

for (const status of [401, 403, 'missing qualification scope']) {
  test('does not open planning after access loss ' + status + ' after migration', async ({ page }) => {
    const button = await daily(page);
    await page.route(capacity, async route => {
      if (typeof status === 'number') return route.fulfill({ status });
      const response = await route.fetch();
      await route.fulfill({ response, json: { ...await response.json(), qualificationTypes: null } });
    }, { times: 1 });
    await button('14:00 Uhr · Einsatz planen').click();
    await expect(page.getByRole('alert')).toContainText(status === 401 ? 'abgelaufen' : 'nicht erlaubt');
    await expect(page.locator('#work-plan')).toHaveCount(0);
    await expect(page.locator('#board-period')).toHaveCount(0);
  });
}
