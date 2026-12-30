import { expect, test, type Page } from '@playwright/test';
import { navigate } from './navigation';
import { checkPlanning, openPlanning } from './planning';

test.use({ hasTouch: true });
const profile = /\/crm\/customers\/[a-f0-9-]{36}$/;
const directory = /\/projects\/customers\/[^/]+\/projects$/;
const file = /\/projects\/customers\/[^/]+\/projects\/[^/]+\/file$/;
const title = 'Projekte des Kunden';
const target = 'PR-401 · Sanierung Hafen';

async function open(page: Page) {
  const button = await openPlanning(page, 'Angebotswerkstatt', 'Kundenstamm');
  await button('Bauverein Hafen').click();
  await expect(page.locator('#customer-profile')).toHaveText('Bauverein Hafen');
  return button;
}

test('opens one customer project with two actions and reloads the same filtered profile after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Angebotswerkstatt', 'Kundenstamm');
  await page.getByLabel('Name oder Nummer').fill('W-539');
  const found = page.waitForResponse(r => r.url().endsWith('/crm/customers/search'));
  await button('Suchen').click();
  await found;
  const selected = page.waitForResponse(r => profile.test(r.url()));
  await button('Bauverein Hafen').click();
  const customer = (await (await selected).json()).customer;
  await expect(button(title)).toBeVisible();
  const requests: string[] = [];
  page.on('request', r => {
    if (r.url().includes('/api/v1/')) requests.push(r.method() + ' ' + new URL(r.url()).pathname.split('/').slice(5).join('/'));
  });
  const listed = page.waitForResponse(r => directory.test(r.url()));
  await button(title).press('Enter');
  const rows = (await (await listed).json()).items;
  const row = rows.find((item: { number: string }) => item.number === 'PR-401');
  expect(row.customerId).toBe(customer.id);
  await expect(page.locator('#customer-projects')).toBeFocused();
  await page.setViewportSize({ width: 390, height: 844 });
  await checkPlanning(page);
  await button(target).tap();
  await expect(page.locator('#project-file')).toBeFocused();
  await expect(page.locator('#project-file')).toHaveText('Sanierung Hafen');
  await expect(page.getByText(/PR-401 · Bauverein Hafen · Leseansicht/)).toBeVisible();
  const path = 'projects/customers/' + customer.id + '/projects';
  expect(requests).toEqual(['GET ' + path, 'GET ' + path + '/' + row.id + '/file']);
  await checkPlanning(page);
  await page.route(profile, async route => {
    const response = await route.fetch();
    const body = await response.json();
    await route.fulfill({ response, json: { ...body, customer: { ...body.customer, name: 'Hafen aktuell' } } });
  }, { times: 1 });
  await button('Zum Kundenprofil').press('Enter');
  await expect(page.locator('#customer-profile')).toHaveText('Hafen aktuell');
  await expect(page.locator('#customer-profile')).toBeFocused();
  expect(requests.slice(2)).toEqual(['GET crm/customers/' + customer.id]);
  await button('Zur Kundenliste').click();
  await expect(page.getByLabel('Name oder Nummer')).toHaveValue('W-539');
});

test('a second customer cannot enter a foreign file and has no shortcut during editing after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Angebotswerkstatt', 'Kundenstamm');
  await button('Hanse Ausbau GmbH').click();
  await button('Kunde archivieren').click();
  await expect(button(title)).toHaveCount(0);
  await button('Abbrechen').click();
  const other = '00000000-0000-4000-8000-000000000005';
  await page.route(directory, route => route.fulfill({ json: {
    items: [{ id: other, customerId: new URL(route.request().url()).pathname.split('/').at(-2),
      companyId: other, number: 'P-2', name: 'Sanierung Hafen' }],
    companies: [{ id: other, name: 'Andere Gesellschaft' }], next: null
  } }));
  await page.route(file, route => route.fulfill({ json: { siteId: null, project: {
    id: other, companyId: other, customerId: '00000000-0000-4000-8000-000000000009', name: 'Fremde Akte' } } }));
  await button(title).click();
  await expect(button(target)).toHaveCount(0);
  await button('P-2 · Sanierung Hafen').click();
  await expect(page.getByRole('alert')).toContainText('Mandant nicht verfügbar');
  await expect(page.locator('#project-file')).toHaveCount(0);
  await expect(page.getByText('Fremde Akte')).toHaveCount(0);
});

for (const denied of ['workspace', 'customer']) {
  test('requires project visibility in ' + denied + ' after migration', async ({ page }) => {
    const reads: string[] = [];
    page.on('request', r => { if (directory.test(r.url())) reads.push(r.url()); });
    await page.route(denied === 'workspace' ? /\/workspace$/ : profile, async route => {
      const response = await route.fetch();
      const body = await response.json();
      if (denied === 'workspace') body.projects = false;
      else body.rights.activity.readProjects = false;
      await route.fulfill({ response, json: body });
    });
    const button = await open(page);
    await expect(button(title)).toHaveCount(0);
    expect(reads).toEqual([]);
  });
}

for (const status of [401, 403, 404]) {
  test('honours delayed customer project denial ' + status + ' after migration', async ({ page }) => {
    const button = await open(page);
    await button(title).click();
    const release = Promise.withResolvers<void>();
    const requested = page.waitForRequest(r => file.test(r.url()));
    await page.route(file, async route => {
      await release.promise;
      await route.fulfill({ status });
    });
    try {
      await button(target).click();
      await requested;
      await expect(page.getByLabel('Aktiver Mandant')).toBeDisabled();
      await expect(button('Zum Kundenprofil')).toBeDisabled();
      await expect(page.locator('#project-file')).toHaveCount(0);
    } finally {
      release.resolve();
    }
    await expect(page.getByRole('alert')).toContainText(status === 401 ? 'abgelaufen' :
      status === 403 ? 'nicht erlaubt' : 'Mandant nicht verfügbar');
    await expect(page.locator('#customer-projects, #customer-profile, #project-file')).toHaveCount(0);
    if (status === 401) await expect(page.getByLabel('Lokaler Zugang')).toBeVisible();
    else await expect(page.getByLabel('Aktiver Mandant')).toHaveValue('');
  });
}

test('keeps all seven editable project areas read-only from the profile after migration', async ({ page }) => {
  const button = await open(page);
  await page.setViewportSize({ width: 390, height: 844 });
  const person = { userId: 'qa', name: 'Projektleitung' };
  // Give the same authorized file edit controls in both entries, even though the smoke project is closed.
  let restricted = false;
  const files: string[] = [];
  await page.route(file, async route => {
    const response = await route.fetch();
    expect(response.ok()).toBe(true);
    const { project } = await response.json();
    expect(project.number).toBe('PR-401');
    files.push(project.id);
    await route.fulfill({ response, json: {
      project, siteId: null, partial: restricted, revision: 4, closed: false, leader: person, closure: null,
      orders: [{ id: 'o', number: 'AU-1', title: 'Auftrag', responsible: person }],
      sites: [{ id: 's', name: 'Hof', number: 'S1', propertyRevision: 1, restricted: false, readers: [] }],
      packages: [{ id: 'p', title: 'Rohbau', trade: 'Bau', start: '2031-01-01', end: '2031-01-10',
        siteId: 's', orderId: 'o', responsible: person, done: true }],
      services: [], values: [], analysis: { totals: [], packages: [] },
      schedule: { phases: [], items: [], delays: [], deadlines: [] },
      inspections: restricted ? undefined : { handovers: [], defects: [], warranties: [], today: '2031-01-11',
        rights: { record: true, defects: true } },
      rights: { edit: !restricted, properties: true, orders: true, costs: !restricted, time: true, values: true,
        approve: true, close: true, deadlines: true, reviewDeadlines: true, services: true }
    } });
  });
  await page.route(/\/documents\?projectId=[a-f0-9-]{36}$/, async route => {
    expect(new URL(route.request().url()).searchParams.get('projectId')).toBe(files[0]);
    await route.fulfill({ json: { items: [], next: null, edit: true, team: true } });
  });
  const writes: string[] = [];
  await page.route('**/api/v1/**', route => {
    const request = route.request();
    if (request.method() === 'GET' && request.postDataBuffer() === null) return route.fallback();
    writes.push(request.method());
    return route.abort();
  });
  const picker = page.getByRole('combobox', { name: 'Projektbereich', exact: true });
  const detail = page.locator('.project-detail');
  const areas = [
    ['plan', 'schedule', 'Leitung ändern', 'Teilauftrag zuordnen', 'Baustelle hinzufügen', 'Arbeitspaket planen'],
    ['schedule', 'schedule-plan', 'Phase anlegen'],
    ['values', 'figures', 'Wert erfassen'],
    ['services', 'services', 'Fremdleistung erfassen'],
    ['documents', 'documents', 'Dokument hochladen'],
    ['inspections', 'protocols', 'Abnahme erfassen'],
    ['finish', 'checklist', 'Projekt abschließen']
  ];
  const editControls = page.locator('.project-area').locator(
    'form, input, textarea, a, [role="button"], button:not(.project-tabs button, .project-tools button, .inspection-nav button)');
  async function checkAreas(readOnly: boolean) {
    await expect(picker.locator('option')).toHaveCount(areas.length);
    for (const [section, heading, ...actions] of areas) {
      await picker.selectOption(section);
      await expect(detail.locator('#project-' + heading)).toBeVisible();
      if (readOnly) {
        await expect(page.locator('.project-tools button')).toHaveText(['Zum Kundenprofil', 'Akte aktualisieren']);
        await expect(editControls).toHaveCount(0);
        if (section === 'plan') {
          await detail.getByText('Rohbau', { exact: true }).dblclick();
          await expect(detail.locator('#project-schedule')).toBeVisible();
          await expect(editControls).toHaveCount(0);
        }
        if (section === 'inspections') {
          await detail.getByRole('button', { name: /^Mängel/ }).press('Enter');
          await expect(detail.locator('#defect-cases')).toBeVisible();
          await expect(editControls).toHaveCount(0);
          await detail.getByRole('button', { name: /^Gewährleistung/ }).tap();
          await expect(detail.locator('#project-warranties')).toBeVisible();
          await expect(editControls).toHaveCount(0);
        }
      } else {
        for (const action of actions) {
          await expect(button(action)).toBeVisible();
          await expect(button(action)).toBeEnabled();
        }
      }
    }
  }

  await button(title).click();
  await button(target).tap();
  await checkAreas(true);
  restricted = true;
  await button('Akte aktualisieren').click();
  await expect(page.getByText(/Sie sehen nur freigegebene Baustellen/)).toBeVisible();
  await expect(picker).toHaveValue('plan');
  await expect(picker.locator('option')).toHaveText(['Planung', 'Terminplan', 'Soll und Ist', 'Dokumente']);
  await expect(editControls).toHaveCount(0);
  await button('Zum Kundenprofil').press('Enter');
  await expect(page.locator('#customer-profile')).toHaveText('Bauverein Hafen');
  expect(writes).toEqual([]);

  restricted = false;
  await navigate(page, 'Projekte & Aufträge');
  await button('Akte öffnen für PR-401').click();
  await checkAreas(false);
  await picker.selectOption('schedule');
  await button('Phase anlegen').click();
  await expect(detail.locator('form')).toBeVisible();
  await button('Abbrechen').click();
  await button('Projektakten').click();
  await expect(page.locator('#project-register')).toBeVisible();
  expect(files).toEqual([files[0], files[0], files[0]]);
  expect(writes).toEqual([]);
});
