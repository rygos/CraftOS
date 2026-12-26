import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { navigate } from './navigation';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const field = (page: Page, name: string) => page.getByLabel(name, { exact: true });
const choice = (page: Page, name: string) => page.getByRole('combobox', { name, exact: true });

async function connect(page: Page) {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  await page.goto('/mandanten');
  await field(page, 'Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await field(page, 'Neuer Mandantenname').fill('Katalognummern Werkstatt');
  await button(page, 'Mandant anlegen').click();
  await navigate(page, 'Artikelstamm');
}

async function audit(page: Page) {
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  const errors = await page.evaluate(async () => {
    const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
    return report.violations.map(v => v.id);
  });
  expect(errors).toEqual([]);
}

test('confirms catalog counters, retries a lost reply and continues a CSV import after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => field(page, name).fill(value);
  await connect(page);
  await click('Katalognummern');
  await expect(page.getByRole('heading', { name: 'Katalognummern', exact: true })).toBeFocused();
  for (const [label, prefix] of [['Artikelnummer', 'ART'], ['Herstellerkürzel', 'H'], ['Gruppenkürzel', 'G']]) {
    await click(label + ' einstellen');
    await choice(page, 'Vergabemodus').selectOption('automatic');
    await fill('Nummernformat', prefix + '-{NR}');
    await fill('Mindeststellen', '4');
    await fill('Gewünschter nächster Zähler', '12');
    await fill('Grund der Änderung', 'Übernahme aus dem Altsystem');
    await click('Sicheren Zähler prüfen');
    const confirm = page.getByRole('checkbox', { name: /Ich bestätige den geprüften Zählerstand 12/ });
    await expect(confirm).toBeVisible();
    await expect(button(page, 'Nummernkreis speichern')).toBeDisabled();
    if (prefix === 'ART') {
      await confirm.check();
      await fill('Gewünschter nächster Zähler', '13');
      await expect(confirm).toHaveCount(0);
      await expect(button(page, 'Nummernkreis speichern')).toBeDisabled();
      await fill('Gewünschter nächster Zähler', '12');
      await click('Sicheren Zähler prüfen');
      await expect(confirm).not.toBeChecked();
      await audit(page);
    }
    await confirm.check();
    await click('Nummernkreis speichern');
    await expect(page.getByText('Beispiel ' + prefix + '-0012', { exact: false })).toBeVisible();
  }
  await audit(page);
  await click('Zur Artikelliste');
  await expect(button(page, 'Katalognummern')).toBeFocused();
  await click('Artikel anlegen');
  await expect(field(page, 'Interne Artikelnummer')).toHaveCount(0);
  await click('Hersteller anlegen');
  await expect(field(page, 'Herstellerkürzel')).toHaveCount(0);
  await fill('Herstellername', 'Gießerei');
  await click('Hersteller speichern');
  await expect(choice(page, 'Hersteller').locator('option:checked')).toHaveText('H-0012 · Gießerei');
  await click('Artikelgruppe anlegen');
  await expect(field(page, 'Gruppenkürzel')).toHaveCount(0);
  await fill('Gruppenname', 'Anschlüsse');
  await click('Artikelgruppe speichern');
  await expect(choice(page, 'Artikelgruppe').locator('option:checked')).toHaveText('G-0012 · Anschlüsse');
  await fill('Artikelbezeichnung', 'Gewindemuffe');
  await fill('Herstellerartikelnummer', 'ART-3000');
  await fill('Lieferantenkürzel', 'GH');
  await fill('Lieferantenartikelnummer', 'ART-4000');
  await audit(page);
  let requestId: string | undefined;
  let created: string | undefined;
  await page.route('**/catalog/products', async route => {
    requestId = route.request().postDataJSON().requestId;
    const result = await route.fetch();
    expect(result.status()).toBe(200);
    created = (await result.json()).product.id;
    await route.abort('failed');
  }, { times: 1 });
  await click('Artikel speichern');
  await expect(page.getByRole('alert')).toBeVisible();
  expect(requestId).toBeTruthy();
  const replay = page.waitForResponse('**/catalog/products');
  await click('Artikel speichern');
  const response = await replay;
  expect(response.request().postDataJSON().requestId).toEqual(requestId);
  expect((await response.json()).product.id).toEqual(created);
  await expect(page.getByText('ART-0012', { exact: true })).toBeVisible();
  await navigate(page, 'Datenaustausch');
  await choice(page, 'Datenprofil').selectOption('catalog');
  await field(page, 'Importdatei').setInputFiles({
    name: 'bestand.csv', mimeType: 'text/csv',
    buffer: Buffer.from('Nummer;Name;Hersteller;Herstellername;Herstellerartikel;Gruppe;Gruppenname\r\n' +
      'ART-0051;Bogen;H-0070;Metallwerke;EX-5;G-0080;Bögen\r\n')
  });
  await click('Vorschau prüfen');
  const counters = page.getByRole('region', { name: 'Katalognummern nach der Übernahme' });
  await expect(counters).toContainText('13 → 52');
  await expect(counters).toContainText('13 → 71');
  await expect(counters).toContainText('13 → 81');
  await expect(button(page, 'Import bestätigen')).toBeDisabled();
  await audit(page);
  await page.getByRole('checkbox', { name: /sowie die Katalogzähler/ }).check();
  await click('Import bestätigen');
  await expect(page.getByRole('heading', { name: 'Übernahme abgeschlossen' })).toBeVisible();
  await expect(counters).toContainText('Zähler bei der Übernahme');
  await navigate(page, 'Artikelstamm');
  await click('Katalognummern');
  await expect(page.getByText(/Beispiel ART-0052/)).toBeVisible();
  await expect(page.getByText(/Beispiel H-0071/)).toBeVisible();
  await expect(page.getByText(/Beispiel G-0081/)).toBeVisible();
  await click('Artikelnummer einstellen');
  await fill('Gewünschter nächster Zähler', '1');
  await click('Sicheren Zähler prüfen');
  await expect(page.getByText(/Der gewünschte Wert liegt darunter/)).toBeVisible();
  await expect(button(page, 'Nummernkreis speichern')).toBeDisabled();
  await choice(page, 'Vergabemodus').selectOption('manual');
  await fill('Gewünschter nächster Zähler', '');
  await fill('Grund der Änderung', 'Manuell weiterarbeiten');
  await click('Sicheren Zähler prüfen');
  await page.getByRole('checkbox', { name: /Ich bestätige den geprüften Zählerstand 52/ }).check();
  await click('Nummernkreis speichern');
  await click('Zur Artikelliste');
  await click('Artikel anlegen');
  await expect(field(page, 'Interne Artikelnummer')).toHaveAttribute('required', '');
});

test('refreshes inline catalog examples and blocks a second exhausted entry after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => field(page, name).fill(value);
  await connect(page);
  await click('Katalognummern');
  const prefix = 'H'.repeat(36);
  for (const [label, pattern, first] of [
    ['Herstellerkürzel', prefix + '{NR}', '999999999999'], ['Gruppenkürzel', 'G/{NR}', '98']
  ]) {
    await click(label + ' einstellen');
    await choice(page, 'Vergabemodus').selectOption('automatic');
    await fill('Nummernformat', pattern);
    await fill('Mindeststellen', '2');
    await fill('Gewünschter nächster Zähler', first);
    await fill('Grund der Änderung', 'Übernahme');
    await click('Sicheren Zähler prüfen');
    await page.getByRole('checkbox', { name: /Ich bestätige den geprüften Zählerstand/ }).check();
    if (label === 'Herstellerkürzel') await audit(page);
    await click('Nummernkreis speichern');
  }
  await expect(page.getByText('Beispiel ' + prefix + '999999999999', { exact: false })).toBeVisible();
  await audit(page);
  await click('Zur Artikelliste');
  await click('Artikel anlegen');
  await click('Hersteller anlegen');
  await fill('Herstellername', 'Letzter Hersteller');
  await click('Hersteller speichern');
  await expect(choice(page, 'Hersteller').locator('option:checked')).toContainText('Letzter Hersteller');
  await click('Hersteller anlegen');
  await expect(page.getByText(/Nummernkreis erschöpft/)).toBeVisible();
  await expect(button(page, 'Hersteller speichern')).toBeDisabled();
  await click('Eingabe schließen');
  await click('Artikelgruppe anlegen');
  await expect(page.getByText('G/98', { exact: true })).toBeVisible();
  await fill('Gruppenname', 'Erste Gruppe');
  await click('Artikelgruppe speichern');
  await expect(choice(page, 'Artikelgruppe').locator('option:checked')).toHaveText('G/98 · Erste Gruppe');
  await click('Artikelgruppe anlegen');
  await expect(page.getByText('G/99', { exact: true })).toBeVisible();
  await expect(field(page, 'Interne Artikelnummer')).toHaveAttribute('required', '');
  await audit(page);
});

test('confirms the original DATANORM numbers with an active article series after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => field(page, name).fill(value);
  await connect(page);
  await click('Katalognummern');
  await click('Artikelnummer einstellen');
  await choice(page, 'Vergabemodus').selectOption('automatic');
  await fill('Nummernformat', 'DN-{NR}');
  await fill('Mindeststellen', '3');
  await fill('Grund der Änderung', 'Preisliste übernehmen');
  await click('Sicheren Zähler prüfen');
  await page.getByRole('checkbox', { name: /Ich bestätige den geprüften Zählerstand 1 / }).check();
  await click('Nummernkreis speichern');
  await click('Zur Artikelliste');
  await click('Artikel anlegen');
  await click('Hersteller anlegen');
  await fill('Herstellerkürzel', 'FE');
  await fill('Herstellername', 'Feinwerk');
  await click('Hersteller speichern');
  await click('Artikelgruppe anlegen');
  await fill('Gruppenkürzel', 'G1');
  await fill('Gruppenname', 'Installation');
  await click('Artikelgruppe speichern');
  await expect(choice(page, 'Artikelgruppe').locator('option:checked')).toContainText('Installation');
  await navigate(page, 'Lieferanten');
  await click('Lieferant anlegen');
  await fill('Lieferantennummer', 'WH-22');
  await fill('Firmenname', 'Werkhaus');
  await fill('Straße und Hausnummer', 'Am Steg 5');
  await fill('Postleitzahl', '24103');
  await fill('Ort', 'Kiel');
  await click('Speichern');
  await expect(page.getByRole('heading', { name: 'Werkhaus' })).toBeVisible();
  await navigate(page, 'Datenaustausch');
  await choice(page, 'Datenprofil').selectOption('datanorm');
  for (const name of ['Lieferant', 'Hersteller', 'Artikelgruppe']) await choice(page, name).selectOption({ index: 1 });
  await fill('Preise gültig ab', '2026-12-18');
  const download = page.waitForEvent('download');
  await page.getByRole('link', { name: 'Beispiel 5 laden' }).click();
  await field(page, 'DATANORM-Datei').setInputFiles({
    name: 'DATANORM.001', mimeType: 'application/octet-stream', buffer: readFileSync(await (await download).path())
  });
  await click('Preisliste prüfen');
  await click('Rabatte eintragen');
  await fill('Listenrabatt in %', '10');
  await field(page, 'Listenrabatt in %').press('Enter');
  const proposal = page.getByRole('region', { name: 'Katalognummern nach der Übernahme' });
  await expect(proposal).toContainText('1 → 504');
  await expect(button(page, 'Import bestätigen')).toBeDisabled();
  await audit(page);
  await page.getByRole('checkbox', { name: /sowie den Artikelzähler/ }).check();
  await click('Import bestätigen');
  await expect(page.locator('#dn-result')).toHaveText('Preisliste übernommen');
  await expect(proposal).toContainText('Zähler bei der Übernahme');
  await click('DN-502');
  await expect(page.locator('#article-view')).toHaveText('Pressbogen 90 Grad');
  await click('Zur Artikelliste');
  await click('Katalognummern');
  await expect(page.getByText(/Beispiel DN-504/)).toBeVisible();
});
