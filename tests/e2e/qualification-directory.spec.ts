import { randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import { navigate } from './navigation';
import { checkPlanning, openPlanning } from './planning';

const tenant = 'Disposition · Fachkunde';
const type = 'Schaltberechtigung';
const day = '2031-10-26'; // 25 hours in Berlin
const review = 'Qualifikation erneut prüfen';

async function openPersonnel(page: Page) {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button('Verbinden').click();
  await page.getByRole('button', { name: /^Mein Profil\b/ }).click();
  await button('Benutzerverwaltung').click();
  await page.getByLabel('Name oder Benutzername').fill('fachkunde.test');
  await button('Suchen').click();
  await button('Aktivierungscode für fachkunde.test').click();
  const code = await page.getByLabel('Einmalcode').inputValue();
  await button('Anzeige schließen').click();
  await navigate(page, 'Abmelden');
  await button('Konto aktivieren').click();
  await page.getByLabel('Aktivierungscode', { exact: true }).fill(code);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(randomBytes(28).toString('base64url'));
  await page.getByLabel('Gerätename').fill('Fachkunde');
  await button('Aktivieren und anmelden').click();
  await button(tenant).click();
  await navigate(page, 'Mitarbeitende');
  return button;
}

test('separates HR revisions from the dispatch review and cancellation after migration', async ({ page, browser }) => {
  const hr = await openPersonnel(page);
  await expect(page.locator('#staff-list')).toBeVisible();
  await expect(page.getByLabel('Gesellschaft', { exact: true })).toHaveCount(0);
  await hr('Qualifikationsarten').press('Enter');
  await hr('Art anlegen').click();
  await page.getByLabel('Bezeichnung', { exact: true }).fill('Prüffeld');
  await hr('Speichern').click();
  await hr('Prüffeld bearbeiten').click();
  await page.getByLabel('Bezeichnung', { exact: true }).fill(type);
  await hr('Speichern').click();
  await expect(hr(type + ' bearbeiten')).toBeVisible();
  await hr('Zum Verzeichnis').click();
  await hr('Qualifikationen von Mira Thiel · NH-012').click();
  await page.setViewportSize({ width: 390, height: 844 });
  const correct = page.getByRole('button', { name: /^Korrigieren · Schaltberechtigung/ });
  async function through(end: string, revision: number) {
    await page.getByLabel('Gültig bis').fill(end);
    await hr('Speichern').click();
    await expect(page.locator('.qualification-row')).toContainText('Stand ' + revision);
  }
  await hr('Qualifikation zuordnen').click();
  await page.getByRole('combobox', { name: 'Qualifikationsart', exact: true }).selectOption({ label: type });
  await page.getByLabel('Gültig ab').fill('2031-10-25');
  await through(day, 1);
  await checkPlanning(page);

  const board = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    const plan = await openPlanning(board, tenant, 'Plantafel', 'b');
    const field = (name: string) => board.getByLabel(name, { exact: true });
    const select = (name: string) => board.getByRole('combobox', { name, exact: true });
    const choice = select('Pflichtqualifikation');
    await plan('Einsatz planen').click();
    await field('Einsatz').fill('Schaltfeld');
    await select('Verantwortlich').selectOption({ label: 'Joris Brandt · NH-024' });
    await field('Datum').fill(day);
    await field('Beginn in Berlin').fill('23:00');
    await field('Zeitfenster').fill('1');
    await choice.selectOption({ label: type });
    await plan('Zeiten prüfen').click();
    await expect(board.getByText('Pflichtqualifikation nicht durchgehend erfüllt')).toBeVisible();
    await expect(board.getByRole('button', { name: /^Auswählen/ })).toHaveCount(0);
    await plan('Eingaben prüfen').click();
    await select('Verantwortlich').selectOption({ label: 'Mira Thiel · NH-012' });
    await plan('Zeiten prüfen').click();
    await board.getByRole('button', { name: /^Auswählen .*23:00 Uhr$/ }).press('Enter');
    await expect(board.getByText('Pflichtqualifikation · ' + type)).toBeVisible();
    await plan('Einsatz buchen').click();
    await expect(board.locator('#board-result')).toHaveText('Einsatz gebucht');
    await plan('Zur Plantafel').click();
    const booking = board.getByRole('button', { name: /Schaltfeld.*verschieben/ });
    await expect(booking).toContainText('23:00–00:00');
    const existing = board.getByRole('button', { name: /Vorbereitung.*verschieben/ });
    const plain = board.getByRole('button', { name: /Begleitfahrt.*verschieben/ });
    await existing.click();
    await expect(choice.locator('option:checked')).toHaveText('Keine Vorgabe');
    await choice.selectOption({ label: type });
    await field('Beginn in Berlin').fill('08:30');
    await plan('Verschiebung speichern').click();
    await expect(board.locator('#board-result')).toHaveText('Termin verschoben');
    await plan('Zur Plantafel').click();
    await expect(existing).toContainText('08:30–09:30');
    await correct.click();
    await through('2031-10-25', 2);
    await plan('Aktualisieren').click();
    await expect(booking).toContainText(review);
    await expect(existing).not.toContainText(review);
    await expect(plain).not.toContainText(review);
    await booking.click();
    await expect(choice.locator('option:checked')).toHaveText('Beibehalten · ' + type);
    await field('Beginn in Berlin').fill('22:00');
    const response = board.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/move'));
    await plan('Verschiebung speichern').click();
    expect((await response).status()).toBe(409);
    await expect(board.locator('#board-result')).toHaveText('Aktueller Termin');
    await expect(board.getByRole('main')).toContainText('23:00–00:00');
    await plan('Zur Plantafel').click();
    await expect(booking).toContainText(review);

    await correct.click();
    await through(day, 3);
    await plan('Aktualisieren').click();
    await expect(booking).not.toContainText(review);
    await booking.click();
    await field('Beginn in Berlin').fill('22:00');
    await plan('Verschiebung speichern').click();
    await expect(board.locator('#board-result')).toHaveText('Termin verschoben');
    await plan('Zur Plantafel').click();
    await expect(booking).toContainText('22:00–23:00');

    await page.getByRole('button', { name: /^Widerrufen · Schaltberechtigung/ }).click();
    await hr('Widerruf bestätigen').click();
    await page.getByText('Historie (4)').click();
    const history = page.locator('.qualification-history');
    for (const label of ['Zugeordnet · Stand 1', 'Korrigiert · Stand 2', 'Korrigiert · Stand 3', 'Widerrufen · Stand 4'])
      await expect(history).toContainText(label);
    await expect(correct).toHaveCount(0);
    await checkPlanning(page);
    await board.setViewportSize({ width: 390, height: 844 });
    await plan('Aktualisieren').click();
    await expect(booking).toContainText(review);
    await expect(existing).toContainText(review);
    await expect(plain).not.toContainText(review);
    await expect(board.getByRole('main')).not.toContainText('Bearbeitet durch Mitglied');
    await checkPlanning(board);
    await navigate(board, 'Kalender');
    await field('Ab dem').fill(day);
    await plan('Zeitraum anzeigen').click();
    await expect(board.getByText(review)).toBeVisible();
    await plan('Begleitfahrt bearbeiten').click();
    await choice.selectOption({ label: type });
    const update = board.waitForResponse(r => r.request().method() === 'POST' && r.url().includes('/appointments/'));
    await plan('Änderungen speichern').click();
    expect((await update).status()).toBe(409);
    await plan('Abbrechen').click();
    await plan('Schaltfeld bearbeiten').click();
    await expect(choice.locator('option:checked')).toHaveText('Beibehalten · ' + type);
    await plan('Abbrechen').click();
    await plan('Schaltfeld absagen').click();
    await plan('Absage bestätigen').click();
    await expect(board.locator('#calendar-result')).toHaveText('Termin abgesagt');
    await expect(board.getByText(review)).toHaveCount(0);
  } finally {
    await board.close();
  }
});
