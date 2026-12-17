import { navigate } from './navigation';
import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });

test('reads scoped audit events and clears them on tenant change after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS!;
  const connect = async (account: string) => {
    await page.goto('/mandanten');
    await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, account), 'utf8').trim());
    await button(page, 'Verbinden').click();
    await expect(page.getByTestId('account-id')).toBeVisible();
  };
  await connect('b');
  await expect(button(page, 'Sicherheit')).toHaveCount(0);
  await expect(button(page, 'Sicherheitsprotokoll')).toHaveCount(0);
  const member = await page.getByTestId('account-id').innerText();
  await navigate(page, 'Abmelden');
  await connect('a');
  const owner = await page.getByTestId('account-id').innerText();
  await navigate(page, 'Sicherheit');
  await button(page, 'Sicherheitsprotokoll').click();
  const rows = page.locator('.audit-events li');
  await expect(rows).toHaveCount(25);
  await button(page, 'Ältere Einträge').click();
  await expect(page.getByText('Seite 2 · Neueste zuerst')).toBeVisible();
  await button(page, 'Neuere Einträge').click();
  await expect(page.getByText('Seite 1 · Neueste zuerst')).toBeVisible();
  await page.getByLabel('Bereich im Sicherheitsprotokoll').selectOption('network');
  await expect(rows.first()).toContainText('Netzregeln geändert');
  await expect(page.locator('.audit-events')).not.toContainText('127.0.0.');
  await button(page, 'Sicherheitsprotokoll schließen').click();

  await navigate(page, 'Mandanten');
  await page.getByLabel('Neuer Mandantenname').fill('Rechteprüfung West');
  await button(page, 'Mandant anlegen').click();
  const id = await page.getByTestId('tenant-id').innerText();
  await page.getByLabel('Konto-ID des neuen Mitglieds').fill(member);
  await button(page, 'Mitglied hinzufügen').click();
  await button(page, 'Mandantenprotokoll').click();
  await expect(rows.first()).toContainText('Mitglied hinzugefügt');
  await expect(rows.first()).toContainText(member);
  await page.getByLabel('Bereich im Mandantenprotokoll').selectOption('permissions');
  await expect(page.getByText('Keine Einträge vorhanden.')).toBeVisible();
  await button(page, 'Rollen und Rechte').click();
  await button(page, 'Neue Rolle').click();
  await page.getByLabel('Rollenname').fill('Ablage intern');
  await page.getByRole('checkbox', { name: 'Gruppen bearbeiten' }).check();
  await button(page, 'Rolle speichern').click();
  await button(page, 'Neueste anzeigen').click();
  await expect(rows.first()).toContainText('Rolle angelegt');
  await expect(rows.first()).toContainText('Gruppen bearbeiten');
  await expect(rows.first()).toContainText(owner);
  await expect(rows.first()).toContainText('UTC');
  await expect(rows.first()).not.toContainText('Ablage intern');

  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  expect(await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
  })).violations.map(v => v.id))).toEqual([]);
  await page.getByLabel('Aktiver Mandant').selectOption('');
  await expect(rows).toHaveCount(0);

  await navigate(page, 'Abmelden');
  await connect('b');
  await page.getByLabel('Aktiver Mandant').selectOption(id);
  await navigate(page, 'Mandanten');
  await expect(page.getByTestId('tenant-id')).toHaveText(id);
  await expect(button(page, 'Mandantenprotokoll')).toHaveCount(0);
  await expect(rows).toHaveCount(0);
});
