import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test('keeps a qualified assignment on conflict and moves it into a covered slot after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Disposition · Prüfstand', 'Plantafel', 'b');
  await page.getByLabel('Datum', { exact: true }).fill('2031-01-15');
  await button('Anzeigen').click();
  const booking = page.getByRole('button', { name: /Montage mit Pflicht.*verschieben/ });

  async function move(at: string, status: number) {
    await booking.click();
    await page.getByLabel('Beginn in Berlin').fill(at);
    const response = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/move'));
    await button('Verschiebung speichern').click();
    expect((await response).status()).toBe(status);
  }

  await expect(booking).toContainText('11:00–12:00');
  await move('10:00', 409);
  await expect(page.getByRole('alert')).toContainText('nicht übernommen');
  await expect(page.locator('#board-result')).toHaveText('Aktueller Termin');
  await expect(page.getByRole('main')).toContainText('11:00–12:00');
  await button('Zur Plantafel').click();
  await expect(booking).toContainText('11:00–12:00');

  await move('09:00', 200);
  await expect(page.locator('#board-result')).toHaveText('Termin verschoben');
  await button('Zur Plantafel').click();
  await expect(booking).toContainText('09:00–10:00');
  await checkPlanning(page);
});
