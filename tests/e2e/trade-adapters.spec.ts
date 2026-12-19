import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { registerValveSupplier } from './inventory-fixture';
import { navigate } from './navigation';

declare const axe: typeof axeCore;

test('imports supplier catalogs, reviews a configuration and correlates EDIFACT after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const click = (name: string) => button(name).click();
  const field = (name: string) => page.getByLabel(name, { exact: true });
  const fill = (name: string, value: string) => field(name).fill(value);
  const main = page.getByRole('main');
  await page.goto('/mandanten');
  await fill('Lokaler Zugang', readFileSync(join(directory, 'a'), 'utf8').trim());
  await click('Verbinden');
  await fill('Neuer Mandantenname', 'Lieferantendienste');
  await click('Mandant anlegen');
  await navigate(page, 'Unternehmensstruktur');
  await click('Neue Gesellschaft');
  await fill('Firmenname', 'Werft GmbH');
  await fill('Rechtsform', 'GmbH');
  await fill('Sitz', 'Kiel');
  await click('Gesellschaft speichern');
  await expect(page.getByRole('heading', { name: 'Werft GmbH', exact: true })).toBeVisible();
  await registerValveSupplier(page);
  const select = (name: string, value: string) => page.getByRole('combobox', { name, exact: true }).selectOption(value);
  await navigate(page, 'Datenaustausch');
  for (const [profile, title, number] of [['eldanorm', 'ELDANORM', 'EL-12'], ['bmecat', 'BMEcat', 'BM-210']]) {
    await select('Datenprofil', profile);
    for (const name of ['Lieferant', 'Hersteller', 'Artikelgruppe']) {
      await page.getByRole('combobox', { name, exact: true }).selectOption({ index: 1 });
    }
    const download = page.waitForEvent('download');
    await main.getByText(title + '-Beispiel laden', { exact: true }).click();
    const file = await download;
    await field(title + '-Datei').setInputFiles({
      name: file.suggestedFilename(), mimeType: 'application/octet-stream', buffer: readFileSync(await file.path())
    });
    await click('Preisliste prüfen');
    await expect(page.locator('#dn-result')).toHaveText('Übernahme prüfen');
    await expect(main).toContainText(number);
    await expect(main).toContainText(profile === 'bmecat' ? '0,48 EUR' : '01.01.2027');
    await field('Ich habe die Zuordnung und die Einkaufspreise geprüft.').check();
    await click('Import bestätigen');
    await expect(page.locator('#dn-result')).toHaveText('Preisliste übernommen');
    await click(number);
    if (profile === 'eldanorm') {
      await expect(page.locator('#article-view')).toHaveText('Druckschalter 12 V');
      await navigate(page, 'Datenaustausch');
    }
  }

  await expect(page.locator('#article-view')).toHaveText('Eckventil 1/2 Zoll');
  await click('Lieferantendienste');
  await click('Daten abrufen');
  const drawing = page.getByRole('img', { name: /Explosionszeichnung/ });
  await expect(drawing).toBeVisible();
  expect(await drawing.evaluate(el => (el as HTMLImageElement).naturalWidth)).toBeGreaterThan(0);
  await expect(main).toContainText('Dichtring');
  await page.setViewportSize({ width: 390, height: 844 });
  await page.emulateMedia({ reducedMotion: 'reduce' });
  const selectedService = main.getByRole('group', { name: 'Dienst' }).getByRole('button', { pressed: true });
  await expect(selectedService).toContainText('Open Masterdata');
  await expect(selectedService.locator('small svg')).toBeVisible();
  await select('Testfall', 'missing');
  await expect(drawing).toHaveCount(0);
  await click('Daten abrufen');
  await expect(main).toContainText('keine Zeichnung');
  await expect(button('Datenblatt speichern')).toBeVisible();
  await select('Testfall', 'unknown');
  await click('Daten abrufen');
  await expect(page.locator('#trade-error')).toHaveText('Abruf nicht möglich');
  await expect(button('Datenblatt speichern')).toHaveCount(0);

  await main.getByRole('button', { name: /xi:opd/ }).click();
  await expect(selectedService).toContainText('xi:opd');
  await expect(selectedService.locator('small svg')).toBeVisible();
  await expect(main.getByRole('button', { name: /Open Masterdata/ }).locator('small svg')).toBeHidden();
  await page.getByRole('combobox', { name: 'Variante', exact: true }).selectOption({ index: 1 });
  await click('Daten abrufen');
  await expect(page.locator('#ids-review')).toHaveText('Konfiguration prüfen');
  await expect(main.getByRole('table', { name: 'Lieferantenartikel und Zuordnung im Artikelstamm' }))
    .toContainText('16,50 EUR');
  await expect(main.locator('.trade-workspace .craft-action.primary')).toHaveText('Bedarfe übernehmen');
  await expect(button('Bedarfe übernehmen')).toBeDisabled();
  await fill('Lagerkürzel', 'HA-01');
  await fill('Benötigt bis', '2040-01-01');
  await field('Ich habe Zuordnung, Mengen und Nettopreise geprüft.').check();
  await click('Erneut prüfen');
  await expect(field('Lagerkürzel')).toHaveValue('HA-01');
  await expect(field('Benötigt bis')).toHaveValue('2040-01-01');
  await expect(field('Ich habe Zuordnung, Mengen und Nettopreise geprüft.')).not.toBeChecked();
  await expect(button('Erneut prüfen')).toBeFocused();
  await field('Ich habe Zuordnung, Mengen und Nettopreise geprüft.').check();
  await page.addScriptTag({ content: axeCore.source });
  const issues = await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
  })).violations.map(v => v.id));
  expect(issues).toEqual([]);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390);
  await click('Bedarfe übernehmen');
  await expect(page.locator('#trade-saved')).toHaveText('Bedarf übernommen');
  await click('Zum Artikel');
  await expect(button('Lieferantendienste')).toBeFocused();
  await navigate(page, 'Bestellungen');
  await expect(main).toContainText('xi:opd 1.10 · Pos. 1');
  await main.getByRole('checkbox', { name: /Eckventil/ }).check();
  await click('Bestellung vorbereiten');
  await click('Entwurf anlegen');
  await click('Bestellung freigeben');
  await fill('Freigabegrund', 'Konfiguration geprüft');
  await click('Freigabe bestätigen');
  await click('Testversand');
  await select('Nachrichtenformat', 'edi');
  await main.getByRole('checkbox', { name: /Empfänger GH/ }).check();
  await click('An Testpostfach senden');
  await expect(main).toContainText('ORDERS im Testpostfach');
  for (const scenario of ['unknown', '']) {
    await click('EDIFACT-Antwort testen');
    await select('Simulierte Antwort', scenario);
    await main.getByRole('checkbox', { name: /ORDRSP/ }).check();
    await click('Antwort abrufen');
    if (scenario) await expect(main).toContainText('Klärung erforderlich');
  }
  await expect(main).toContainText('ORDRSP verarbeitet');
  await expect(main).toContainText('ORDRSP zur Klärung');
  await expect(button('EDIFACT-Antwort testen')).toHaveCount(0);
  await main.getByText('Elektronischer Sendebeleg').click();
  await expect(main.locator('pre')).toContainText('ORDERS:D:01B:UN');
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390);
});
