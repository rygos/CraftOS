import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ timezoneId: 'America/New_York', hasTouch: true });

test('submits precise Berlin actuals and preserves another person’s monthly decision after migration', async ({ page }) => {
  const open = (account: string) => openPlanning(page, 'Monatsprüfung · Montage', 'Eigene Zeiten', account);
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const history = page.locator('.time-periods > li');
  const totals = page.locator('.own-time-totals').first().locator('dd');
  const actuals = ['1 Std. 0,0000001 Sek.', '10 Min.', '15 Min.', '5 Min.'];
  let periodWrites = 0;
  page.on('request', request => {
    if (['POST', 'PUT', 'PATCH', 'DELETE'].includes(request.method()) &&
        /\/time-tracking\/companies\/[^/]+\/(?:me\/)?periods(?:\/|$)/.test(new URL(request.url()).pathname)) {
      periodWrites++;
    }
  });

  async function applicant() {
    await open('a');
    await button('Nordhafen Gebäudetechnik').press('Enter');
    await button('Eigene Monatszeiten').press('Enter');
    await expect(page.locator('#own-period')).toBeFocused();
    await page.getByLabel('Monat', { exact: true }).fill('2025-10');
    await button('Monatsstand laden').press('Enter');
    await expect(page.getByText('Aktueller Stand · 10.2025')).toBeVisible();
  }
  async function submit(version: number) {
    const before = periodWrites;
    const sent = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/me/periods/2025-10'));
    await button('Monat einreichen').press('Enter');
    const response = await sent;
    expect(response.status()).toBe(201);
    expect(response.request().postDataJSON()).toEqual({ requestId: expect.any(String), preview: expect.any(String) });
    const receipt = await response.json();
    expect(receipt.version).toBe(version);
    await expect(history.first()).toContainText('Version ' + version + ' · Offen');
    await expect(history.first()).toContainText(receipt.id);
    await expect(button('Monat einreichen')).toHaveCount(0);
    expect(periodWrites).toBe(before + 1);
    return receipt.id;
  }
  async function review(id: string, approved: boolean) {
    await open('b');
    await expect(button('Zeit erfassen')).toHaveCount(0);
    await expect(button('Eigene Monatszeiten')).toHaveCount(0);
    await button('Monatszeiten prüfen').press('Enter');
    await expect(page.locator('#period-review')).toBeFocused();
    await expect(history).toHaveCount(1);
    await expect(history).toContainText(id);
    await expect(button('Entscheidung speichern')).toBeDisabled();
    const before = periodWrites;
    const choice = page.getByRole('combobox', { name: /Entscheidung für Monat 10.2025/ });
    await choice.selectOption({ label: approved ? 'Genehmigen' : 'Ablehnen' });
    if (approved) {
      const viewport = page.viewportSize();
      await page.setViewportSize({ width: 320, height: 900 });
      const help = button('Hilfe: Entscheidung über Monatszeiten');
      const explanation = page.getByText('Sie prüfen offene Anträge anderer Personen derselben Gesellschaft und Niederlassung.', { exact: false });
      await expect(help).toHaveAttribute('aria-expanded', 'false');
      await expect(explanation).toBeHidden();
      await help.tap();
      await expect(help).toHaveAttribute('aria-expanded', 'true');
      await expect(explanation).toBeVisible();
      await expect(choice).toHaveValue('approve');
      await expect(history).toContainText(id);
      await expect(button('Entscheidung speichern')).toBeEnabled();
      expect(periodWrites).toBe(before);
      await checkPlanning(page);
      await help.tap();
      await expect(explanation).toBeHidden();
      await expect(choice).toHaveValue('approve');
      expect(periodWrites).toBe(before);
      if (viewport) await page.setViewportSize(viewport);
    }
    await checkPlanning(page);
    const sent = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/' + id + '/decision'));
    await button('Entscheidung speichern').press('Enter');
    const response = await sent;
    expect(response.status()).toBe(201);
    expect(response.request().postDataJSON()).toEqual({ requestId: expect.any(String), approved });
    await expect(page.getByText('Keine offenen Monatsanträge in Ihrer Niederlassung.')).toBeVisible();
    expect(periodWrites).toBe(before + 1);
  }

  await applicant();
  await expect(totals).toHaveText(actuals);
  const viewport = page.viewportSize();
  await page.setViewportSize({ width: 390, height: 900 });
  const monthHelp = button('Hilfe: Monatsstand und Einreichung');
  const explanation = page.getByText('Maßgeblich ist ein abgeschlossener Berliner Kalendermonat.', { exact: false });
  await expect(monthHelp).toHaveAttribute('aria-expanded', 'false');
  await expect(explanation).toBeHidden();
  await monthHelp.focus();
  await page.keyboard.press('Enter');
  await expect(monthHelp).toHaveAttribute('aria-expanded', 'true');
  await expect(explanation).toBeVisible();
  await expect(page.getByLabel('Monat', { exact: true })).toHaveValue('2025-10');
  await expect(totals).toHaveText(actuals);
  await expect(button('Monat einreichen')).toBeVisible();
  expect(periodWrites).toBe(0);
  await checkPlanning(page);
  await page.keyboard.press('Escape');
  await expect(monthHelp).toBeFocused();
  await expect(explanation).toBeHidden();
  expect(periodWrites).toBe(0);
  if (viewport) await page.setViewportSize(viewport);
  await page.getByText('Abschnitte ansehen', { exact: true }).click();
  const intervals = page.getByRole('table', { name: 'Monatsabschnitte in Berliner Ortszeit' });
  await expect(intervals).toContainText('02:30 UTC+02:00');
  await expect(intervals).toContainText('02:30:00,0000001 UTC+01:00');
  await expect(intervals).toContainText('Lücke');
  await checkPlanning(page);
  const first = await submit(1);
  await button('Zur Übersicht').click();
  await button('Monatszeiten prüfen').click();
  await expect(page.getByText('Keine offenen Monatsanträge in Ihrer Niederlassung.')).toBeVisible();
  await expect(button('Entscheidung speichern')).toHaveCount(0);

  await review(first, true);
  await page.setViewportSize({ width: 390, height: 900 });
  await applicant();
  await expect(history).toContainText('Version 1 · Genehmigt');
  await expect(page.getByText('Dieser Stand ist bereits genehmigt.')).toBeVisible();
  await expect(button('Monat einreichen')).toHaveCount(0);
  await button('Zur Übersicht').click();
  await button('Zeit erfassen').click();
  await page.getByLabel('Beginn · Datum').fill('2025-10-27');
  await page.getByLabel('Beginn · Uhrzeit').fill('08:00');
  await page.getByLabel('Ende · Uhrzeit').fill('08:01');
  await button('Zeit speichern').click();
  await expect(totals).toHaveText(['1 Min.', '0 Min.', '0 Min.']);
  await applicant();
  await expect(totals).toHaveText(['1 Std. 1 Min. 0,0000001 Sek.', ...actuals.slice(1)]);
  const next = await submit(2);
  await expect(history.first()).toContainText('Vorherige Freigabe ' + first);
  await review(next, false);
  await applicant();
  await expect(history).toHaveCount(2);
  await expect(history.first()).toContainText('Version 2 · Abgelehnt');
  await expect(history.last()).toContainText('Version 1 · Genehmigt');
  await expect(history.last().locator('dd')).toHaveText(actuals);
  expect(periodWrites).toBe(4);
  await checkPlanning(page);
});

test('withdraws the original branch request and resubmits for the new branch after migration', async ({ page }) => {
  const open = (account: string) => openPlanning(page, 'Monatsprüfung · Montage', 'Eigene Zeiten', account);
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const history = page.locator('.time-periods > li');
  const withdraw = page.getByText('Monatsantrag zurücknehmen', { exact: true });
  const empty = page.getByText('Keine offenen Monatsanträge in Ihrer Niederlassung.');
  const actuals = ['2 Std.', '0 Min.', '0 Min.', '0 Min.'];
  async function own() {
    await open('a');
    await button('Nordhafen Gebäudetechnik').click();
    await button('Eigene Monatszeiten').click();
    await page.getByLabel('Monat', { exact: true }).fill('2025-09');
    await button('Monatsstand laden').click();
    await expect(page.getByText('Aktueller Stand · 09.2025')).toBeVisible();
  }

  // The fixture transferred both employees to Kiel after submission in Hamburg.
  await open('b');
  await button('Monatszeiten prüfen').click();
  await expect(empty).toBeVisible();
  await page.setViewportSize({ width: 390, height: 900 });
  await own();
  await expect(history).toContainText('Version 1 · Offen');
  await expect(button('Monat einreichen')).toHaveCount(0);
  const original = await history.locator('p').first().innerText();
  await withdraw.press('Enter');
  await checkPlanning(page);
  const withdrawn = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/withdraw'));
  await button('Rücknahme bestätigen').press('Enter');
  const response = await withdrawn;
  expect(response.status()).toBe(201);
  expect(response.request().postDataJSON()).toEqual({ requestId: expect.any(String) });
  const first = await response.json();
  expect(original).toContain(first.id);
  expect(response.url()).toContain('/me/periods/' + first.id + '/withdraw');
  await expect(history).toContainText('Version 1 · Zurückgenommen');
  await expect(withdraw).toHaveCount(0);

  await own();
  const submitted = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/me/periods/2025-09'));
  await button('Monat einreichen').click();
  const next = await submitted;
  expect(next.status()).toBe(201);
  const second = await next.json();
  expect(second.version).toBe(2);
  expect(second.id).not.toBe(first.id);
  await expect(history.first()).toContainText('Version 2 · Offen');

  await open('b');
  await button('Monatszeiten prüfen').click();
  await expect(history).toHaveCount(1);
  await expect(history).toContainText(second.id);
  await expect(history).not.toContainText(first.id);
  await expect(history.locator('dd')).toHaveText(actuals);
  await expect(withdraw).toHaveCount(0);
  await page.getByRole('combobox', { name: /Entscheidung für Monat 09.2025/ }).selectOption({ label: 'Genehmigen' });
  const accepted = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/' + second.id + '/decision'));
  await button('Entscheidung speichern').click();
  expect((await accepted).status()).toBe(201);
  await expect(empty).toBeVisible();
  await own();
  await expect(history).toHaveCount(2);
  await expect(history.first()).toContainText('Version 2 · Genehmigt');
  await expect(history.last()).toContainText('Version 1 · Zurückgenommen');
  await expect(history.last().locator('p').first()).toHaveText(original, { useInnerText: true });
  await expect(history.last().locator('dd')).toHaveText(actuals);
  await expect(withdraw).toHaveCount(0);
  await expect(button('Monat einreichen')).toHaveCount(0);
  await checkPlanning(page);
});
