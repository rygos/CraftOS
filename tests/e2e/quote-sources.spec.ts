import { expect, test, type Page } from '@playwright/test';
import { openPlanning } from './planning';

const templates = /\/documents\/companies\/[^/]+\/templates$/;
const sources = /\/(crm\/customers\/search|catalog\/assemblies|sales\/estimates)$/;
const tenant = (page: Page) => page.getByLabel('Aktiver Mandant');
async function open(page: Page) {
  // quotes_smoke.py leaves the northern company suspended and a usable template in the south.
  const button = await openPlanning(page, 'Angebotswerkstatt', 'Angebote');
  await button('Werkraum Süd GmbH').click();
  await expect(button('Angebot erstellen')).toBeVisible();
  return button;
}

test('checks templates before starting independent quote sources together after migration', async ({ page }) => {
  const button = await open(page);
  const requests: string[] = [];
  const release = Promise.withResolvers<void>();
  await page.route(sources, async route => {
    requests.push(route.request().method() + ' ' + new URL(route.request().url()).pathname.split('/').at(-1));
    await release.promise;
    await route.continue();
  });
  await page.route(templates, route => route.fulfill({
    json: { enabled: true, print: true, items: [], next: null }
  }), { times: 1 });
  try {
    await button('Angebot erstellen').click();
    await expect(page.locator('#quote-source')).toHaveText('Vorlage erforderlich');
    expect(requests).toEqual([]);
    await button('Zur Angebotsliste').click();
    await button('Angebot erstellen').click();
    await expect.poll(() => requests.length).toBe(3);
    expect(requests.sort()).toEqual(['GET assemblies', 'GET estimates', 'POST search']);
    await expect(tenant(page)).toBeDisabled();
    await expect(button('Gesellschaft wechseln')).toBeDisabled();
    await expect(page.locator('#quote-editor')).toHaveCount(0);
  } finally {
    release.resolve();
  }
  await expect(page.locator('#quote-editor')).toBeFocused();
  await expect(page.getByRole('combobox', { name: 'Angebot für', exact: true })).toHaveValue('');
  await expect(page.getByRole('combobox', { name: 'Vorlage auf Deutsch', exact: true })).toHaveValue('');
  await expect(page.getByLabel('Einzelpreis netto')).toHaveValue('');
  await expect(page.getByRole('combobox', { name: 'Quelle', exact: true })).toHaveValue('manual');
  await button('Abbrechen').click();
  await button('Gesellschaft wechseln').click();
  await button('Werkraum Nord GmbH').click();
  await expect(page.locator('#quotes-inactive')).toBeVisible();
  await tenant(page).selectOption('');
  await expect(page.locator('#my-tenants')).toBeVisible();
  await expect(page.locator('#quote-editor')).toHaveCount(0);
  expect(requests).toHaveLength(3);
});

test('keeps GAEB quantities across an explicitly requested next template page after migration', async ({ page }) => {
  const button = await open(page);
  const row = { id: 'lv', title: 'Hofbank', revision: 2, positions: 1, phase: 83, version: '3.4',
    occurredAt: '2026-10-02T08:00:00Z' };
  await page.route(/\/sales\/gaeb\?/, route => route.fulfill({ json: { items: [row], next: null } }));
  await page.route(/\/sales\/gaeb\/lv\?/, route => route.fulfill({ json: { ...row,
    document: { ...row, name: 'LV01', date: '2026-10-01', project: { currency: 'CHF' },
      lines: [{ id: 'P1', depth: 0, number: '01', label: 'Bank', quantity: '3.625', unit: 'm' }] } } }));
  await button('Leistungsverzeichnisse').click();
  await button('Hofbank').click();
  const reads: string[] = [];
  page.on('request', r => { if (sources.test(r.url())) reads.push(r.url()); });
  await page.route(templates, route => route.fulfill({
    json: { enabled: true, print: true, items: [{ available: false }], next: 'next-page' }
  }), { times: 1 });
  await page.route('**/templates?after=next-page', route => route.fulfill({
    json: { enabled: true, print: true, items: [{ id: 'ok', name: 'Brief', edition: 3, available: true }], next: null }
  }));
  await button('Ins Angebot übernehmen').click();
  await expect(button('Weitere Vorlagen laden')).toBeVisible();
  expect(reads).toHaveLength(0);
  await button('Weitere Vorlagen laden').click();
  await expect(page.getByLabel('Titel auf Deutsch')).toHaveValue('Hofbank');
  await expect(page.getByRole('combobox', { name: 'Währung', exact: true })).toHaveValue('CHF');
  await expect(page.getByLabel('Menge', { exact: true })).toHaveValue('3,625');
  await expect(page.getByLabel('Einheit', { exact: true })).toHaveValue('m');
  await expect(page.getByLabel('Einzelpreis netto')).toHaveValue('');
  await expect(page.getByRole('combobox', { name: 'Vorlage auf Deutsch', exact: true })).toHaveValue('');
  await expect(page.getByRole('option', { name: 'Brief · Stand 3' })).toHaveCount(1);
  expect(reads).toHaveLength(3);
});

for (const status of [401, 403, 404]) {
  test('handles a later quote source denial ' + status + ' after migration', async ({ page }) => {
    const button = await open(page);
    // Keep an outstanding sibling pending on 401. The shared signal must abort it before logout.
    const release = Promise.withResolvers<void>();
    const started = page.waitForRequest(r => r.url().endsWith('/catalog/assemblies'));
    if (status === 401) await page.route('**/catalog/assemblies', async route => {
      await release.promise;
      await route.fulfill({ json: { items: [], next: null } });
    });
    const failed = page.waitForResponse(r => r.url().endsWith('/crm/customers/search') && r.status() === 500);
    await page.route('**/crm/customers/search', route => route.fulfill({ status: 500 }));
    await page.route('**/sales/estimates', async route => {
      await Promise.all([started, failed]);
      await route.fulfill({ status });
    });
    try {
      await button('Angebot erstellen').click();
      await expect(page.getByRole('alert')).toContainText(status === 401 ? 'abgelaufen' :
        status === 403 ? 'nicht erlaubt' : 'Mandant nicht verfügbar');
    } finally {
      release.resolve();
    }
    await expect(page.locator('#quote-editor')).toHaveCount(0);
    await expect(page.locator('#quote-list')).toHaveCount(0);
    if (status === 401) await expect(page.getByLabel('Lokaler Zugang')).toBeVisible();
    else await expect(tenant(page)).toHaveValue('');
  });
}
