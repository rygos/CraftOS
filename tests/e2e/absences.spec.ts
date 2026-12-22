import { randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import { navigate } from './navigation';
import { checkPlanning, openPlanning } from './planning';

const tenant = 'Disposition · Schichtwechsel';
const day = '2031-10-26';
const review = 'Verfügbarkeit erneut prüfen';

async function openHR(page: Page) {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button('Verbinden').click();
  await page.getByRole('button', { name: /^Mein Profil\b/ }).click();
  await button('Benutzerverwaltung').click();
  await page.getByLabel('Name oder Benutzername').fill('abwesenheiten.test');
  await button('Suchen').click();
  await button('Aktivierungscode für abwesenheiten.test').click();
  const code = await page.getByLabel('Einmalcode').inputValue();
  await button('Anzeige schließen').click();
  await navigate(page, 'Abmelden');
  await button('Konto aktivieren').click();
  await page.getByLabel('Aktivierungscode', { exact: true }).fill(code);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(randomBytes(28).toString('base64url'));
  await page.getByLabel('Gerätename').fill('Personalplanung');
  await button('Aktivieren und anmelden').click();
  await button(tenant).click();
  await navigate(page, 'Mitarbeitende');
  await button('Abwesenheiten von Joris Brandt · NH-024').press('Enter');
  return button;
}

test('applies HR changes to team duty and ordinary appointments after migration', async ({ page, browser }) => {
  const hr = await openHR(page);
  await page.setViewportSize({ width: 390, height: 844 });
  const form = (name: string) => page.getByLabel(name, { exact: true });
  const kind = page.getByRole('combobox', { name: 'Abwesenheitsart', exact: true });
  const correct = page.getByRole('button', { name: /^Korrigieren ·/ });
  const dispatcher = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    const click = await openPlanning(dispatcher, tenant, 'Ressourcen', 'b');
    const field = (name: string) => dispatcher.getByLabel(name, { exact: true });
    const select = (name: string) => dispatcher.getByRole('combobox', { name, exact: true });
    const standby = dispatcher.getByRole('region', { name: 'Dienstabdeckung' })
      .getByRole('listitem').filter({ hasText: 'Bereitschaft' });
    await field('Datum').fill(day);
    await field('Beginn in Berlin').fill('09:00');
    await field('Dauer in Minuten').fill('120');
    await click('Anzeigen').click();
    await expect(standby).toContainText('Lückenlos');

    // A helper becomes unavailable after the dispatcher has selected a proposed time.
    await click('Einsatz planen').click();
    await field('Einsatz').fill('Teamprüfung');
    await select('Team').selectOption({ label: 'Montage Nord' });
    await select('Verantwortlich').selectOption({ label: 'Mira Thiel · NH-012' });
    await field('Beginn in Berlin').fill('11:00');
    await field('Dauer in Minuten').fill('60');
    await field('Zeitfenster').fill('1');
    await click('Zeiten prüfen').click();
    await dispatcher.getByRole('button', { name: /^Auswählen .*11:00 Uhr$/ }).press('Enter');
    await hr('Abwesenheit erfassen').click();
    await kind.selectOption({ label: 'Krankheit' });
    await form('Von').fill(day);
    await expect(form('Bis')).toHaveValue(day);
    await hr('Speichern').click();
    await expect(page.locator('.absence-row')).toContainText('26.10.2031 · ganztägig · Stand 1');
    await checkPlanning(page);
    const booking = dispatcher.waitForResponse(r => r.url().endsWith('/resources/book') && r.request().method() === 'POST');
    await click('Einsatz buchen').click();
    expect((await booking).status()).toBe(409);
    await click('Stand neu laden').click();
    await expect(standby).toContainText('Besetzung ungeklärt');
    await expect(standby).not.toContainText('Lückenlos');
    await expect(dispatcher.getByText(review)).toHaveCount(1);
    await expect(dispatcher.getByRole('main')).not.toContainText(/Krankheit|Historie|Mitglied/);

    await navigate(dispatcher, 'Plantafel');
    await field('Datum').fill(day);
    await click('Anzeigen').click();
    const shift = dispatcher.getByRole('button', { name: /Übergabedienst.*verschieben/ });
    const meeting = dispatcher.getByRole('button', { name: /Werkstattbesprechung.*verschieben/ });
    await expect(shift).toContainText(review);
    await expect(meeting).toContainText(review);
    await expect(dispatcher.getByRole('button', { name: /Folgedienst.*verschieben/ })).not.toContainText(review);
    await meeting.click();
    await field('Beginn in Berlin').fill('15:00');
    const move = dispatcher.waitForResponse(r => r.url().endsWith('/move') && r.request().method() === 'POST');
    await click('Verschiebung speichern').click();
    expect((await move).status()).toBe(409);
    await expect(dispatcher.locator('#board-result')).toHaveText('Aktueller Termin');
    await click('Zur Plantafel').click();
    await expect(meeting).toContainText('14:00–15:00');

    await correct.click();
    await kind.selectOption({ label: 'Berufsschule' });
    await form('Ganztägig').uncheck();
    await form('Beginn in Berlin').fill('09:15');
    await form('Ende in Berlin').fill('10:00');
    await checkPlanning(page);
    await hr('Speichern').click();
    await expect(page.locator('.absence-row')).toContainText('09:15 – 10:00 Uhr · Stand 2');
    await click('Aktualisieren').click();
    await expect(meeting).not.toContainText(review);
    await expect(shift).toContainText(review);
    await dispatcher.setViewportSize({ width: 390, height: 844 });
    await checkPlanning(dispatcher);
    await navigate(dispatcher, 'Kalender');
    await field('Ab dem').fill(day);
    await click('Zeitraum anzeigen').click();
    await click('Übergabedienst absagen').click();
    await click('Absage bestätigen').click();
    await expect(dispatcher.locator('#calendar-result')).toHaveText('Termin abgesagt');

    await navigate(dispatcher, 'Ressourcen');
    await field('Datum').fill(day);
    await field('Beginn in Berlin').fill('09:00');
    await field('Dauer in Minuten').fill('60');
    await click('Anzeigen').click();
    const helper = dispatcher.getByRole('listitem').filter({ hasText: 'Joris Brandt' });
    await expect(helper).toContainText('Belegt');
    await expect(standby).toContainText('Unbesetzt');
    await page.getByRole('button', { name: /^Widerrufen · Berufsschule/ }).click();
    await hr('Widerruf bestätigen').click();
    await page.getByText('Historie (3)').click();
    for (const text of ['Krankheit · Erfasst · Stand 1', 'Berufsschule · Korrigiert · Stand 2', 'Widerrufen · Stand 3'])
      await expect(page.locator('.absence-history')).toContainText(text);
    await expect(correct).toHaveCount(0);
    await checkPlanning(page);
    await click('Aktualisieren').click();
    await expect(helper).toContainText('Frei');
    await expect(dispatcher.getByRole('main')).not.toContainText(/Berufsschule|Krankheit|Historie/);
  } finally {
    await dispatcher.close();
  }
});
