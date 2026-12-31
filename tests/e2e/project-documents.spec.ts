import { createHash } from 'node:crypto';
import { expect, test, type Page } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ hasTouch: true });
const back = 'Zurück zu den Projektdokumenten';
const choice = 'Raumplan · Plan.txt · Version 2';
const id = (n: number) => '00000000-0000-4000-8000-10000000000' + n;

async function documents(page: Page, { customer = true, linked = true } = {}) {
  const button = await openPlanning(page, 'Angebotswerkstatt', customer ? 'Kundenstamm' : 'Projekte & Aufträge');
  if (customer) {
    await button('Bauverein Hafen').click();
    await button('Projekte des Kunden').click();
  }
  const loaded = page.waitForResponse(r => /\/projects\/customers\/[^/]+\/projects\/[^/]+\/file$/.test(r.url()));
  await button(customer ? 'PR-401 · Sanierung Hafen' : 'Akte öffnen für PR-401').click();
  const response = await loaded;
  expect(response.ok()).toBe(true);
  const record = await response.json();
  const { project } = record;
  const links = { customerId: project.customerId, projectId: project.id,
    ...(linked ? { propertyId: id(7), equipmentId: id(6) } : {}) };
  const body = (version: number) => 'Plan Raum 0' + version;
  const rows = [1, 2].map(version => ({
    id: id(version), title: 'Raumplan', links, team: true, revision: 3,
    canClassify: true, canComplete: true, canEdit: true, assignedToMe: true,
    category: 'report', dueOn: '2031-01-10', labels: { customer: 'Bauverein Hafen',
      project: project.name, property: 'OB-7 · Listenstand', equipment: 'AN-6 · Listenstand' },
    file: { id: id(version + 2), state: 'ready', format: 'txt', fileName: 'Plan.txt', size: 12, version,
      digest: createHash('sha256').update(body(version)).digest('hex') }
  }));
  const row = { ...rows[1], labels: { ...rows[1].labels,
    property: 'OB-7 · Werkhalle Nord', equipment: 'AN-6 · Heizkreisverteilerwerkstatt' } };
  const file = response.url();
  const root = file.split('/projects/customers/')[0] + '/documents';
  const list = root + '?projectId=' + project.id;
  const detail = root + '/' + row.id;
  const content = detail + '/versions/' + row.file.id + '/content';
  const reads: string[] = [];
  const unexpected: string[] = [];
  let pages = 0;
  await page.route('**/api/v1/**', async route => {
    const r = route.request();
    const url = r.url();
    if (r.method() !== 'GET' || r.postDataBuffer() !== null || ![file, list, detail, content].includes(url)) {
      unexpected.push(r.method());
      return route.abort();
    }
    reads.push(url);
    if (url === file) return route.continue();
    if (url === list) return route.fulfill({ json: {
      items: ++pages === 1 ? rows : [rows[0]], next: null, edit: true, team: true
    } });
    if (url === detail) return route.fulfill({ json: row });
    await route.fulfill({ body: body(row.file.version), contentType: 'application/octet-stream' });
  });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('combobox', { name: 'Projektbereich', exact: true }).selectOption('documents');
  await expect(button(choice)).toBeVisible();
  await expect(button('Raumplan · Plan.txt · Version 1')).toBeVisible();
  return { button, file, list, detail, content, reads, unexpected, record, row };
}

test('opens only the selected project document and returns through fresh project and list reads after migration', async ({ page }) => {
  const { button, file, list, detail, content, reads, unexpected, row } = await documents(page);
  await expect(button('Dokument hochladen')).toHaveCount(0);
  expect(reads).toEqual([list]);
  const actions: string[] = [];
  await page.exposeFunction('recordDocumentAction', (name: string) => { actions.push(name); });
  await page.evaluate(() => document.addEventListener('click', event => {
    const element = (event.target as Element).closest('button');
    if (element) void (window as Window & { recordDocumentAction?: (name: string) => void })
      .recordDocumentAction?.(element.textContent?.trim() ?? '');
  }, true));
  await page.setViewportSize({ width: 320, height: 720 });
  await button(choice).press('Enter');
  await expect(page.locator('#document-detail')).toBeFocused();
  await expect(page.getByText(row.id, { exact: true })).toBeVisible();
  await expect(page.getByText('Datei · Version 2')).toBeVisible();
  await expect(page.getByText('PR-401 · Sanierung Hafen · Leseansicht')).toBeVisible();
  const view = page.locator('.work-pair').filter({ has: page.locator('#document-detail') });
  await expect(view.getByText(row.labels.property, { exact: true })).toBeVisible();
  await expect(view.getByText(row.labels.equipment, { exact: true })).toBeVisible();
  await expect(view).not.toContainText('Listenstand');
  await expect(view.locator('form, input, select, a, textarea')).toHaveCount(0);
  await expect(view.locator('button')).toHaveText([back, 'Herunterladen']);
  await checkPlanning(page);
  expect(reads).toEqual([list, detail]);
  expect(actions).toEqual(['Raumplan']);
  const downloading = page.waitForEvent('download');
  await button('Herunterladen').tap();
  const download = await downloading;
  expect(download.suggestedFilename()).toBe('Plan.txt');
  await download.delete();
  expect(reads).toEqual([list, detail, detail, content, detail]);
  await button(back).tap();
  await expect(page.locator('#project-documents')).toBeFocused();
  await expect(page.locator('#project-file')).toHaveText('Sanierung Hafen');
  await expect(button(choice)).toHaveCount(0);
  await expect(button('Raumplan · Plan.txt · Version 1')).toBeVisible();
  await expect(button('Zum Kundenprofil')).toBeVisible();
  await expect(button('Dokument hochladen')).toHaveCount(0);
  expect(reads).toEqual([list, detail, detail, content, detail, file, list]);
  expect(actions).toEqual(['Raumplan', 'Herunterladen', back]);
  expect(unexpected).toEqual([]);
});

test('preserves the ordinary project upload while the selected detail stays read-only after migration', async ({ page }) => {
  const { button, unexpected, row } = await documents(page, { customer: false, linked: false });
  await button(choice).tap();
  const view = page.getByRole('region', { name: 'Raumplan', exact: true });
  await expect(view).toBeVisible();
  await expect(view).not.toContainText(row.labels.property);
  await expect(view).not.toContainText(row.labels.equipment);
  await expect(button('Neue Version')).toHaveCount(0);
  await button(back).click();
  await button('Dokument hochladen').click();
  await expect(page.locator('#document-upload')).toBeVisible();
  await button('Abbrechen').click();
  await expect(button('Projektakten')).toBeVisible();
  expect(unexpected).toEqual([]);
});

for (const failure of ['version', 'property', 'download', 'company', 401, 403, 404]) {
  test('blocks project document display or return on ' + failure + ' after migration', async ({ page }) => {
    const { button, file, detail, list, row, record, reads, unexpected } = await documents(page);
    const returning = failure === 'company' || failure === 403;
    if (returning || failure === 'download') {
      await button(choice).click();
      await expect(page.locator('#document-detail')).toBeVisible();
    }
    const url = returning ? file : detail;
    await page.route(url, async route => {
      expect(route.request().method()).toBe('GET');
      expect(route.request().postDataBuffer()).toBeNull();
      if (typeof failure === 'number') return route.fulfill({ status: failure });
      if (failure === 'company') return route.fulfill({ json: {
        ...record, project: { ...record.project, companyId: id(9) }
      } });
      await route.fulfill({ json: failure === 'property'
        ? { ...row, links: { ...row.links, propertyId: id(8) } }
        : { ...row, file: { ...row.file, id: id(8), version: 3 } } });
    }, { times: 1 });
    await button(returning ? back : failure === 'download' ? 'Herunterladen' : choice).click();
    await expect(page.getByRole('alert')).toContainText(failure === 401 ? 'abgelaufen' :
      failure === 403 ? 'nicht erlaubt' : 'Mandant nicht verfügbar');
    await expect(page.locator('#project-file, #project-documents, #document-detail, #customer-profile')).toHaveCount(0);
    if (failure === 401) await expect(page.getByLabel('Lokaler Zugang')).toBeVisible();
    else await expect(page.getByLabel('Aktiver Mandant')).toHaveValue('');
    expect(reads).toEqual(returning || failure === 'download' ? [list, detail] : [list]);
    expect(unexpected).toEqual([]);
  });
}

for (const change of ['version', 'rights']) {
  test('discards downloaded bytes on in-flight ' + change + ' change after migration', async ({ page }) => {
    const { button, list, detail, content, row, reads, unexpected } = await documents(page);
    const downloads: string[] = [];
    page.on('download', event => downloads.push(event.suggestedFilename()));
    await button(choice).click();
    await expect(page.locator('#document-detail')).toBeFocused();
    const started = Promise.withResolvers<void>();
    const release = Promise.withResolvers<void>();
    await page.route(content, async route => {
      started.resolve();
      await release.promise;
      await route.fallback();
    }, { times: 1 });
    try {
      await page.getByRole('region', { name: 'Raumplan', exact: true }).getByRole('button', { name: 'Herunterladen' }).click();
      await started.promise;
      await expect(button(back)).toBeDisabled();
      expect(reads).toEqual([list, detail, detail]);
      await page.route(detail, async route => {
        expect(route.request().method()).toBe('GET');
        expect(route.request().postDataBuffer()).toBeNull();
        reads.push(route.request().url());
        if (change === 'rights') return route.fulfill({ status: 403 });
        await route.fulfill({ json: { ...row, file: { ...row.file, id: id(8), version: 3 } } });
      }, { times: 1 });
    } finally {
      release.resolve();
    }
    await expect(page.getByRole('alert')).toContainText(change === 'rights' ? 'nicht erlaubt' : 'Mandant nicht verfügbar');
    await expect(page.locator('#document-detail')).toHaveCount(0);
    expect(reads).toEqual([list, detail, detail, content, detail]);
    expect(unexpected).toEqual([]);
    expect(downloads).toEqual([]);
  });
}
