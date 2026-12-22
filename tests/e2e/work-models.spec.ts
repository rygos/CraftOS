import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ timezoneId: 'America/New_York' });

test('pins HR weeks and evaluates only the current personal Berlin day after migration', async ({ page, browser }) => {
  const tenant = 'Zeitplanung · Wochenmodell';
  const hr = await openPlanning(page, tenant, 'Mitarbeitende');
  await hr('Wochenmodelle').press('Enter');
  await hr('Wochenmodell anlegen').press('Enter');
  await page.getByLabel('Modellname').fill('Montagewoche');
  for (const [day, amount] of Object.entries({
    Montag: 110, Dienstag: 120, Mittwoch: 90, Donnerstag: 75, Freitag: 60, Samstag: 0, Sonntag: 0,
  })) await page.getByLabel(day + ' · Soll in Min.').fill(String(amount));
  const credit = (kind: string) => page.getByLabel(kind + ' anrechnen');
  await credit('Arbeit').selectOption('yes');
  await credit('Fahrt').selectOption('yes');
  await credit('Pause').selectOption('no');
  await page.getByLabel('Höchstzeit je Schicht in Min.').fill('110');
  await page.getByLabel('Mindestruhe in Min.').fill('600');
  await checkPlanning(page);
  await hr('Speichern').press('Enter');
  await expect(hr('Neue Version · Montagewoche')).toBeVisible();
  await hr('Zum Verzeichnis').click();
  const openAssignment = () => hr('Wochenmodell von Mira Thiel · NH-012').press('Enter');
  await openAssignment();
  await hr('Wochenmodell zuordnen').click();
  const version = page.getByLabel('Modellversion');
  await version.selectOption({ label: 'Montagewoche · Version 1' });
  await page.getByLabel('Gültig ab').fill('2027-01-18');
  await page.getByLabel('Ende ausschließlich').fill('2027-01-19');
  await hr('Speichern').press('Enter');
  const edit = page.getByRole('button', { name: /^Korrigieren · Montagewoche · Version 1/ });
  await expect(edit).toBeVisible();

  const member = await browser.newPage({ baseURL: test.info().project.use.baseURL,
    timezoneId: 'America/New_York', viewport: { width: 390, height: 890 } });
  try {
    const self = await openPlanning(member, tenant, 'Eigene Zeiten', 'b');
    await expect(self('Zeit erfassen')).toHaveCount(0);
    await self('Tagesauswertung').press('Enter');
    await expect(member.locator('#own-work-day')).toBeFocused();
    const day = member.getByLabel('Kalendertag in Berlin');
    const totals = member.locator('.own-time-totals dd');
    const evaluate = async () => {
      const response = member.waitForResponse(r => r.url().endsWith('/me/work-days/2027-01-18'));
      await self('Tag auswerten').press('Enter');
      expect((await response).status()).toBe(200);
    };
    await day.fill('2027-01-18');
    await evaluate();
    await expect(totals).toHaveText(['1 Std. 30 Min.', '30 Min.', '15 Min.', '45 Min.', '1 Std. 50 Min.',
      '2 Std.', '+10 Min.', '10 Min.']);
    await expect(member.getByText('Höchstzeit überschritten', { exact: true })).toBeVisible();
    await checkPlanning(member);

    await hr('Zum Verzeichnis').click();
    await hr('Wochenmodelle').click();
    await hr('Neue Version · Montagewoche').click();
    await credit('Fahrt').selectOption('no');
    await credit('Pause').selectOption('yes');
    await hr('Speichern').click();
    await expect(page.getByText('Montagewoche · Version 2', { exact: true }).first()).toBeVisible();
    await evaluate();
    await expect(member.getByText(/Montagewoche · Profilversion 1/)).toBeVisible();
    await hr('Zum Verzeichnis').click();
    await openAssignment();
    await edit.click();
    await expect(version.locator('option:checked')).toHaveText('Montagewoche · Version 1');
    await version.selectOption({ label: 'Montagewoche · Version 2' });
    await hr('Speichern').click();
    await expect(page.getByRole('button', { name: /^Korrigieren · Montagewoche · Version 2/ })).toBeVisible();
    await evaluate();
    await expect(totals).toHaveText(['1 Std. 30 Min.', '30 Min.', '15 Min.', '45 Min.', '1 Std. 50 Min.',
      '1 Std. 45 Min.', '−5 Min.', '0 Min.']);
    await expect(member.getByText('Höchstzeit überschritten', { exact: true })).toHaveCount(0);
    await day.fill('2027-01-19');
    await expect(totals).toHaveCount(0);
    await self('Tag auswerten').press('Enter');
    await expect(member.getByText(/kein Arbeitszeitmodell zugeordnet/)).toBeVisible();
    await expect(totals.last()).toHaveText('Offen');
    await page.getByRole('button', { name: /^Widerrufen · Montagewoche · Version 2/ }).click();
    await hr('Widerruf bestätigen').click();
    await expect(page.getByRole('button', { name: /^Korrigieren · Montagewoche/ })).toHaveCount(0);
    await expect(hr('Wochenmodell zuordnen')).toBeVisible();
    await day.fill('2027-01-18');
    await evaluate();
    await expect(totals.first()).toHaveText('1 Std. 30 Min.');
    await expect(totals.last()).toHaveText('Offen');
  } finally {
    await member.close();
  }
});
