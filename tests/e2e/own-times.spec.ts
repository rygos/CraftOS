import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ timezoneId: 'America/New_York', hasTouch: true });

test('records and reopens personal work, travel and break intervals after migration', async ({ page }) => {
  const open = () => openPlanning(page, 'Zeiterfassung · Testwerk', 'Eigene Zeiten', 'b');
  let timeWrites = 0;
  page.on('request', request => {
    if (['POST', 'PUT', 'PATCH', 'DELETE'].includes(request.method()) &&
        /\/time-tracking\/companies\/[^/]+\/me\/timesheets(?:\/|$)/.test(new URL(request.url()).pathname)) {
      timeWrites++;
    }
  });
  const button = await open();
  const row = (index: number) => page.getByRole('group', { name: 'Abschnitt ' + index, exact: true });
  const input = (index: number, label: string) => row(index).getByLabel(label, { exact: true });
  const select = (index: number, name: string) => row(index).getByRole('combobox', { name, exact: true });

  await expect(page.locator('#own-time-list')).toBeFocused();
  await button('Zeit erfassen').press('Enter');
  await expect(page.locator('#own-time-new')).toBeFocused();
  await input(1, 'Beginn · Datum').fill('2027-10-31');
  await input(1, 'Beginn · Uhrzeit').fill('02:30');
  await select(1, 'Beginn · UTC-Versatz').selectOption('+02:00');
  await input(1, 'Ende · Uhrzeit').fill('02:30');
  await select(1, 'Ende · UTC-Versatz').selectOption('+01:00');
  const viewport = page.viewportSize();
  await page.setViewportSize({ width: 390, height: 900 });
  const berlinHelp = button('Hilfe: Berliner Datum und Zeitumstellung');
  const berlinExplanation = page.getByText('Maßgeblich ist immer die Berliner Ortszeit, unabhängig von der Gerätezeitzone.', { exact: false });
  await expect(berlinHelp).toHaveAttribute('aria-expanded', 'false');
  await expect(berlinExplanation).toBeHidden();
  await berlinHelp.focus();
  await page.keyboard.press('Enter');
  await expect(berlinHelp).toHaveAttribute('aria-expanded', 'true');
  await expect(berlinExplanation).toBeVisible();
  await expect(input(1, 'Beginn · Datum')).toHaveValue('2027-10-31');
  await expect(input(1, 'Ende · Datum')).toHaveValue('2027-10-31');
  await expect(input(1, 'Beginn · Uhrzeit')).toHaveValue('02:30');
  await expect(input(1, 'Ende · Uhrzeit')).toHaveValue('02:30');
  await expect(select(1, 'Beginn · UTC-Versatz')).toHaveValue('+02:00');
  await expect(select(1, 'Ende · UTC-Versatz')).toHaveValue('+01:00');
  expect(timeWrites).toBe(0);
  await checkPlanning(page);
  await page.keyboard.press('Escape');
  await expect(berlinHelp).toBeFocused();
  await expect(berlinExplanation).toBeHidden();
  expect(timeWrites).toBe(0);
  if (viewport) await page.setViewportSize(viewport);
  await checkPlanning(page);

  const created = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/me/timesheets'));
  await button('Zeit speichern').click();
  const response = await created;
  expect(response.status()).toBe(201);
  expect(timeWrites).toBe(1);
  const saved = await response.json();
  const bounds = { start: '2027-10-31T00:30:00Z', end: '2027-10-31T01:30:00Z' };
  expect(saved).toMatchObject({ ...bounds, intervals: [{ kind: 'Work', ...bounds }],
    totalsTicks: { work: '36000000000', travel: '0', break: '0' } });
  expect(response.headers().location).toBe(new URL(response.url()).pathname + '/' + saved.id);
  const totals = page.locator('.own-time-totals dd');
  await expect(totals).toHaveText(['1 Std.', '0 Min.', '0 Min.']);
  await page.setViewportSize({ width: 390, height: 900 });
  // openPlanning navigates back to the sign-in page and chooses the account and tenant again.
  await open();
  const read = page.waitForResponse(r => r.request().method() === 'GET' && r.url().endsWith('/me/timesheets/' + saved.id));
  await page.getByRole('button', { name: /Aufzeichnung ab .*02:30 UTC\+02:00 öffnen/ }).click();
  expect(await (await read).json()).toEqual(saved);
  await expect(totals).toHaveText(['1 Std.', '0 Min.', '0 Min.']);
  const sections = page.getByRole('table', { name: 'Erfasste Abschnitte' });
  await expect(sections).toContainText('02:30 UTC+02:00');
  await expect(sections).toContainText('02:30 UTC+01:00');
  await checkPlanning(page);

  await button('Zur Übersicht').click();
  await button('Zeit erfassen').click();
  await select(1, 'Zeitart').selectOption('Travel');
  await input(1, 'Beginn · Datum').fill('2027-10-31');
  await input(1, 'Beginn · Uhrzeit').fill('02:30');
  await select(1, 'Beginn · UTC-Versatz').selectOption('+01:00');
  await input(1, 'Ende · Uhrzeit').fill('02:30:00,00000011');
  await button('Zeit speichern').click();
  await expect(page.getByRole('alert')).toContainText('Datum und Uhrzeit');
  expect(timeWrites).toBe(1);
  await input(1, 'Ende · Uhrzeit').fill('02:30:00,0000001');
  await select(1, 'Ende · UTC-Versatz').selectOption('+01:00');
  await button('Abschnitt hinzufügen').click();
  await select(2, 'Zeitart').selectOption('Break');
  await input(2, 'Beginn · Uhrzeit').fill('02:35');
  await select(2, 'Beginn · UTC-Versatz').selectOption('+01:00');
  await input(2, 'Ende · Uhrzeit').fill('02:45');
  await select(2, 'Ende · UTC-Versatz').selectOption('+01:00');
  const narrowViewport = page.viewportSize();
  await page.setViewportSize({ width: 320, height: 900 });
  const intervalsHelp = button('Hilfe: Zeitarten und Lücken');
  const intervalsExplanation = page.getByText('Für eine durchgehende Zeit genügt ein Abschnitt.', { exact: false });
  await expect(intervalsHelp).toHaveAttribute('aria-expanded', 'false');
  await expect(intervalsExplanation).toBeHidden();
  await intervalsHelp.tap();
  await expect(intervalsHelp).toHaveAttribute('aria-expanded', 'true');
  await expect(intervalsExplanation).toBeVisible();
  await expect(row(1)).toBeVisible();
  await expect(row(2)).toBeVisible();
  await expect(select(1, 'Zeitart')).toHaveValue('Travel');
  await expect(select(2, 'Zeitart')).toHaveValue('Break');
  await expect(input(1, 'Ende · Uhrzeit')).toHaveValue('02:30:00,0000001');
  await expect(input(2, 'Beginn · Uhrzeit')).toHaveValue('02:35');
  await expect(input(2, 'Ende · Uhrzeit')).toHaveValue('02:45');
  await expect(select(2, 'Beginn · UTC-Versatz')).toHaveValue('+01:00');
  await expect(select(2, 'Ende · UTC-Versatz')).toHaveValue('+01:00');
  expect(timeWrites).toBe(1);
  await checkPlanning(page);
  await intervalsHelp.tap();
  await expect(intervalsExplanation).toBeHidden();
  await expect(select(2, 'Zeitart')).toHaveValue('Break');
  expect(timeWrites).toBe(1);
  if (narrowViewport) await page.setViewportSize(narrowViewport);
  await button('Zeit speichern').click();
  await expect(totals).toHaveText(['0 Min.', '0,0000001 Sek.', '10 Min.']);
  expect(timeWrites).toBe(2);
  await expect(sections).toContainText('02:30:00,0000001 UTC+01:00');
  await checkPlanning(page);
  await button('Zur Übersicht').click();
  await button('Zeit erfassen').click();
  await input(1, 'Beginn · Datum').fill('2027-03-28');
  await input(1, 'Beginn · Uhrzeit').fill('02:30');
  await input(1, 'Ende · Uhrzeit').fill('03:30');
  let submissions = 0;
  page.on('request', request => {
    if (request.method() === 'POST' && request.url().endsWith('/me/timesheets')) submissions++;
  });
  await button('Zeit speichern').click();
  await expect(page.getByRole('alert')).toContainText('gibt es in Berlin nicht');
  expect(submissions).toBe(0);
  expect(timeWrites).toBe(2);
  await input(1, 'Beginn · Uhrzeit').fill('01:30');
  await button('Zeit speichern').click();
  await expect(totals).toHaveText(['1 Std.', '0 Min.', '0 Min.']);
  expect(submissions).toBe(1);
  expect(timeWrites).toBe(3);
});

test('keeps a one-tick midnight recording unchanged on overlap after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Zeiterfassung · Testwerk', 'Eigene Zeiten', 'b');
  async function midnight() {
    await button('Zeit erfassen').click();
    await page.getByRole('combobox', { name: 'Zeitart', exact: true }).selectOption('Travel');
    await page.getByLabel('Beginn · Datum').fill('2027-01-04');
    await page.getByLabel('Beginn · Uhrzeit').fill('23:59:59,9999999');
    await page.getByLabel('Ende · Datum').fill('2027-01-05');
    await page.getByLabel('Ende · Uhrzeit').fill('00:00');
    const response = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/me/timesheets'));
    await button('Zeit speichern').click();
    return response;
  }

  const original = await midnight();
  expect(original.status()).toBe(201);
  expect(await original.json()).toMatchObject({
    start: '2027-01-04T22:59:59.9999999Z', end: '2027-01-04T23:00:00Z', totalsTicks: { travel: '1' }
  });
  await expect(page.locator('#own-time-detail')).toBeVisible();
  await button('Zur Übersicht').click();
  await expect(page.locator('#own-time-list')).toBeFocused();
  expect((await midnight()).status()).toBe(409);
  await expect(page.getByRole('alert')).toContainText('überschneidet sich');
  await button('Abbrechen').click();
  await page.getByRole('button', { name: /Aufzeichnung ab .*23:59:59,9999999 UTC\+01:00 öffnen/ }).click();
  await expect(page.locator('.own-time-totals dd')).toHaveText(['0 Min.', '0,0000001 Sek.', '0 Min.']);
  await expect(page.getByRole('table', { name: 'Erfasste Abschnitte' })).toContainText('05.01.2027 · 00:00 UTC+01:00');
});
