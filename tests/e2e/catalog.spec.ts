import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const field = (page: Page, name: string) => page.getByLabel(name, { exact: true });

async function connect(page: Page) {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  await page.goto('/mandanten');
  await field(page, 'Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await field(page, 'Neuer Mandantenname').fill('Material');
  await button(page, 'Mandant anlegen').click();
}

async function article(page: Page) {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => field(page, name).fill(value);
  await click('Artikelstamm');
  await click('Artikel anlegen');
  await click('Hersteller anlegen');
  await fill('Herstellerkürzel', 'FE');
  await fill('Herstellername', 'Feinwerk');
  await click('Hersteller speichern');
  await click('Artikelgruppe anlegen');
  await fill('Gruppenkürzel', 'G1');
  await fill('Gruppenname', 'Ventile');
  await click('Artikelgruppe speichern');
  await click('Merkmal anlegen');
  await fill('Merkmalkürzel', 'DB');
  await fill('Merkmalname', 'Druck');
  await page.getByRole('combobox', { name: 'Datentyp', exact: true }).selectOption('decimal');
  await click('Merkmal speichern');
  await fill('Druck (Dezimalzahl)', '2,5');
  await fill('Interne Artikelnummer', 'V1');
  await fill('Artikelbezeichnung', 'Eckventil');
  await fill('Herstellerartikelnummer', '001');
  await fill('Lieferantenkürzel', 'GH');
  await fill('Lieferantenartikelnummer', '0017');
  await click('Artikel speichern');
  await expect(page.getByText('2,5', { exact: true })).toBeVisible();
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

test('resolves external numbers, approves variants and downloads the matching image after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  await connect(page);
  await article(page);
  await click('Zur Artikelliste');
  await page.getByRole('combobox', { name: 'Suche über', exact: true }).selectOption('supplier');
  await field(page, 'Lieferantenkürzel').fill('gh');
  await field(page, 'Artikelnummer').fill('0017');
  await click('Artikel suchen');
  await field(page, 'Variantenkürzel').fill('XL');
  await field(page, 'Variantenname').fill('Lang');
  await click('Variante hinzufügen');
  await expect(button(page, 'XL · Lang')).toBeVisible();
  await click('STD · Standard');
  await field(page, 'Interne Zielnummer').fill('V1');
  await click('Ziel suchen');
  await page.getByRole('combobox', { name: 'V1 · Eckventil', exact: true }).selectOption({ label: 'XL · Lang' });
  await click('Verknüpfung freigeben');
  await click('Ersatz ermitteln');
  await expect(page.getByText('Aktuellen Ersatz ermittelt.')).toBeVisible();
  await click('Bilder und Datenblätter');
  const bytes = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 10;
    return canvas.toDataURL('image/png').split(',')[1];
  });
  await field(page, 'Datei auswählen').setInputFiles({ name: 'Artikel.png', mimeType: 'image/png', buffer: Buffer.from(bytes, 'base64') });
  await field(page, 'Quelle und Nutzungsrecht').fill('Eigene Testgrafik');
  await click('Datei hinzufügen');
  await click('Bild anzeigen');
  const img = page.getByRole('img', { name: 'Artikelbild Artikel.png' });
  await expect(img).toBeVisible();
  await expect.poll(() => img.evaluate(node => (node as HTMLImageElement).naturalWidth)).toBe(10);
  const started = page.waitForEvent('download');
  await click('Herunterladen');
  const file = await started;
  expect(file.suggestedFilename()).toBe('Artikel.png');
  expect(readFileSync(await file.path()).toString('base64')).toBe(bytes);
  await audit(page);
  await click('Zurückziehen');
  await click('Rücknahme bestätigen');
  await expect(img).toHaveCount(0);
  await expect(page.getByText('Für diese Variante sind keine Dateien hinterlegt.')).toBeVisible();
});

test('scans a serialized spare into the selected customer equipment after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => field(page, name).fill(value);
  await connect(page);
  await click('Kundenstamm');
  await click('Kunde anlegen');
  await fill('Kundennummer', 'K7');
  await fill('Kundenname', 'Technik');
  await click('Kunde speichern');
  await click('Immobilien');
  await click('Immobilie anlegen');
  await fill('Objektnummer', 'P3');
  await fill('Objektname', 'Halle');
  await click('Immobilie speichern');
  await expect(page.getByRole('heading', { name: 'Halle', exact: true })).toBeVisible();
  await click('Zur Mandantenverwaltung');
  await article(page);
  await click('STD · Standard');
  await click('Codes und Chargen');
  await fill('Barcode', '000780');
  await fill('QR-Inhalt', 'V1:A785');
  await fill('Charge', '2026-X');
  await fill('Seriennummer', '0015');
  await click('Codes zuordnen');
  await expect(page.getByText('QR · V1:A785')).toBeVisible();
  await click('Zur Artikelliste');
  await page.getByRole('combobox', { name: 'Suche über', exact: true }).selectOption('barcode');
  await fill('Code scannen', '000780');
  await field(page, 'Code scannen').press('Enter');
  await expect(page.getByText(/Erkannt · 000780/)).toBeVisible();
  await click('Anlagen und Ersatzteile');
  await click('Anlage anlegen');
  await fill('Kundenname oder Nummer', 'K7');
  await click('Kunden suchen');
  await page.getByRole('combobox', { name: 'Kunde', exact: true }).selectOption({ label: 'K7 · Technik' });
  await page.getByRole('combobox', { name: 'Immobilie', exact: true }).selectOption({ label: 'P3 · Halle' });
  await fill('Anlagennummer', 'H1');
  await fill('Anlagenname', 'Heizkreis');
  await click('Anlage speichern');
  await fill('Positionsnummer', 'P01');
  await fill('Positionsname', 'Zulauf');
  await click('Position für V1 · STD anlegen');
  await page.getByRole('combobox', { name: 'Codeart', exact: true }).selectOption('qr');
  await fill('Etikett scannen', 'FEHLT');
  await click('Ersatzteil zuordnen');
  await expect(page.getByRole('alert')).toContainText('Kein Treffer');
  await expect(field(page, 'Etikett scannen')).toHaveValue('FEHLT');
  await expect(page.getByText('Offen', { exact: true })).toBeVisible();
  await fill('Etikett scannen', 'V1:A785');
  await field(page, 'Etikett scannen').press('Enter');
  await expect(page.getByText('Ersatzteil zugeordnet.')).toBeVisible();
  await expect(page.locator('#article-assets').locator('..').locator('dd').last()).toHaveText('Charge 2026-X · Serie 0015');
  await audit(page);
});
