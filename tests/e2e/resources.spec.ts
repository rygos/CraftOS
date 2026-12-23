import { expect, test, type Page, type Request } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';
import { navigate } from './navigation';

test.use({ hasTouch: true });

async function checkHelp(page: Page, topic: string, phrase: string, touch = false, audit = false) {
  const writes: string[] = [];
  const track = (request: Request) => {
    if (request.method() !== 'GET' && new URL(request.url()).pathname.startsWith('/api/v1/')) writes.push(request.method());
  };
  page.on('request', track);
  try {
    const trigger = page.getByRole('button', { name: 'Hilfe: ' + topic, exact: true });
    const detail = trigger.locator('..').locator('.context-help-content');
    await expect(trigger).toHaveAttribute('aria-expanded', 'false');
    await expect(detail).toBeHidden();
    if (touch) await trigger.tap();
    else { await trigger.focus(); await trigger.press('Enter'); }
    await expect(trigger).toHaveAttribute('aria-expanded', 'true');
    await expect(detail).toBeVisible();
    await expect(detail).toContainText(phrase);
    if (audit) await checkPlanning(page);
    if (touch) await trigger.tap();
    else { await trigger.press('Escape'); await expect(trigger).toBeFocused(); }
    await expect(trigger).toHaveAttribute('aria-expanded', 'false');
    await expect(detail).toBeHidden();
    expect(writes).toEqual([]);
  } finally { page.off('request', track); }
}

test('proposes work, confirms one shared vehicle and checks team capacity on a phone after migration', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 980 });
  const button = await openPlanning(page, 'Ressourcen · Hafenbau', 'Ressourcen');
  const field = (name: string) => page.getByLabel(name, { exact: true });
  const choice = (name: string) => page.getByRole('combobox', { name, exact: true });
  await choice('Gesellschaft').selectOption({ label: 'Nordhafen Gebäudetechnik' });
  await expect(page.locator('#resource-window')).toBeFocused();
  await field('Datum').fill('2031-08-06');
  await button('Anzeigen').click();
  await expect(page.locator('.panel-identity').first()).toContainText('2031');
  const platform = page.locator('li.resource-item').filter({ hasText: 'Hubsteiger L32' });
  await expect(platform).toContainText('1 von 1 frei');
  await checkHelp(page, 'Auslastung richtig lesen', 'Beides prüft nur den Stand und bucht nichts.', false, true);
  await expect(field('Datum')).toHaveValue('2031-08-06');
  await field('Ressourcen suchen').fill('Fuhrpark');
  await expect(page.locator('li.resource-item')).toHaveCount(1);
  await button('Suche löschen').click();
  await checkPlanning(page);
  // Help alone must neither create a resource nor save a weather report.
  await button('Ressource anlegen').click();
  await field('Bezeichnung').fill('Nur Eingabe');
  await page.setViewportSize({ width: 390, height: 844 });
  await checkHelp(page, 'Bestandsmenge einer Ressource', 'jedes Fahrzeug als eigene Ressource', true, true);
  await checkHelp(page, 'Gemeinsame Bestände', 'keine zusätzlichen Zugriffsrechte', true);
  await expect(field('Bezeichnung')).toHaveValue('Nur Eingabe');
  await button('Abbrechen').click();
  await expect(page.getByText('Nur Eingabe', { exact: true })).toHaveCount(0);
  await button('Testwetter eintragen').click();
  await checkHelp(page, 'Gültigkeit von Testberichten', 'Wetterunabhängige Einsätze brauchen keine Testwetterdaten.', true, true);
  await button('Abbrechen').click();
  await page.setViewportSize({ width: 1440, height: 980 });
  await button('Einsatz planen').click();
  await field('Einsatz').fill('Beleuchtung wechseln');
  await choice('Team').selectOption({ label: 'Montage Nord' });
  await choice('Verantwortlich').selectOption({ label: 'Mira Thiel · NH-012' });
  await choice('Einsatzort').selectOption({ label: 'Hamburg' });
  await page.getByLabel(/^Hubsteiger L32/).fill('1');
  await page.getByLabel(/^Bohrhammer/).fill('2');
  await page.getByLabel(/^Montageplatz/).fill('1');
  await choice('Wetter').selectOption('dry');
  await page.setViewportSize({ width: 390, height: 844 });
  await checkHelp(page, 'Besetzung einer Buchung', 'alle aktiven Mitglieder reserviert', true);
  await checkHelp(page, 'Abstände zwischen Vorschlägen', '08:00, 09:00 und 10:00', true);
  await checkHelp(page, 'Ressourcenbedarf pro Einsatz', '0 bedeutet kein Bedarf.', true);
  await checkHelp(page, 'Optionale Prüfkriterien', 'für die gesamte Dauer gelten', true, true);
  await expect(field('Einsatz')).toHaveValue('Beleuchtung wechseln');
  await expect(page.getByLabel(/^Bohrhammer/)).toHaveValue('2');
  await expect(choice('Wetter')).toHaveValue('dry');
  await page.setViewportSize({ width: 1440, height: 980 });
  await button('Zeiten prüfen').click();
  await expect(page.locator('#work-proposals')).toBeFocused();
  await expect(page.getByText('Kein passendes Zeitfenster.', { exact: false })).toBeVisible();
  await expect(page.getByText('Wetter unbekannt', { exact: true })).toHaveCount(4);
  await button('Eingaben prüfen').click();
  await expect(field('Einsatz')).toHaveValue('Beleuchtung wechseln');
  await choice('Wetter').selectOption('any');
  await checkPlanning(page);
  await button('Zeiten prüfen').click();
  const pick = page.getByRole('button', { name: /^Auswählen .*09:00 Uhr$/ });
  await expect(pick).toBeVisible();
  await page.setViewportSize({ width: 390, height: 844 });
  await pick.focus();
  await pick.press('Enter');
  await expect(page.locator('#work-confirm')).toBeFocused();
  await expect(page.getByRole('main')).toContainText('2 × Bohrhammer');
  await checkPlanning(page);
  await button('Einsatz buchen').click();
  await expect(page.locator('#resource-result')).toHaveText('Einsatz gebucht');
  await button('Auslastung öffnen').click();
  await expect(platform).toContainText('0 von 1 frei');
  await expect(page.locator('li.resource-item').filter({ hasText: 'Bohrhammer' })).toContainText('1 von 3 frei');
  await expect(page.getByRole('region', { name: 'Personal', exact: true })).toContainText('1 von 3 frei');
  await expect(page.getByRole('main')).toContainText('Beleuchtung wechseln');
  await checkPlanning(page);
  await choice('Gesellschaft').selectOption({ label: 'Elbe Fuhrpark' });
  await expect(page.locator('.panel-identity').first()).toContainText('Elbe Fuhrpark');
  await expect(platform).toContainText('0 von 1 frei');
  await expect(page.getByRole('main')).not.toContainText('Mira Thiel');
  await expect(page.getByRole('main')).not.toContainText('Beleuchtung wechseln');
});

test('shows Saturday duty handover, a gap after moving and cancellation after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Ressourcen · Hafenbau', 'Ressourcen');
  const field = (name: string) => page.getByLabel(name, { exact: true });
  const choice = (name: string) => page.getByRole('combobox', { name, exact: true });
  const company = () => choice('Gesellschaft').selectOption({ label: 'Nordhafen Gebäudetechnik' });
  const day = '2031-04-19';
  const coverage = page.getByRole('region', { name: 'Dienstabdeckung' });
  const standby = coverage.getByRole('listitem').filter({ hasText: 'Bereitschaft' });
  const window = async () => {
    await company();
    await field('Datum').fill(day);
    await field('Beginn in Berlin').fill('04:00');
    await field('Dauer in Minuten').fill('240');
    await button('Anzeigen').click();
    await expect(coverage).toContainText('04:00 Uhr · 240 Min.');
  };

  // The migrated resource fixture leaves the first team until 06:00 and another duty type at 06:00.
  await window();
  await expect(standby).toContainText('06:00–08:00');
  await button('Einsatz planen').click();
  await field('Einsatz').fill('Wochenendablösung');
  await choice('Diensttyp').selectOption({ label: 'Bereitschaft' });
  await choice('Verantwortlich').selectOption({ label: 'Alva Hansen · NH-031' });
  await field('Beginn in Berlin').fill('06:00');
  await field('Dauer in Minuten').fill('120');
  await button('Zeiten prüfen').click();
  await page.getByRole('button', { name: /^Auswählen .*06:00 Uhr$/ }).click();
  await expect(page.getByText('Diensttyp · Bereitschaft')).toBeVisible();
  await button('Einsatz buchen').click();
  await button('Auslastung öffnen').click();
  await field('Beginn in Berlin').fill('04:00');
  await field('Dauer in Minuten').fill('240');
  await button('Anzeigen').click();
  await expect(coverage).toContainText('04:00 Uhr · 240 Min.');
  await expect(standby).toContainText('Lückenlos');

  await navigate(page, 'Plantafel');
  await company();
  await field('Datum').fill(day);
  await button('Anzeigen').click();
  const teamBlock = page.locator(`[data-placement="${day}"] div.board-block`).filter({ hasText: 'Joris Brandt' });
  await expect(teamBlock).toHaveCSS('position', 'static');
  await page.getByRole('button', { name: /Wochenendablösung.*verschieben/ }).click();
  await field('Beginn in Berlin').fill('07:00');
  await button('Verschiebung speichern').click();
  await expect(page.locator('#board-result')).toHaveText('Termin verschoben');
  await navigate(page, 'Ressourcen');
  await window();
  await expect(standby).toContainText('06:00–07:00');
  await expect(standby).toContainText('Unbesetzt');
  const replacement = page.getByRole('listitem').filter({ hasText: 'Wochenendablösung' });
  await expect(replacement).toContainText('Bereitschaft');
  await expect(replacement).toContainText('Alva Hansen');
  await page.setViewportSize({ width: 390, height: 844 });
  await checkHelp(page, 'Abdeckung und Prüfbedarf', 'Unbesetzt ist eine tatsächliche Lücke', true, true);
  await expect(standby).toContainText('Unbesetzt');
  await checkPlanning(page);

  await navigate(page, 'Kalender');
  await company();
  await field('Ab dem').fill(day);
  await button('Zeitraum anzeigen').click();
  await button('Wochenendablösung absagen').click();
  await button('Absage bestätigen').click();
  await expect(page.locator('#calendar-result')).toHaveText('Termin abgesagt');
  await navigate(page, 'Ressourcen');
  await window();
  await expect(standby).toContainText('06:00–08:00');
  await expect(replacement).toHaveCount(0);
});

test('shows the two staffed teams at a Saturday handover after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Bereitschaft · Teamwechsel', 'Ressourcen');
  const field = (name: string) => page.getByLabel(name, { exact: true });
  const coverage = page.getByRole('region', { name: 'Dienstabdeckung' });
  const standby = coverage.getByRole('listitem').filter({ hasText: 'Bereitschaft' });
  const jobs = page.getByRole('region', { name: 'Einsätze im Zeitfenster' }).getByRole('listitem');
  const show = async (at: string, minutes: string) => {
    await field('Datum').fill('2031-04-19');
    await field('Beginn in Berlin').fill(at);
    await field('Dauer in Minuten').fill(minutes);
    await button('Anzeigen').click();
    await expect(coverage).toContainText(at + ' Uhr · ' + minutes + ' Min.');
  };

  await show('04:00', '240');
  await expect(standby).toContainText('Lückenlos');
  await expect(jobs).toHaveCount(2);
  await expect(jobs.filter({ hasText: '04:00–06:00' })).toContainText('Mira Thiel · Montage Nord');
  await expect(jobs.filter({ hasText: '06:00–08:00' })).toContainText('Kim Beispiel · Montage Süd');
  await show('08:00', '120');
  await expect(standby).toContainText('Unbesetzt');
  await expect(standby).toContainText('08:00–10:00');
  await expect(jobs).toHaveCount(0);
});
