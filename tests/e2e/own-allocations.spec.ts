import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ timezoneId: 'America/New_York' });

test('assigns saved work to two open project tasks without changing the recording after migration', async ({ page }) => {
  const open = () => openPlanning(page, 'Auftragszeiten · Werkprojekt', 'Eigene Zeiten', 'b');
  const button = await open();
  const sheet = page.getByRole('button', { name: /Aufzeichnung ab 01\.02\.2028 · 08:00 UTC\+01:00 öffnen/ });
  const select = (name: string) => page.getByRole('combobox', { name, exact: true });
  const totals = page.locator('.own-time-totals dd');
  const save = button('Zuordnung speichern');
  await sheet.press('Enter');
  await expect(totals).toHaveText(['2 Std.', '0 Min.', '0 Min.']);
  await button('Auftragszeiten').press('Enter');
  await expect(page.locator('#own-allocations')).toBeFocused();
  await expect(totals).toHaveText(['2 Std.', '0 Min.', '0 Min.', '0 Min.']);

  async function assign(task: string, start: string, end: string, billable: boolean) {
    await button('Arbeit zuordnen').press('Enter');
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
    const post = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/allocations'));
    await save.press('Enter');
    const response = await post;
    expect(response.status()).toBe(201);
    const body = response.request().postDataJSON();
    expect(Object.keys(body).sort()).toEqual(['billable', 'customerId', 'end', 'projectId', 'projectRevision',
      'requestId', 'start', 'taskId']);
    expect(body).toMatchObject({ billable, start: '2028-02-01T' + start + ':00+01:00',
      end: '2028-02-01T' + end + ':00+01:00' });
    await expect(page.locator('#own-allocations')).toBeFocused();
  }

  await assign('Montage · A-101 · Paket 101 · Werkhalle', '08:00', '08:45', true);
  await expect(totals).toHaveText(['2 Std.', '45 Min.', '45 Min.', '0 Min.']);
  await page.setViewportSize({ width: 390, height: 900 });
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
});
