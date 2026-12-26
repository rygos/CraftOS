import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { navigate } from './navigation';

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

test('central number series use separate scopes, explicit reads and accessible help (mock API)', async ({ page }) => {
  const companies = [{ id: 'north', name: 'Nord GmbH' }, { id: 'south', name: 'Süd GmbH' }];
  const tenant = { id: 'fixture', name: 'Testbetrieb', canManage: true, members: ['owner'], revision: 1 };
  const series = { revision: 1, mode: 'automatic', digits: 4, pattern: 'P-{NR}', next: 8,
    example: 'P-0008', canChange: true, licensed: true };
  const catalog = '/catalog/number-series';
  const north = '/projects/companies/north/';
  const south = '/projects/companies/south/';
  const reads: string[] = [];
  const unexpected: string[] = [];
  const responses = new Map<string, unknown>([
    ['/tenants', { userId: 'owner', tenantIds: [tenant.id] }],
    ['/users/me', { account: { id: 'owner', displayName: 'Test' }, theme: 'light', density: 'standard' }],
    ['/tenants/choices', { items: [tenant], next: null }], ['/tenants/fixture', tenant],
    ['/workspace', { customers: true, projects: true, orders: true, catalog: true }],
    ['/crm/customers/summary', []],
    ['/crm/number-series/customer', { ...series, kind: 'customer', canChange: false }],
    ['/crm/number-series/property', { ...series, kind: 'property', canChange: false }],
    [catalog, ['product', 'manufacturer', 'group'].map((kind, index) => ({
      ...series, kind, pattern: 'K' + index + '-{NR}', example: 'K' + index + '-0008'
    }))],
    [catalog + '/assembly', { ...series, kind: 'assembly', canChange: false, example: null, pattern: null, digits: null, next: null }],
    [north + 'project-series', series], [north + 'order-series', { ...series, pattern: 'AU-{NR}', example: 'AU-0008' }],
    [south + 'project-series', { ...series, canChange: false, licensed: false, example: null }],
  ]);
  const org = { revision: 1, groups: [], companies };
  responses.set('/organization', { ...org, selected: null });
  for (const company of companies) {
    const path = '/organization/companies/' + company.id;
    responses.set(path, { ...org, selected: { ...company, editableFields: [], branches: [], teams: [], departments: [], access: [] } });
    responses.set(path + '/configuration', { revision: 1, companyId: company.id, series: [], profiles: [], letterheads: [],
      modules: [{ code: 'M36', licensed: true, enabled: company.id === 'north' }] });
  }
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.replace(/^\/api\/v1(\/tenants\/fixture(?=\/))?/, '');
    if (request.method() !== 'GET' || !responses.has(path)) {
      unexpected.push(request.method() + ' ' + path);
      return route.fulfill({ status: 403 });
    }
    if (path.includes('series')) reads.push(path);
    await route.fulfill({ json: responses.get(path) });
  });
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const back = button('Zur Nummernkreisübersicht');
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill('synthetic-ui-only');
  await button('Verbinden').click();
  await page.getByLabel('Aktiver Mandant').selectOption(tenant.id);
  await navigate(page, 'Unternehmensstruktur');
  await button('Nord GmbH').click();
  await button('Unternehmenskonfiguration').click();
  const openCatalog = button('Katalognummern öffnen');
  await expect(openCatalog).toBeVisible();
  expect(reads).toEqual([]);
  await openCatalog.click();
  await expect(page.locator('#catalog-numbers')).toBeFocused();
  for (const [index, label] of ['Artikelnummer', 'Herstellerkürzel', 'Gruppenkürzel'].entries()) {
    await button(label + ' einstellen').click();
    await expect(page.getByLabel('Nummernformat')).toHaveValue('K' + index + '-{NR}');
    await button('Abbrechen').click();
  }
  await back.click();
  await expect(openCatalog).toBeFocused();
  await button('Baugruppennummernkreis öffnen').click();
  await expect(page.locator('#assembly-series-settings')).toBeFocused();
  await expect(page.getByLabel('Nummernformat')).toHaveCount(0);
  await back.click();
  await expect(button('Baugruppennummernkreis öffnen')).toBeFocused();
  for (const label of ['Kundennummernkreis öffnen', 'Objektnummernkreis öffnen']) {
    await button(label).click();
    await expect(page.locator('#crm-number-settings')).toBeFocused();
    await back.click();
    await expect(button(label)).toBeFocused();
  }
  await page.setViewportSize({ width: 320, height: 720 });
  for (const type of ['Projekt', 'Auftrags']) {
    const opener = button(type + 'nummernkreis öffnen');
    const project = type === 'Projekt';
    await opener.click();
    await expect(page.locator(project ? '#project-number-settings' : '#order-number-settings')).toBeFocused();
    const field = page.getByLabel('Nummernformat');
    await expect(field).toHaveValue(project ? 'P-{NR}' : 'AU-{NR}');
    await field.fill('TEST-{NR}');
    const help = button('Hilfe: ' + type + 'nummern und eigener Nummernkreis');
    await help.press('Enter');
    await expect(help).toHaveAttribute('aria-expanded', 'true');
    await expect(page.getByText(project ? 'Projektnummern gelten je Gesellschaft und beginnen mit manueller Eingabe.' :
      'Im manuellen Modus ist eine Nummer auch bei der Angebotsübernahme erforderlich.', { exact: false })).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => {
      const axe = (window as Window & { axe?: typeof import('axe-core') }).axe;
      if (!axe) throw new Error('axe did not load');
      return (await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] })).violations.map(v => v.id);
    })).toEqual([]);
    await page.keyboard.press('Escape');
    await expect(help).toBeFocused();
    await expect(help).toHaveAttribute('aria-expanded', 'false');
    await expect(field).toHaveValue('TEST-{NR}');
    await back.click();
    await expect(opener).toBeFocused();
  }
  responses.set(north + 'project-series', { ...series, canChange: false });
  await button('Projektnummernkreis öffnen').click();
  await expect(page.getByText('Für Änderungen fehlt die Berechtigung.')).toBeVisible();
  await expect(page.getByLabel('Nummernformat')).toHaveCount(0);
  await expect(page.getByText('P-0008', { exact: true })).toBeVisible();
  await button('Zur Gesellschaft').click();
  await button('Süd GmbH').click();
  await button('Unternehmenskonfiguration').click();
  await expect(page.locator('#project-number-settings')).toHaveCount(0);
  await button('Projektnummernkreis öffnen').click();
  await expect(page.locator('#project-number-settings')).toBeFocused();
  await expect(page.getByText('P-0008', { exact: true })).toHaveCount(0);
  await expect(page.getByLabel('Nummernformat')).toHaveCount(0);
  expect(reads).toEqual([catalog, catalog + '/assembly', '/crm/number-series/customer', '/crm/number-series/property',
    north + 'project-series', north + 'order-series', north + 'project-series', south + 'project-series']);
  expect(unexpected).toEqual([]);
});

test('central number series discard superseded reads, permissions and previews (deferred fixture)', async ({ page }) => {
  const { seriesFixture } = await import('../../apps/web/tests/seriesFixture');
  await page.addScriptTag({ content: await seriesFixture() });
  const click = (name: string) => page.getByRole('button', { name, exact: true }).click();
  const projects = 'Projektnummernkreis öffnen';
  const project = page.locator('#project-number-settings');
  const order = page.locator('#order-number-settings');
  const calls = page.locator('output');
  let settled = 0;
  async function resolve(id: number) {
    await click('Resolve ' + id);
    await expect(calls).toHaveAttribute('data-settled', String(++settled));
  }
  const north = 'GET /projects/companies/north/project-series';
  const preview = 'POST /projects/companies/north/project-series/preview';
  const expected = [north, 'GET /projects/companies/north/order-series'];
  await click(projects);
  await click('Auftragsnummernkreis öffnen');
  await resolve(2);
  await expect(order).toBeFocused();
  await resolve(1);
  await expect(project).toHaveCount(0);
  await expect(order).toBeVisible();
  await click('Zur Nummernkreisübersicht');
  await expect(page.getByRole('button', { name: 'Auftragsnummernkreis öffnen' })).toBeFocused();

  for (const [leave, restore] of [['Withdraw', 'Regrant'], ['South', 'North'], ['Disable M36', 'North']]) {
    await click(projects);
    expected.push(north);
    await click(leave);
    await click(restore);
    await resolve(expected.length);
    await expect(project).toHaveCount(0);
    await expect(calls).toHaveText(expected.join(','));
  }

  await click(projects);
  await resolve(6);
  await page.getByLabel('Grund der Änderung').fill('Probe');
  await click('Sicheren Zähler prüfen');
  await expect(page.getByText('PREVIEW-8')).toBeVisible();
  await expect(calls).toHaveAttribute('data-settled', String(++settled));
  await click('Withdraw');
  await expect(project).toHaveCount(0);
  await click('Regrant');
  await expect(project).toHaveCount(0);
  await expect(calls).toHaveText([...expected, north, preview].join(','));
  await click(projects);
  await resolve(7);
  await expect(project).toBeFocused();
  await expect(page.getByLabel('Grund der Änderung')).toHaveValue('');
  await expect(page.getByText('PREVIEW-8')).toHaveCount(0);
  await click('Refresh access');
  await expect(project).toHaveCount(0);
  await click(projects);
  await resolve(8);
  await expect(project).toBeVisible();
  await click('South');
  await expect(project).toHaveCount(0);
  await click('North');
  await expect(project).toHaveCount(0);
  await expect(calls).toHaveText([...expected, north, preview, north, north].join(','));
});
