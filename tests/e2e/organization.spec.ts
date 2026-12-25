import { navigate } from './navigation';
import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;

async function connect(page: Page, account: 'a' | 'b') {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, account), 'utf8').trim());
  await page.getByRole('button', { name: 'Verbinden' }).click();
  await expect(page.getByTestId('account-id')).toBeVisible();
}

test('manages independent companies and branches after migration', async ({ page }) => {
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByLabel(name, { exact: true });
  await connect(page, 'a');
  await field('Neuer Mandantenname').fill('Montageverbund');
  await button('Mandant anlegen').click();
  await navigate(page, 'Unternehmensstruktur');
  await button('Neue Gruppe').click();
  await field('Gruppenname').fill('Montage Nord');
  await button('Gruppe speichern').click();
  await expect(page.getByText('Montage Nord', { exact: true })).toBeVisible();

  for (const [name, seat] of [['Lichtwerk GmbH', 'Bremen'], ['Solarwerk GmbH', 'Kiel']]) {
    await button('Neue Gesellschaft').click();
    await field('Firmenname').fill(name);
    await field('Rechtsform').fill('GmbH');
    await field('Sitz').fill(seat);
    await field('Unternehmensgruppe').selectOption({ label: 'Montage Nord' });
    await button('Gesellschaft speichern').click();
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible();
    await button('Neue Niederlassung').click();
    await field('Kürzel').fill('HQ');
    await field('Name der Niederlassung').fill('Zentrale ' + seat);
    await button('Niederlassung speichern').click();
    await expect(page.getByText('Zentrale ' + seat, { exact: true })).toBeVisible();
  }
  await button('Lichtwerk GmbH').click();
  await expect(page.getByText('Zentrale Bremen', { exact: true })).toBeVisible();
  await expect(page.getByText('Zentrale Kiel', { exact: true })).toHaveCount(0);
  await button('Gesellschaft bearbeiten').click();
  await field('Unternehmensgruppe').selectOption('');
  await button('Gesellschaft speichern').click();
  await expect(page.getByText('Ohne Gruppe', { exact: true })).toBeVisible();
  await expect(button('Solarwerk GmbH')).toBeVisible();
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  const violations = await page.evaluate(async () => {
    const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
    return report.violations.map(v => v.id);
  });
  expect(violations).toEqual([]);
  await button('Neue Niederlassung').click();
  await field('Kürzel').fill('hq');
  await field('Name der Niederlassung').fill('Werkstatt');
  await button('Niederlassung speichern').click();
  await expect(page.getByRole('alert')).toContainText('Kürzel');
  await expect(field('Name der Niederlassung')).toHaveValue('Werkstatt');
  await field('Kürzel').fill('W2');
  await button('Niederlassung speichern').click();
  await expect(page.getByText('Werkstatt', { exact: true })).toBeVisible();
  await navigate(page, 'Übersicht');
  const inactive = page.getByRole('heading', { name: 'Angebote sind deaktiviert' });
  await expect(inactive).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Kundenstruktur' })).toBeVisible();
  await expect(button('Angebote öffnen')).toHaveCount(0);
  await navigate(page, 'Angebote');
  await button('Lichtwerk GmbH').click();
  await expect(inactive).toBeVisible();
  await button('Gesellschaft wechseln').click();
  await expect(button('Solarwerk GmbH')).toBeVisible();
  await navigate(page, 'Projekte & Aufträge');
  await expect(page.getByRole('heading', { name: 'Projektakten', exact: true })).toBeVisible();
  await navigate(page, 'Abmelden');
  await expect(page.getByText('Zentrale Bremen', { exact: true })).toHaveCount(0);
});

test.describe(() => {
  test.use({ hasTouch: true });
  test('shows teams with their department and branch after migration', async ({ page }) => {
    const button = (name: string) => page.getByRole('button', { name, exact: true });
    const field = (name: string) => page.getByLabel(name, { exact: true });
    await connect(page, 'a');
    await field('Neuer Mandantenname').fill('Innenausbau');
    await button('Mandant anlegen').click();
    await navigate(page, 'Unternehmensstruktur');
    await button('Neue Gesellschaft').click();
    await field('Firmenname').fill('Holz KG');
    await field('Rechtsform').fill('KG');
    await field('Sitz').fill('Essen');
    await button('Gesellschaft speichern').click();
    const teams = page.getByRole('region', { name: 'Teams' });
    for (const [code, name] of [['W', 'West'], ['O', 'Ost']]) {
      await button('Neue Niederlassung').click();
      await field('Kürzel').fill(code);
      await field('Name der Niederlassung').fill(name);
      await button('Niederlassung speichern').click();
      await button('Neue Abteilung').click();
      await field('Name der Abteilung').fill('Service');
      await field('Niederlassung').selectOption({ label: code + ' · ' + name });
      await button('Abteilung speichern').click();
      await button('Neues Team').click();
      await field('Name des Teams').fill('Montage ' + name);
      const assignment = 'Service · ' + code + ' · ' + name;
      await field('Abteilung').selectOption({ label: assignment });
      await button('Team speichern').click();
      await expect(teams.getByRole('listitem').filter({ hasText: 'Montage ' + name })).toContainText(assignment);
    }
    await button('Montage West bearbeiten').click();
    await expect(field('Abteilung').locator('option:checked')).toHaveText('Service · W · West');
    await field('Abteilung').selectOption('');
    await button('Team speichern').click();
    await expect(teams.getByRole('listitem').filter({ hasText: 'Montage West' })).toContainText('Gesellschaftsweit');
    await button('Service · O · Ost bearbeiten').click();
    await field('Name der Abteilung').fill('Kundendienst');
    await button('Abteilung speichern').click();
    await expect(teams.getByText('Kundendienst · O · Ost')).toBeVisible();
    await page.setViewportSize({ width: 320, height: 720 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await button('Kundendienst · O · Ost bearbeiten').click();
    let structureWrites = 0;
    page.on('request', request => {
      if (['POST', 'PUT', 'PATCH', 'DELETE'].includes(request.method()) &&
          new URL(request.url()).pathname.startsWith('/api/v1/')) structureWrites++;
    });
    const help = button('Hilfe: Niederlassung zuordnen');
    const explanation = page.getByText('Beim Wechsel der Niederlassung folgen zugeordnete Teams automatisch.', { exact: false });
    const location = field('Niederlassung');
    await expect(help).toHaveAttribute('aria-expanded', 'false');
    await expect(explanation).toBeHidden();
    await help.focus();
    await page.keyboard.press('Enter');
    await expect(explanation).toBeVisible();
    await expect(help).toHaveAttribute('aria-expanded', 'true');
    await expect(explanation).toContainText('Es werden keine Mitarbeitenden zugewiesen.');
    await page.keyboard.press('Escape');
    await expect(help).toBeFocused();
    await expect(explanation).toBeHidden();
    await help.tap();
    await expect(explanation).toBeVisible();
    await expect(location.locator('option:checked')).toHaveText('O · Ost');
    await expect(field('Name der Abteilung')).toHaveValue('Kundendienst');
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => (await axe.run({
      runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
    })).violations.map(v => v.id))).toEqual([]);
    await help.tap();
    await expect(explanation).toBeHidden();
    expect(structureWrites).toBe(0);

    // The actual existing organization move changes the department's branch.
    // Its team follows the existing relationship; no extra team mutation.
    await location.selectOption({ label: 'W · West' });
    await button('Abteilung speichern').click();
    await expect(teams.getByRole('listitem').filter({ hasText: 'Montage Ost' })).toContainText('Kundendienst · W · West');
    await expect(teams.getByRole('listitem').filter({ hasText: 'Montage West' })).toContainText('Gesellschaftsweit');
    expect(structureWrites).toBe(1);
    await button('Neues Team').click();
    await expect(field('Name des Teams')).toBeFocused();
    await button('Abbrechen').click();
    await expect(teams.getByRole('listitem')).toHaveCount(2);
  });
});

test('company access can be granted and revoked independently of tenant membership after migration', async ({ browser, page }) => {
  const reader = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  const button = (tab: Page, name: string) => tab.getByRole('button', { name, exact: true });
  try {
    await connect(reader, 'b');
    await connect(page, 'a');
    await page.getByLabel('Neuer Mandantenname').fill('Kooperation');
    await button(page, 'Mandant anlegen').click();
    const id = await page.getByTestId('tenant-id').innerText();
    await page.getByLabel('Konto-ID des neuen Mitglieds').fill(await reader.getByTestId('account-id').innerText());
    await button(page, 'Mitglied hinzufügen').click();
    await expect(page.getByRole('status')).toHaveText('Mitglied hinzugefügt.');
    await navigate(page, 'Unternehmensstruktur');
    await button(page, 'Neue Gesellschaft').click();
    await page.getByLabel('Firmenname').fill('Partner KG');
    await page.getByLabel('Rechtsform').fill('KG');
    await page.getByLabel('Sitz').fill('Bamberg');
    await button(page, 'Gesellschaft speichern').click();
    await button(reader, 'Aktualisieren').click();
    await reader.getByLabel('Aktiver Mandant').selectOption({ value: id });
    await navigate(reader, 'Unternehmensstruktur');
    await expect(reader.getByText('Keine Gesellschaft freigegeben.')).toBeVisible();
    const grants = page.getByText('Lesefreigaben für diese Gesellschaft');
    await grants.click();
    await button(page, 'Lesen erlauben').click();
    await expect(page.getByRole('status')).toHaveText('Lesefreigabe erteilt.');
    await button(reader, 'Aktualisieren').click();
    await button(reader, 'Partner KG').click();
    await expect(reader.getByText('Bamberg')).toBeVisible();
    await expect(button(reader, 'Gesellschaft bearbeiten')).toHaveCount(0);
    await expect(button(reader, 'Neue Abteilung')).toHaveCount(0);
    await expect(button(reader, 'Neues Team')).toHaveCount(0);
    await grants.click();
    await button(page, 'Freigabe entziehen').click();
    await expect(page.getByRole('status')).toHaveText('Lesefreigabe entzogen.');
    await button(reader, 'Aktualisieren').click();
    await expect(reader.getByText('Keine Gesellschaft freigegeben.')).toBeVisible();
    await expect(reader.getByText('Bamberg')).toHaveCount(0);
  } finally { await reader.close(); }
});

test('filters company fields in a second profile, search and a downloaded export after migration', async ({ browser, page }) => {
  const reader = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  const button = (tab: Page, name: string) => tab.getByRole('button', { name, exact: true });
  try {
    await connect(reader, 'b');
    await connect(page, 'a');
    await page.getByLabel('Neuer Mandantenname').fill('Werkstattverbund');
    await button(page, 'Mandant anlegen').click();
    const id = await page.getByTestId('tenant-id').innerText();
    await page.getByLabel('Konto-ID des neuen Mitglieds').fill(await reader.getByTestId('account-id').innerText());
    await button(page, 'Mitglied hinzufügen').click();
    await expect(page.getByRole('status')).toHaveText('Mitglied hinzugefügt.');
    await navigate(page, 'Unternehmensstruktur');
    await button(page, 'Neue Gesellschaft').click();
    await page.getByLabel('Firmenname').fill('Südbetrieb');
    await page.getByLabel('Rechtsform').fill('Testform');
    await page.getByLabel('Sitz').fill('Erfurt');
    await button(page, 'Gesellschaft speichern').click();
    const controls = page.getByText('Lesefreigaben für diese Gesellschaft');
    await controls.click();
    await page.getByLabel('Zugriff auf Sitz').selectOption('edit');
    await button(page, 'Feldrechte speichern').click();
    await expect(page.getByRole('status')).toHaveText('Feldrechte gespeichert.');
    await button(reader, 'Aktualisieren').click();
    await reader.getByLabel('Aktiver Mandant').selectOption(id);
    await navigate(reader, 'Unternehmensstruktur');

    const search = reader.getByRole('region', { name: 'Gesellschaften suchen' });
    await search.getByLabel('Suchbegriff').fill('Testform');
    await button(reader, 'Suchen').click();
    await expect(search.getByText('Keine Treffer auf dieser Seite.')).toBeVisible();
    await search.getByLabel('Suchbegriff').fill('Erfurt');
    await button(reader, 'Suchen').click();
    await search.getByRole('button', { name: 'Südbetrieb' }).click();
    await expect(reader.getByText('Testform')).toHaveCount(0);
    await expect(reader.getByLabel('Rechtsform ändern')).toHaveCount(0);
    await reader.getByLabel('Sitz ändern').fill('Jena');
    await button(reader, 'Sitz speichern').click();
    await expect(reader.getByRole('status')).toHaveText('Angabe gespeichert.');
    await expect(reader.getByText('Jena')).toBeVisible();
    await reader.setViewportSize({ width: 320, height: 720 });
    expect(await reader.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    const download = async () => {
      const file = reader.waitForEvent('download');
      await button(reader, 'Stammdaten exportieren').click();
      const saved = await file;
      expect(saved.suggestedFilename()).toMatch(/^gesellschaft-[a-f0-9-]+\.json$/);
      return JSON.parse(readFileSync(await saved.path(), 'utf8'));
    };
    expect(await download()).toEqual({ id: expect.any(String), name: 'Südbetrieb', seat: 'Jena' });

    await button(page, 'Aktualisieren').click();
    await button(page, 'Südbetrieb').click();
    await controls.click();
    await page.getByLabel('Zugriff auf Sitz').selectOption('hidden');
    await button(page, 'Feldrechte speichern').click();
    await expect(page.getByRole('status')).toHaveText('Feldrechte gespeichert.');
    expect(await download()).toEqual({ id: expect.any(String), name: 'Südbetrieb' });
    await button(reader, 'Aktualisieren').click();
    await button(reader, 'Südbetrieb').click();
    await expect(reader.getByRole('heading', { name: 'Südbetrieb' })).toBeVisible();
    await expect(reader.getByText('Jena')).toHaveCount(0);
    await expect(reader.getByLabel('Sitz ändern')).toHaveCount(0);
  } finally { await reader.close(); }
});
