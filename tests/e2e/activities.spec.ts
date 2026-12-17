import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { randomBytes } from 'node:crypto';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const input = (page: Page, name: string) => page.getByLabel(name, { exact: true });

async function connect(page: Page) {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  await page.goto('/mandanten');
  await input(page, 'Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await expect(page.getByTestId('account-id')).toBeVisible();
}

async function start(page: Page, name: string) {
  await input(page, 'Neuer Mandantenname').fill('Vertrieb ' + name);
  await button(page, 'Mandant anlegen').click();
  const tenant = await page.getByTestId('tenant-id').innerText();
  await button(page, 'Unternehmensstruktur').click();
  await button(page, 'Neue Gesellschaft').click();
  await input(page, 'Firmenname').fill('Lichtwerk');
  await input(page, 'Rechtsform').fill('KG');
  await input(page, 'Sitz').fill('Flensburg');
  await button(page, 'Gesellschaft speichern').click();
  await expect(page.getByRole('heading', { name: 'Lichtwerk', exact: true })).toBeVisible();
  await button(page, 'Zur Mandantenverwaltung').click();
  await button(page, 'Kundenstamm').click();
  await button(page, 'Kunde anlegen').click();
  await input(page, 'Kundennummer').fill('K-10');
  await input(page, 'Kundenname').fill(name);
  await page.getByRole('combobox', { name: 'Kundenart', exact: true }).selectOption('prospect');
  await button(page, 'Kunde speichern').click();
  await button(page, 'Aktivitäten und Vertrieb').click();
  await expect(page.locator('#activity-history')).toBeVisible();
  return tenant;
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

test('opens a message and qualifies a lead with private notes and dated terms after migration', async ({ page }) => {
  await connect(page);
  await start(page, 'Werft');
  await button(page, 'Nachricht dokumentieren').click();
  await page.getByRole('combobox', { name: 'Geltungsbereich' }).selectOption({ label: 'Lichtwerk' });
  await input(page, 'Betreff').fill('Anlieferung');
  await input(page, 'Nachrichteninhalt').fill('Zufahrt über den Hof');
  await button(page, 'Nachricht speichern').click();
  await button(page, 'Anlieferung').click();
  await expect(page.getByText('Zufahrt über den Hof')).toBeVisible();
  await button(page, 'Zur Historie').click();
  await button(page, 'Notizen').click();
  await input(page, 'Gesprächsnotiz').fill('Rückruf am Freitag');
  await button(page, 'Notiz speichern').click();
  await expect(page.getByText('Rückruf am Freitag')).toBeVisible();
  await button(page, 'Historie').click();
  await button(page, 'Private Notiz').click();
  await expect(page.getByText('Rückruf am Freitag')).toBeVisible();

  await button(page, 'Pipeline').click();
  await button(page, 'Verkaufschance anlegen').click();
  await input(page, 'Vorhaben').fill('Solardach');
  await input(page, 'Wiedervorlage').fill('2026-03-15');
  await button(page, 'Verkaufschance speichern').click();
  await button(page, 'Bearbeiten: Solardach').click();
  await input(page, 'Qualifizierung').fill('Angebot angefragt');
  await button(page, 'Verkaufschance speichern').click();
  await input(page, 'Fällig bis einschließlich').fill('2026-03-15');
  await button(page, 'Wiedervorlagen suchen').click();
  await expect(page.getByText('Qualifiziert · Wiedervorlage am 15.03.2026')).toBeVisible();
  await button(page, 'Konditionen').click();
  await button(page, 'Gruppe anlegen').click();
  await input(page, 'Gruppenkürzel').fill('B');
  await input(page, 'Gruppenname').fill('Bestandskunden');
  await button(page, 'Speichern').click();
  await button(page, 'Gruppe zuordnen').click();
  await page.getByRole('combobox', { name: 'Kundengruppe' }).selectOption({ label: 'Bestandskunden · B' });
  await input(page, 'Gültig ab').fill('2026-03-01');
  await button(page, 'Speichern').click();
  await button(page, 'Kondition anlegen').click();
  await page.getByRole('combobox', { name: 'Kondition für' }).selectOption({ label: 'Bestandskunden · B' });
  await input(page, 'Gültig ab').fill('2026-03-01');
  await input(page, 'Leistungscode').fill('LAB');
  await input(page, 'Einzelpreis').fill('42,70');
  await input(page, 'Rabatt in Prozent').fill('7,5');
  await button(page, 'Speichern').click();
  await expect(page.locator('#sales-terms')).toBeVisible();
  await input(page, 'Leistungscode').fill('LAB');
  await input(page, 'Stichtag').fill('2026-04-10');
  await button(page, 'Preis prüfen').click();
  await expect(page.getByText('42,7000 EUR · 7,5 % Rabatt', { exact: true })).toBeVisible();
  await audit(page);
  await button(page, 'Abmelden').click();
  await expect(page.getByText('Bestandskunden', { exact: true })).toHaveCount(0);
});

test('accepts a portal review on one released order and returns it to CRM after migration', async ({ page, browser }) => {
  const customer = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    await connect(page);
    const handle = 'feedback.' + randomBytes(5).toString('hex');
    await button(page, 'Mein Profil').click();
    await button(page, 'Benutzerverwaltung').click();
    await button(page, 'Neuer Benutzer').click();
    await input(page, 'Benutzername').fill(handle);
    await input(page, 'Anzeigename').fill('Portal');
    await button(page, 'Benutzer speichern').click();
    await button(page, handle + ' aktivieren').click();
    const code = await input(page, 'Einmalcode').inputValue();
    await button(page, 'Anzeige schließen').click();
    await button(page, 'Abmelden').click();
    await customer.goto('/mandanten');
    await button(customer, 'Konto aktivieren').click();
    await input(customer, 'Aktivierungscode').fill(code);
    await input(customer, 'Neues Passwort').fill(randomBytes(28).toString('base64url'));
    await input(customer, 'Gerätename').fill('Mobilgerät');
    await button(customer, 'Aktivieren und anmelden').click();
    const person = await customer.getByTestId('account-id').innerText();
    await connect(page);
    const tenant = await start(page, 'Hofbau');
    await button(page, 'Auftrag erfassen').click();
    await page.getByRole('combobox', { name: 'Geltungsbereich' }).selectOption({ label: 'Lichtwerk' });
    await input(page, 'Auftragsnummer').fill('A-42');
    await input(page, 'Auftragstitel').fill('Neue Leitungen');
    await button(page, 'Auftrag speichern').click();
    await button(page, 'A-42 · Neue Leitungen').click();
    await input(page, 'Konto-ID des Kunden').fill(person);
    await input(page, 'Bezeichnung im Portal').fill('Anschluss im Haus');
    await button(page, 'Vorgang freigeben').click();
    await expect(page.getByText('Anschluss im Haus', { exact: true })).toBeVisible();
    await input(customer, 'Mandanten-ID des Betriebs').fill(tenant);
    await button(customer, 'Meine Vorgänge anzeigen').click();
    await button(customer, 'Bewerten: Anschluss im Haus').click();
    await expect(customer.getByText(/Neue Leitungen/)).toHaveCount(0);
    await customer.getByRole('combobox', { name: 'Zufriedenheit' }).selectOption('5');
    await input(customer, 'Kommentar (optional)').fill('Alles sauber');
    await audit(customer);
    await button(customer, 'Bewertung abgeben').click();
    await expect(customer.getByText('Bewertung abgegeben', { exact: true })).toBeVisible();
    await button(page, 'Bewertungen').click();
    await expect(page.getByText('Alles sauber', { exact: true })).toBeVisible();
    await button(page, 'Auftrag anzeigen für Bewertung 1').click();
    await expect(page.getByText('Auftrag A-42 · Neue Leitungen')).toBeVisible();
    await audit(page);
    await button(customer, 'Abmelden').click();
  } finally { await customer.close(); }
});

test('links a scanned document to automatic folders and schedules one review after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  await connect(page);
  await start(page, 'Baukontor');
  await click('Zur Mandantenverwaltung');
  await click('Dokumentablage');
  await click('Mappe auswählen');
  await fill('Kundenname oder Nummer', 'K-10');
  await click('Kunden suchen');
  await click('K-10 · Baukontor');
  await click('Projekt anlegen');
  await fill('Projektnummer', 'P-18');
  await fill('Projektname', 'Sanierung');
  await click('Projekt speichern');
  await expect(page.getByText('Projekt angelegt.')).toBeVisible();
  await click('Mappe öffnen');
  await click('Dokument ablegen');
  await fill('Dokumenttitel', 'Abnahme Nord');
  const content = Buffer.from('Montage vollständig. <em>Nur Text</em>');
  await input(page, 'Datei auswählen').setInputFiles({ name: 'Bericht.txt', mimeType: 'text/plain', buffer: content });
  await click('Hochladen und prüfen');
  await expect(page.getByText('Geprüft und abgelegt')).toBeVisible();
  const id = await page.locator('#document-detail').locator('..').locator('code').innerText();
  await click('Textvorschau');
  await expect(page.getByText(content.toString(), { exact: true })).toBeVisible();
  const download = page.waitForEvent('download');
  await click('Herunterladen');
  const file = await download;
  expect(file.suggestedFilename()).toBe('Bericht.txt');
  expect(readFileSync(await file.path())).toEqual(content);
  await page.getByRole('combobox', { name: 'Dokumentklasse', exact: true }).selectOption('report');
  await fill('Belegdatum', '2020-03-10');
  await page.getByRole('combobox', { name: 'Zuständig', exact: true }).selectOption('self');
  await click('Wiedervorlage speichern');
  await expect(page.getByText('Protokoll · 7 Tage · Fällig am 17.03.2020')).toBeVisible();
  await audit(page);
  for (const folder of ['Projekt · P-18 · Sanierung', 'Kunde · K-10 · Baukontor']) {
    await click(folder);
    await click('Abnahme Nord');
    await expect(page.getByText(id, { exact: true })).toBeVisible();
  }
  await click('Meine Wiedervorlagen');
  await expect(page.getByText('Fällig seit 17.03.2020')).toHaveCount(1);
  await click('Vorgang 1 öffnen');
  await click('Als erledigt markieren');
  await click('Abschluss bestätigen');
  await expect(page.getByText('Protokoll · 7 Tage · Erledigt')).toBeVisible();
  await click('Meine Wiedervorlagen');
  await expect(page.getByText('Keine fälligen Vorgänge.')).toBeVisible();
});

test('reads text from each original and returns the first scan after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  async function scan(text: string) {
    const data = await page.evaluate(value => {
      const canvas = document.createElement('canvas');
      canvas.width = 950;
      canvas.height = 240;
      const pen = canvas.getContext('2d')!;
      pen.fillStyle = 'white';
      pen.fillRect(0, 0, canvas.width, canvas.height);
      pen.fillStyle = 'black';
      pen.font = 'bold 84px sans-serif';
      pen.fillText(value, 45, 145);
      return canvas.toDataURL('image/png').split(',')[1];
    }, text);
    return { name: 'Scan.png', mimeType: 'image/png', buffer: Buffer.from(data, 'base64') };
  }
  await connect(page);
  await start(page, 'Nordbau');
  await click('Zur Mandantenverwaltung');
  await click('Dokumentablage');
  await click('Mappe auswählen');
  await fill('Kundenname oder Nummer', 'K-10');
  await click('Kunden suchen');
  await click('K-10 · Nordbau');
  await click('Mappe öffnen');
  await click('Dokument ablegen');
  await fill('Dokumenttitel', 'Raumplan');
  const first = await scan('HALLE NORD 472');
  await input(page, 'Datei auswählen').setInputFiles(first);
  await click('Hochladen und prüfen');
  await click('Versionsverlauf');
  await click('Text erkennen · Version 1');
  await expect(page.getByText('HALLE NORD 472', { exact: true })).toBeVisible();
  await click('Neue Version');
  await fill('Änderungsgrund', 'Neuer Standort');
  await input(page, 'Neue Datei · PNG').setInputFiles(await scan('HALLE WEST 835'));
  await click('Neue Version prüfen');
  await expect(page.getByText('Aktuell · Version 2')).toBeVisible();
  await expect(page.getByText('HALLE NORD 472', { exact: true })).toHaveCount(0);
  await click('Versionsverlauf');
  await click('Text erkennen · Version 2');
  await expect(page.getByText('HALLE WEST 835', { exact: true })).toBeVisible();
  await click('Text anzeigen · Version 1');
  await expect(page.getByText('HALLE NORD 472', { exact: true })).toBeVisible();
  await expect(page.getByText('HALLE WEST 835', { exact: true })).toHaveCount(0);
  const event = page.waitForEvent('download');
  await click('Version 1 herunterladen');
  expect(readFileSync(await (await event).path())).toEqual(first.buffer);
  await audit(page);
});

test('finds and opens a customer and a document in the same search after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  await connect(page);
  await start(page, 'Baugruppe Hafen');
  await click('Zur Mandantenverwaltung');
  await click('Dokumentablage');
  await click('Mappe auswählen');
  await fill('Kundenname oder Nummer', 'K-10');
  await click('Kunden suchen');
  await click('K-10 · Baugruppe Hafen');
  await click('Mappe öffnen');
  await click('Dokument ablegen');
  await fill('Dokumenttitel', 'Abnahme der Werkstatt');
  await input(page, 'Datei auswählen').setInputFiles({ name: 'Bericht.txt', mimeType: 'text/plain',
    buffer: Buffer.from('Die Beleuchtung am Hafen wurde fertiggestellt.') });
  await click('Hochladen und prüfen');
  await expect(page.getByText('Geprüft und abgelegt')).toBeVisible();
  await click('Zur Mandantenverwaltung');
  await click('Globale Suche');
  await fill('Suchbegriff', 'Hafen');
  await click('Suchen');
  await expect(page.getByText('2 Treffer · Kunden 1 · Dokumente 1')).toBeVisible();
  await expect(page.getByText(/Beleuchtung am .*Hafen.* wurde/)).toBeVisible();
  await audit(page);
  await click('Baugruppe Hafen');
  await expect(page.locator('#customer-profile')).toHaveText('Baugruppe Hafen');
  await click('Zurück zur Suche');
  await click('Abnahme der Werkstatt');
  await click('Textvorschau');
  await expect(page.getByText('Die Beleuchtung am Hafen wurde fertiggestellt.')).toBeVisible();
  await click('Zurück zur Suche');
  await page.getByRole('combobox', { name: 'Bereich', exact: true }).selectOption('documents');
  await expect(page.locator('#search-results')).toHaveCount(0);
  await click('Suchen');
  await expect(page.getByText('1 Treffer · Kunden 0 · Dokumente 1')).toBeVisible();
  await fill('Suchbegriff', 'Unauffindbar');
  await click('Suchen');
  await expect(page.getByText('Keine passenden Einträge gefunden.')).toBeVisible();
  await expect(button(page, 'Abnahme der Werkstatt')).toHaveCount(0);
});
