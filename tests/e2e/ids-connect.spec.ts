import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { navigate } from './navigation';

declare const axe: typeof axeCore;

test('returns an IDS cart, checks both supplier articles and creates only demands after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const click = (name: string) => button(name).click();
  const fill = (name: string, value: string) => page.getByLabel(name, { exact: true }).fill(value);
  const combo = (name: string) => page.getByRole('combobox', { name, exact: true });
  const main = page.getByRole('main');
  await page.goto('/mandanten');
  await fill('Lokaler Zugang', readFileSync(join(directory, 'a'), 'utf8').trim());
  await click('Verbinden');
  await fill('Neuer Mandantenname', 'IDS-Übernahme');
  await click('Mandant anlegen');
  await navigate(page, 'Bestellungen');
  await expect(page.getByText('Für den Einkauf benötigen Sie die Zuordnung zu einer Gesellschaft.')).toBeVisible();
  await navigate(page, 'Unternehmensstruktur');
  await click('Neue Gesellschaft');
  await fill('Firmenname', 'Bereitschaft GmbH');
  await fill('Rechtsform', 'GmbH');
  await fill('Sitz', 'Kiel');
  await click('Gesellschaft speichern');
  await expect(page.getByRole('heading', { name: 'Bereitschaft GmbH', exact: true })).toBeVisible();
  await navigate(page, 'Lieferanten');
  await click('Lieferant anlegen');
  await fill('Lieferantennummer', 'GH');
  await fill('Firmenname', 'Küstenwerk');
  await fill('Straße und Hausnummer', 'Am Steg 5');
  await fill('Postleitzahl', '24103');
  await fill('Ort', 'Kiel');
  await click('Speichern');
  await expect(page.getByRole('heading', { name: 'Küstenwerk' })).toBeVisible();
  await navigate(page, 'Artikelstamm');
  await click('Artikel anlegen');
  await click('Hersteller anlegen');
  await fill('Herstellerkürzel', 'FE');
  await fill('Herstellername', 'Feinwerk');
  await click('Hersteller speichern');
  await click('Artikelgruppe anlegen');
  await fill('Gruppenkürzel', 'G1');
  await fill('Gruppenname', 'Ventile');
  await click('Artikelgruppe speichern');
  for (const [id, name] of [['15', 'Kupferrohr 15 mm'], ['22', 'Eckventil 22 mm']]) {
    if (id === '22') {
      await click('Zur Artikelliste');
      await click('Artikel anlegen');
      await combo('Hersteller').selectOption({ index: 1 });
      await combo('Artikelgruppe').selectOption({ index: 1 });
    }
    await fill('Interne Artikelnummer', 'V' + id);
    await fill('Artikelbezeichnung', name);
    await fill('Herstellerartikelnummer', id);
    await fill('Lieferantenkürzel', 'GH');
    await fill('Lieferantenartikelnummer', 'IDS-' + id);
    await click('Artikel speichern');
    await expect(button('Zur Artikelliste')).toBeVisible();
  }
  await navigate(page, 'Bestellungen');
  async function connect() {
    await click('IDS-Warenkorb');
    await combo('Lieferant').selectOption({ label: 'GH · Küstenwerk' });
    await click('Sitzung starten');
  }
  await connect();
  const prices = main.getByLabel('Nettopreis in EUR', { exact: true });
  await prices.last().fill('');
  await click('Warenkorb zurückgeben');
  await expect(main.getByText('Nettopreis fehlt')).toBeVisible();
  await expect(button('Bedarfe übernehmen')).toHaveCount(0);
  await click('Testdaten ändern');
  await prices.last().fill('6,30');
  await page.setViewportSize({ width: 320, height: 740 });
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await button('Warenkorb zurückgeben').press('Enter');
  const table = main.getByRole('table', { name: 'Shopartikel und Zuordnung im Artikelstamm' });
  await expect(table.getByRole('rowheader')).toHaveCount(2);
  await expect(table).toContainText('V15 · STD');
  await expect(table).toContainText('V22 · STD');
  await expect(table).toContainText('5,5 MTR');
  await expect(table).toContainText('2 PCE');
  await expect(table).toContainText('je 25 MTR');
  await expect(table).toContainText('19,24 EUR');
  await expect(table).toContainText('Bitte Längen prüfen');
  await expect(main.getByText('31,84 EUR', { exact: true })).toBeVisible();
  await expect(button('Bedarfe übernehmen')).toBeDisabled();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  const issues = await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
  })).violations.map(v => v.id));
  expect(issues).toEqual([]);
  await click('Zur Arbeitsliste');
  await expect(main.getByText('Es gibt keine offenen Bedarfe für diese Gesellschaft.')).toBeVisible();
  await connect();
  await expect(table).toContainText('19,24 EUR');
  await fill('Lagerkürzel', 'HAUPT');
  await fill('Benötigt bis', '2040-04-04');
  await main.getByRole('checkbox', { name: /Ich habe Zuordnung/ }).check();
  await click('Sitzung beenden');
  const background = (name: string) => main.getByRole('button', { name, exact: true })
    .evaluate(button => getComputedStyle(button).backgroundColor);
  expect(await background('Warenkorb verwerfen')).not.toBe(await background('Zurück zum Warenkorb'));
  await click('Zurück zum Warenkorb');
  await expect(page.getByLabel('Lagerkürzel')).toHaveValue('HAUPT');
  await click('Bedarfe übernehmen');
  for (const position of [1, 2]) {
    await expect(main.getByRole('cell', { name: new RegExp('^Lager HAUPT IDS · Pos\\. ' + position + ' vom ') })).toHaveCount(1);
  }
  await expect(main.getByText('Die erste Bestellung erscheint hier als Entwurf.')).toBeVisible();
  await expect(main.getByText(/IDS · Pos\./)).toHaveCount(2);
});
