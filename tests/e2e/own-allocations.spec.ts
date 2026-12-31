import { expect, test, type Request } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ timezoneId: 'America/New_York' });

test('assigns saved work to two open project tasks without changing the recording after migration', async ({ page }) => {
  const open = () => openPlanning(page, 'Auftragszeiten · Werkprojekt', 'Eigene Zeiten', 'b');
  const button = await open();
  const sheet = page.getByRole('button', { name: /Aufzeichnung ab 01\.02\.2028 · 08:00 UTC\+01:00 öffnen/ });
  const select = (name: string) => page.getByRole('combobox', { name, exact: true });
  const totals = page.locator('.own-time-totals dd');
  const save = button('Zuordnung speichern');
  const direct = page.getByRole('button', { name: /^Arbeit direkt zuordnen/ });
  const detail = page.waitForResponse(r => /\/me\/timesheets\/[0-9a-f-]+$/.test(r.url()));
  await sheet.press('Enter');
  const response = await detail;
  const path = new URL(response.url()).pathname;
  const original = await response.json();
  const company = path.split('/companies/')[1].split('/')[0];
  const projects = path.split('/time-tracking/')[0] + '/projects/overview?companyId=' + company;
  await expect(totals).toHaveText(['2 Std.', '0 Min.', '0 Min.']);
  await expect(direct).toBeEnabled();
  const calls: string[] = [];
  function record(request: Request) {
    const url = new URL(request.url());
    if (url.pathname.startsWith('/api/')) calls.push(request.method() + ' ' + url.pathname + url.search);
  }
  page.on('request', record);
  const help = button('Hilfe: Arbeit direkt zuordnen');
  await help.press('Space');
  await expect(help).toHaveAccessibleDescription(/Vorschlag.*Zuordnung speichern.*ungeprüfte Auftragszeit/);
  await expect(totals).toHaveText(['2 Std.', '0 Min.', '0 Min.']);
  await checkPlanning(page);
  await page.keyboard.press('Escape');
  await expect(help).toBeFocused();
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  expect(calls).toEqual([]);
  await direct.press('Enter');
  await expect(page.locator('#allocate-work')).toBeFocused();
  expect(calls).toEqual(['GET ' + path, 'GET ' + path + '/allocations', 'GET ' + projects]);
  await expect(select('Projekt')).toHaveValue('');
  await expect(select('Tätigkeit')).toHaveCount(0);
  await expect(select('Abrechenbarkeit')).toHaveValue('');
  await expect(save).toBeDisabled();
  await expect(page.getByLabel('Beginn · Uhrzeit')).toHaveValue('08:00');
  await expect(page.getByLabel('Ende · Uhrzeit')).toHaveValue('10:00');
  await button('Abbrechen').press('Enter');
  await expect(page.locator('#own-time-detail')).toBeFocused();
  await expect(direct).toBeEnabled();
  expect(calls.every(call => call.startsWith('GET '))).toBe(true);
  calls.length = 0;
  // Simulate a lost write permission between the suggestion and the second read.
  await page.route('**' + path + '/allocations', route => route.fulfill({ json: {
    canAllocate: false, workTicks: '72000000000', items: [], projects: [], orders: [], tasks: [],
    totalsTicks: { assigned: '0', billable: '0', nonBillable: '0' }
  } }), { times: 1 });
  await direct.click();
  await expect(page.getByRole('alert')).toContainText('Aufzeichnung neu öffnen');
  await expect(direct).toHaveCount(0);
  await expect(help).toHaveCount(0);
  await expect(page.locator('#allocate-work')).toHaveCount(0);
  expect(calls).toEqual(['GET ' + path, 'GET ' + path + '/allocations']);
  // A temporary suggestion failure must preserve the normal detail and list.
  await button('Zur Übersicht').click();
  await page.route('**' + path + '/allocations', route => route.fulfill({ status: 503 }), { times: 1 });
  await sheet.click();
  await expect(page.locator('#own-time-detail')).toBeFocused();
  await expect(direct).toHaveCount(0);
  await button('Auftragszeiten').press('Enter');
  await expect(page.locator('#own-allocations')).toBeFocused();
  await expect(totals).toHaveText(['2 Std.', '0 Min.', '0 Min.', '0 Min.']);

  // A changed sheet with the same id and total cannot reuse the old suggestion.
  await button('Zur Aufzeichnung').click();
  await expect(direct).toBeEnabled();
  await page.route('**' + path, route => route.fulfill({ json: {
    ...original, intervals: [{ kind: 'Work', start: original.start, end: '2028-02-01T08:00:00Z' },
      { kind: 'Work', start: '2028-02-01T08:00:00Z', end: original.end }]
  } }), { times: 1 });
  await direct.click();
  await expect(page.getByRole('alert')).toContainText('Aufzeichnung neu öffnen');
  await expect(direct).toHaveCount(0);
  await expect(page.locator('#allocate-work')).toHaveCount(0);
  await button('Zur Übersicht').click();
  await sheet.press('Enter');
  await expect(direct).toBeEnabled();
  expect(calls.every(call => call.startsWith('GET '))).toBe(true);
  calls.length = 0;

  async function assign(task: string, start: string, end: string, billable: boolean) {
    await expect(page.locator('#allocate-work')).toBeFocused();
    await page.getByLabel('Projektnummer oder Name').fill('Werkumbau');
    await button('Projekte suchen').press('Enter');
    await expect(select('Projekt').locator('option')).toHaveCount(2);
    await select('Projekt').selectOption({ label: 'P-28 · Werkumbau · Werkprojekt GmbH' });
    await expect(select('Tätigkeit').locator('option')).toHaveText(['Offene Aufgabe wählen',
      'Montage · A-101 · Paket 101 · Werkhalle', 'Prüfung · A-102 · Paket 102 · Büro']);
    await select('Tätigkeit').selectOption({ label: task });
    await expect(save).toBeDisabled();
    await select('Abrechenbarkeit').selectOption(billable ? 'yes' : 'no');
    await expect(page.getByLabel('Beginn · Uhrzeit')).toHaveValue(start);
    await page.getByLabel('Ende · Uhrzeit').fill(end);
    if (start === '08:45') {
      await page.getByLabel('Beginn · Uhrzeit').fill('08:44:59,9999999');
      const overlap = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/allocations'));
      await save.press('Enter');
      expect((await overlap).status()).toBe(409);
      await expect(page.getByRole('alert')).toContainText('Lücken und Überschneidungen');
      await page.getByLabel('Beginn · Uhrzeit').fill(start);
    }
    await checkPlanning(page);
    if (start === '08:00') expect(calls.every(call => call.startsWith('GET '))).toBe(true);
    const post = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/allocations'));
    await save.press('Enter');
    const response = await post;
    expect(response.status()).toBe(201);
    expect(new URL(response.url()).pathname).toBe(path + '/allocations');
    const body = response.request().postDataJSON();
    expect(Object.keys(body).sort()).toEqual(['billable', 'customerId', 'end', 'projectId', 'projectRevision',
      'requestId', 'start', 'taskId']);
    expect(body).toMatchObject({ billable, start: '2028-02-01T' + start + ':00+01:00',
      end: '2028-02-01T' + end + ':00+01:00' });
    await expect(page.locator('#own-allocations')).toBeFocused();
  }

  await direct.press('Enter');
  await expect(page.locator('#allocate-work')).toBeFocused();
  expect(calls).toEqual(['GET ' + path, 'GET ' + path + '/allocations', 'GET ' + projects]);
  await assign('Montage · A-101 · Paket 101 · Werkhalle', '08:00', '08:45', true);
  expect(calls.filter(call => call.startsWith('POST '))).toEqual(['POST ' + path + '/allocations']);
  page.off('request', record);
  await expect(totals).toHaveText(['2 Std.', '45 Min.', '45 Min.', '0 Min.']);
  await page.setViewportSize({ width: 390, height: 900 });
  await button('Arbeit zuordnen').press('Enter');
  await assign('Prüfung · A-102 · Paket 102 · Büro', '08:45', '09:15', false);
  const expected = ['2 Std.', '1 Std. 15 Min.', '45 Min.', '30 Min.'];
  await expect(totals).toHaveText(expected);
  await open();
  await sheet.click();
  await expect(totals).toHaveText(['2 Std.', '0 Min.', '0 Min.']);
  await button('Auftragszeiten').click();
  await expect(totals).toHaveText(expected);
  await expect(page.getByText('Ungeprüft.', { exact: true })).toBeVisible();
  const table = (name: string) => page.getByRole('table', { name, exact: true });
  await expect(table('Zugeordnete Arbeit')).toContainText('Werkhalle');
  await expect(table('Zugeordnete Arbeit')).toContainText('Büro');
  await expect(table('Summen je Projekt')).toContainText('P-28 · Werkumbau');
  await expect(table('Summen je Teilauftrag').getByRole('rowheader')).toHaveText(['A-101', 'A-102']);
  await expect(table('Summen je Tätigkeit').getByRole('rowheader')).toHaveText([
    'A-101 · Paket 101 · Montage', 'A-102 · Paket 102 · Prüfung']);
  await checkPlanning(page);

  await button('Zur Aufzeichnung').click();
  await direct.click();
  await expect(page.getByLabel('Beginn · Uhrzeit')).toHaveValue('09:15');
  await expect(page.getByLabel('Ende · Uhrzeit')).toHaveValue('10:00');
  await expect(save).toBeDisabled();
  await button('Abbrechen').click();
  await expect(direct).toBeEnabled();
  await page.route('**' + path + '/allocations', route => route.fulfill({ status: 403 }), { times: 1 });
  await direct.click();
  await expect(page.getByRole('alert')).toContainText('Rechte für eigene Zeiten');
  await expect(page.getByLabel('Aktiver Mandant')).toHaveValue('');
  await expect(direct).toHaveCount(0);
  await expect(page.locator('#allocate-work')).toHaveCount(0);

  // The optional GET belongs to the foreground action, including a late denial.
  await open();
  const waiting = Promise.withResolvers<void>();
  const release = Promise.withResolvers<void>();
  await page.route('**' + path + '/allocations', async route => {
    waiting.resolve();
    await release.promise;
    await route.fulfill({ status: 403 });
  }, { times: 1 });
  await expect(sheet).toBeEnabled();
  await sheet.press('Enter');
  await waiting.promise;
  try {
    await expect(sheet).toBeDisabled();
    await expect(page.getByLabel('Aktiver Mandant')).toBeDisabled();
    await expect(page.locator('#own-time-detail')).toHaveCount(0);
    await expect(direct).toHaveCount(0);
  } finally { release.resolve(); }
  await expect(page.getByRole('alert')).toContainText('Rechte für eigene Zeiten');
  await expect(page.getByLabel('Aktiver Mandant')).toHaveValue('');
  await expect(page.locator('#own-time-detail')).toHaveCount(0);
  await expect(direct).toHaveCount(0);
});

test('confirms a new recording without loading allocations after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Auftragszeiten · Werkprojekt', 'Eigene Zeiten', 'b');
  await button('Zeit erfassen').click();
  await page.getByLabel('Beginn · Datum').fill('2028-02-02');
  await page.getByLabel('Beginn · Uhrzeit').fill('08:00');
  await page.getByLabel('Ende · Uhrzeit').fill('09:00');

  const calls: string[] = [];
  page.on('request', request => {
    const path = new URL(request.url()).pathname;
    if (path.includes('/me/timesheets')) calls.push(request.method() + ' ' + path);
  });
  const created = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/me/timesheets'));
  await button('Zeit speichern').press('Enter');
  const response = await created;
  expect(response.status()).toBe(201);
  await expect(page.locator('#own-time-detail')).toBeFocused();
  await expect(page.getByText('Zeitaufzeichnung gespeichert.', { exact: true })).toBeVisible();
  await expect(page.locator('.own-time-totals dd')).toHaveText(['1 Std.', '0 Min.', '0 Min.']);
  await expect(button('Auftragszeiten')).toBeEnabled();
  await expect(button('Hilfe: Arbeit direkt zuordnen')).toHaveCount(0);
  await expect(page.getByRole('button', { name: /^Arbeit direkt zuordnen/ })).toHaveCount(0);
  expect(calls).toEqual(['POST ' + new URL(response.url()).pathname]);
});
