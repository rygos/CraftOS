import { navigate } from './navigation';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;
test.describe(() => {
  test.use({ hasTouch: true });
  test('configures a company and retains a numbered document after migration', async ({ page }) => {
    const button = (name: string) => page.getByRole('button', { name, exact: true });
    const directory = process.env.CRAFTOS_E2E_ACCOUNTS!;
    await page.goto('/mandanten');
    await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
    await button('Verbinden').click();
    await page.getByLabel('Neuer Mandantenname').fill('Niederlassung Nord');
    await button('Mandant anlegen').click();
    await navigate(page, 'Unternehmensstruktur');
    await button('Neue Gesellschaft').click();
    await page.getByLabel('Firmenname').fill('Weser GmbH');
    await page.getByLabel('Rechtsform').fill('GmbH');
    await page.getByLabel('Sitz').fill('Bremen');
    await button('Gesellschaft speichern').click();
    await button('Unternehmenskonfiguration').click();
    const overview = page.getByRole('region', { name: 'Nummernkreise im Überblick' });
    await expect(overview).toContainText('Personalnummern · Mandant');
    await expect(overview).toContainText('Ausgangsrechnungen einschließlich Korrekturen');
    await expect(overview).toContainText('M36 nicht aktiv oder nicht lizenziert.');
    await expect(page.getByText('Keine Lizenz')).toBeVisible();
    await button('Nummernkreise und Rechenbelege aktivieren').click();
    await page.getByLabel('Neuer Briefkopf').fill('Weser GmbH\nBremen');
    await button('Briefkopf hinzufügen').click();
    await page.getByLabel('Präfix').fill('we');
    await page.getByRole('spinbutton', { name: 'Nächste Nummer' }).fill('120');
    await button('Nummernkreis speichern').click();
    await expect(overview).toContainText('WE-000120');
    await button('Auftragsnummernkreis öffnen').click();
    await expect(page.locator('#order-number-settings')).toBeVisible();
    const numbers = page.getByRole('region', { name: 'Auftragsnummern', exact: true });
    await expect(numbers).toContainText('AU-000001');
    let orderWrites = 0;
    page.on('request', request => {
      if (new URL(request.url()).pathname.startsWith('/api/v1/') &&
          ['POST', 'PUT', 'PATCH', 'DELETE'].includes(request.method())) orderWrites++;
    });
    const fields = ['Nummernformat', 'Mindeststellen', 'Nächster Zähler', 'Grund der Änderung']
      .map(name => numbers.getByLabel(name));
    async function snapshotFields() {
      const current: string[] = [];
      for (const field of fields) {
        await expect(field).toHaveCount(1);
        await expect(field).toBeVisible();
        current.push(await field.inputValue());
      }
      return current;
    }
    const values = await snapshotFields();
    const help = numbers.getByRole('button', { name: 'Hilfe: Auftragsnummern und eigener Nummernkreis', exact: true });
    const explanation = numbers.getByText('Auftragsnummern gelten je Gesellschaft.', { exact: false });
    await expect(help).toHaveAttribute('aria-expanded', 'false');
    await expect(explanation).toBeHidden();
    await help.focus();
    await page.keyboard.press('Enter');
    await expect(help).toHaveAttribute('aria-expanded', 'true');
    await expect(explanation).toBeVisible();
    await expect(explanation).toContainText('Bei automatischer Anlage ohne eigenen Kreis vergibt CraftOS AU-Nummern. Im Standard ist die direkte Eingabe freiwillig. Im manuellen Modus ist eine Nummer auch bei der Angebotsübernahme erforderlich.');
    await expect(explanation).toContainText('Die Vorschau reserviert keine Nummer');
    await page.keyboard.press('Escape');
    await expect(help).toBeFocused();
    await expect(explanation).toBeHidden();
    await page.setViewportSize({ width: 320, height: 720 });
    await help.tap();
    await expect(explanation).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => (await axe.run({
      runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
    })).violations.map(v => v.id))).toEqual([]);
    await help.tap();
    await expect(help).toHaveAttribute('aria-expanded', 'false');
    await expect(explanation).toBeHidden();
    expect(await snapshotFields()).toEqual(values);
    expect(orderWrites).toBe(0);
    await button('Zur Nummernkreisübersicht').click();
    await expect(page.locator('#order-number-settings')).toHaveCount(0);
    await page.getByLabel('Vorgang').fill('Arbeitsprobe');
    await page.getByLabel('Belegdatum').fill('2026-03-20');
    await page.getByLabel('Nettobetrag in Euro').fill('100,00');
    await button('Rechenbeleg erstellen').click();
    const result = page.getByRole('article', { name: 'Rechenbeleg WE-000120' });
    await expect(result).toContainText('Weser GmbH');
    await expect(result).toContainText('119,00');
    await expect(result).toContainText('Fachprüfung offen');
    await expect(page.getByRole('spinbutton', { name: 'Nächste Nummer' })).toHaveValue('121');
    await expect(overview).toContainText('WE-000121');
    await page.setViewportSize({ width: 320, height: 720 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => (await axe.run({
      runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
    })).violations.map(v => v.id))).toEqual([]);
    await button('Nummernkreise und Rechenbelege deaktivieren').click();
    await expect(result).toHaveCount(0);
    await expect(button('Rechenbeleg erstellen')).toHaveCount(0);
    await button('Nummernkreise und Rechenbelege aktivieren').click();
    await page.getByLabel('Nummernkreis auswählen').selectOption({ index: 1 });
    await button('Belege anzeigen').click();
    await expect(result).toContainText('Arbeitsprobe');
    await button('Zur Gesellschaft').click();
    await expect(page.locator('#company-profile')).toHaveText('Weser GmbH');
  });
});

test('publishes a company field and prints a branded A4 letter after migration', async ({ page }) => {
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const click = (name: string) => button(name).click();
  const fill = (name: string, value: string) => page.getByLabel(name, { exact: true }).fill(value);
  await page.goto('/mandanten');
  await fill('Lokaler Zugang', readFileSync(join(process.env.CRAFTOS_E2E_ACCOUNTS!, 'a'), 'utf8').trim());
  await click('Verbinden');
  await fill('Neuer Mandantenname', 'Bürogebäude Nord');
  await click('Mandant anlegen');
  await navigate(page, 'Unternehmensstruktur');
  await click('Neue Gesellschaft');
  await fill('Firmenname', 'Lichtwerk GmbH');
  await fill('Rechtsform', 'GmbH');
  await fill('Sitz', 'Kiel');
  await click('Gesellschaft speichern');
  await click('Unternehmenskonfiguration');
  await click('Nummernkreise und Rechenbelege aktivieren');
  await page.getByLabel('Neuer Briefkopf').fill('Lichtwerk GmbH\nAm Markt 8\n24103 Kiel');
  await click('Briefkopf hinzufügen');
  await expect(page.getByText('Briefkopf hinzugefügt.')).toBeVisible();
  await click('Zur Gesellschaft');
  await navigate(page, 'Mandanten');
  await navigate(page, 'Dokumentvorlagen');
  await click('Lichtwerk GmbH');
  await click('Vorlagenfeld anlegen');
  await fill('Feldkürzel', 'TELEFON');
  await fill('Feldbezeichnung', 'Service');
  await fill('Feldwert', 'Durchwahl 58');
  await page.getByRole('combobox', { name: 'Verwendung', exact: true }).selectOption('released');
  await click('Feld speichern');
  await expect(page.getByText('{{feld.TELEFON}}')).toBeVisible();
  await click('Vorlage erstellen');
  await fill('Vorlagenname', 'Terminbestätigung');
  await fill('Wortmarke', 'Lichtwerk');
  await page.getByRole('combobox', { name: 'Briefkopf', exact: true }).selectOption({ index: 1 });
  await page.getByRole('textbox', { name: 'Brieftext mit Platzhaltern' }).fill('{{intern}}');
  await click('Vorlage veröffentlichen');
  await expect(page.getByRole('alert')).toContainText('Platzhalter');
  await page.getByRole('textbox', { name: 'Brieftext mit Platzhaltern' }).fill('Guten Tag,\n\n{{text}}\n\nService · {{feld.TELEFON}}');
  await click('Vorlage veröffentlichen');
  await click('Brief erstellen · Terminbestätigung');
  await fill('Empfänger mit Anschrift', 'Hafenbau\nHafenweg 8\n24103 Kiel');
  await fill('Briefdatum', '2026-12-17');
  await fill('Betreff', 'Abnahme');
  await fill('Nachricht', 'Wir freuen uns auf den gemeinsamen Termin.');
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  expect(await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
  })).violations.map(v => v.id))).toEqual([]);
  const event = page.waitForEvent('download');
  await click('PDF erstellen');
  const download = await event;
  expect(download.suggestedFilename()).toBe('Brief-20261217.pdf');
  expect(readFileSync(await download.path()).subarray(0, 5).toString()).toBe('%PDF-');
  await expect(page.getByText('PDF erstellt. Download gestartet.')).toBeVisible();
});
