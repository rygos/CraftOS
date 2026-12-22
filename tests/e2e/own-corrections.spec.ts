import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ timezoneId: 'America/New_York' });

test('keeps the original and applies only another person’s approved work end after migration', async ({ page }) => {
  const open = (account: string) => openPlanning(page, 'Zeitprüfung · Montage', 'Eigene Zeiten', account);
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const totals = page.locator('.own-time-totals').first().locator('dd');
  const history = page.locator('.time-corrections li');

  async function employee() {
    await open('a');
    await button('Nordhafen Gebäudetechnik').press('Enter');
    await page.getByRole('button', { name: /Aufzeichnung ab 25\.04\.2028 · 08:00 UTC\+02:00 öffnen/ }).click();
  }
  async function propose(clock: string, reason: string, version: number) {
    await page.getByLabel('Neues Ende · Uhrzeit').fill(clock);
    await page.getByLabel('Begründung', { exact: true }).fill(reason);
    const sent = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/corrections'));
    await button('Korrektur beantragen').press('Enter');
    const response = await sent;
    expect(response.status()).toBe(201);
    const input = response.request().postDataJSON();
    expect(input).toEqual({ requestId: expect.any(String), baseVersion: version, reason,
      end: '2028-04-25T' + clock + ':00+02:00' });
    await expect(history.first()).toContainText('Offen');
    await expect(button('Korrektur beantragen')).toHaveCount(0);
  }
  async function review(approved: boolean, reason: string) {
    await open('b');
    await expect(button('Zeit erfassen')).toHaveCount(0);
    await button('Zeitkorrekturen prüfen').press('Enter');
    await expect(page.locator('#time-review')).toBeFocused();
    await expect(history).toHaveCount(1);
    await expect(history).toContainText(reason);
    await expect(button('Entscheidung speichern')).toBeDisabled();
    await page.getByRole('combobox', { name: /Entscheidung für Antrag/ })
      .selectOption({ label: approved ? 'Genehmigen' : 'Ablehnen' });
    await checkPlanning(page);
    const sent = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/decision'));
    await button('Entscheidung speichern').press('Enter');
    const response = await sent;
    expect(response.status()).toBe(201);
    expect(response.request().postDataJSON()).toEqual({ requestId: expect.any(String), approved });
    await expect(page.getByText('Keine offenen Anträge in Ihrer Niederlassung.')).toBeVisible();
  }

  await employee();
  await expect(totals).toHaveText(['2 Std.', '0 Min.', '0 Min.']);
  await button('Zeitkorrekturen').press('Enter');
  await expect(page.locator('#own-corrections')).toBeFocused();
  await expect(page.getByLabel('Neues Ende · Uhrzeit')).toHaveValue('10:00');
  await page.getByLabel('Neues Ende · Uhrzeit').fill('09:30');
  await page.getByLabel('Begründung', { exact: true }).fill('  ');
  await button('Korrektur beantragen').click();
  await expect(page.getByRole('alert')).toContainText('Begründung');
  await checkPlanning(page);
  await propose('09:30', 'Montage früher beendet', 0);
  await expect(totals).toHaveText(['2 Std.', '2 Std.']);
  await button('Zur Aufzeichnung').click();
  await button('Zur Übersicht').click();
  await button('Zeitkorrekturen prüfen').click();
  await expect(page.getByText('Keine offenen Anträge in Ihrer Niederlassung.')).toBeVisible();
  await expect(button('Entscheidung speichern')).toHaveCount(0);

  await review(true, 'Montage früher beendet');
  await page.setViewportSize({ width: 390, height: 900 });
  await employee();
  await expect(totals).toHaveText(['1 Std. 30 Min.', '0 Min.', '0 Min.']);
  await button('Zeitkorrekturen').click();
  await expect(totals).toHaveText(['2 Std.', '1 Std. 30 Min.']);
  await expect(history.first()).toContainText('Genehmigt');
  await expect(history.first()).toContainText('09:30 UTC+02:00');
  await checkPlanning(page);
  await propose('09:45', 'Zeitpunkt nochmals prüfen', 1);
  await review(false, 'Zeitpunkt nochmals prüfen');
  await employee();
  await expect(totals).toHaveText(['1 Std. 30 Min.', '0 Min.', '0 Min.']);
  await button('Zeitkorrekturen').click();
  await expect(history).toHaveCount(2);
  await expect(history.nth(0)).toContainText('Abgelehnt');
  await expect(history.nth(1)).toContainText('Genehmigt');
  await expect(totals).toHaveText(['2 Std.', '1 Std. 30 Min.']);
  await checkPlanning(page);
});

test('checks the Berlin gap and preserves a selected offset and the final tick after migration', async ({ page }) => {
  const open = (account: string) => openPlanning(page, 'Zeitprüfung · Montage', 'Eigene Zeiten', account);
  async function night() {
    const button = await open('a');
    await button('Nordhafen Gebäudetechnik').click();
    await page.getByRole('button', { name: /Aufzeichnung ab 30\.10\.2027 · 23:55 UTC\+02:00 öffnen/ }).click();
    await button('Zeitkorrekturen').click();
    return button;
  }
  const button = await night();
  const day = page.getByLabel('Neues Ende · Datum');
  const clock = page.getByLabel('Neues Ende · Uhrzeit');
  const offset = page.getByLabel('Neues Ende · UTC-Versatz');
  await expect(clock).toHaveValue('02:30:00,0000001');
  await expect(offset).toHaveValue('+01:00');
  await day.fill('2028-03-26');
  await page.getByLabel('Begründung', { exact: true }).fill('Erste Stunde der Zeitumstellung');
  let submissions = 0;
  page.on('request', request => {
    if (request.method() === 'POST' && request.url().endsWith('/corrections')) submissions++;
  });
  await button('Korrektur beantragen').click();
  await expect(page.getByRole('alert')).toContainText('gibt es in Berlin nicht');
  expect(submissions).toBe(0);
  await day.fill('2027-10-31');
  await clock.fill('02:30:00,0000002');
  await expect(offset).toHaveValue('');
  await offset.selectOption('+02:00');
  const sent = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/corrections'));
  await button('Korrektur beantragen').click();
  const response = await sent;
  expect(response.status()).toBe(201);
  expect(response.request().postDataJSON()).toMatchObject({ baseVersion: 2, end: '2027-10-31T02:30:00.0000002+02:00' });
  await expect(page.getByText('Ein Antrag ist noch offen.')).toBeVisible();
  expect(submissions).toBe(1);

  await open('b');
  await button('Zeitkorrekturen prüfen').click();
  const item = page.locator('.time-corrections li');
  await expect(item).toContainText('02:30:00,0000001 UTC+01:00');
  await expect(item).toContainText('02:30:00,0000002 UTC+02:00');
  await page.getByRole('combobox', { name: /Entscheidung für Antrag/ }).selectOption('approve');
  await button('Entscheidung speichern').click();
  await expect(page.getByText('Keine offenen Anträge in Ihrer Niederlassung.')).toBeVisible();
  await night();
  await expect(clock).toHaveValue('02:30:00,0000002');
  await expect(offset).toHaveValue('+02:00');
  await expect(page.locator('.own-time-totals').first().locator('dd').last()).toHaveText('2 Std. 35 Min. 0,0000002 Sek.');
});

test('withdraws an old-branch request and submits a new one in Kiel after migration', async ({ page }) => {
  const open = (account: string) => openPlanning(page, 'Zeitprüfung · Montage', 'Eigene Zeiten', account);
  const history = page.locator('.time-corrections li');
  const totals = page.locator('.own-time-totals').first().locator('dd');
  const action = page.getByText('Korrekturantrag zurücknehmen', { exact: true });
  async function personal() {
    const button = await open('a');
    await button('Nordhafen Gebäudetechnik').click();
    await page.getByRole('button', { name: /Aufzeichnung ab 12\.11\.2027 · 08:00 UTC\+01:00 öffnen/ }).click();
    await button('Zeitkorrekturen').click();
    return button;
  }

  await page.setViewportSize({ width: 390, height: 900 });
  const button = await personal();
  await expect(history).toContainText('Offen');
  await expect(button('Korrektur beantragen')).toHaveCount(0);
  await action.press('Enter');
  await expect(button('Rücknahme bestätigen')).toBeVisible();
  await checkPlanning(page);
  const sent = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/withdraw'));
  await button('Rücknahme bestätigen').press('Enter');
  const response = await sent;
  expect(response.status()).toBe(201);
  expect(response.request().postDataJSON()).toEqual({ requestId: expect.any(String) });
  await expect(history).toContainText('Zurückgenommen');
  await expect(history).not.toContainText(/Offen|Genehmigt|Abgelehnt/);
  await expect(totals).toHaveText(['2 Std.', '2 Std.']);
  await expect(action).toHaveCount(0);

  await personal();
  await expect(history).toContainText('Zurückgenommen');
  await expect(page.getByLabel('Neues Ende · Uhrzeit')).toHaveValue('10:00');
  await page.getByLabel('Neues Ende · Uhrzeit').fill('09:30');
  await page.getByLabel('Begründung', { exact: true }).fill('Ende in Kiel nachgeprüft');
  await button('Korrektur beantragen').click();
  await expect(history.first()).toContainText('Offen');
  await expect(action).toHaveCount(1);

  await open('b');
  await button('Zeitkorrekturen prüfen').click();
  await expect(history).toHaveCount(1);
  await expect(history).toContainText('Ende in Kiel nachgeprüft');
  await expect(action).toHaveCount(0);
  await page.getByRole('combobox', { name: /Entscheidung für Antrag/ }).selectOption('approve');
  await button('Entscheidung speichern').click();
  await expect(page.getByText('Keine offenen Anträge in Ihrer Niederlassung.')).toBeVisible();
  await personal();
  await expect(history).toHaveCount(2);
  await expect(history.first()).toContainText('Genehmigt');
  await expect(history.last()).toContainText('Zurückgenommen');
  await expect(totals).toHaveText(['2 Std.', '1 Std. 30 Min.']);
  await expect(action).toHaveCount(0);
  await checkPlanning(page);
});
