import { navigate } from './navigation';
import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });

async function connect(page: Page, account: 'a' | 'b') {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, account), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await page.getByRole('button', { name: /^Mein Profil\b/ }).click();
}

test('retains a personal theme without granting directory access after migration', async ({ page }) => {
  await connect(page, 'b');
  await expect(button(page, 'Benutzerverwaltung')).toHaveCount(0);
  const name = page.getByLabel('Mein Anzeigename');
  const originalName = await name.inputValue();
  await expect(name).not.toBeEditable();
  await expect(page.getByText('Der Anzeigename kann nur durch die Plattform-Benutzerverwaltung geändert werden.')).toBeVisible();
  await name.focus();
  await expect(name).toBeFocused();
  await expect(name).toHaveAccessibleDescription('Der Anzeigename kann nur durch die Plattform-Benutzerverwaltung geändert werden.');
  await page.getByLabel('Farbschema').selectOption('dark');
  await page.getByLabel('Abstände').selectOption('compact');
  await button(page, 'Profil speichern').click();
  await expect(page.getByRole('status')).toHaveText('Profil gespeichert.');
  await expect(page.locator('html')).toHaveCSS('color-scheme', 'dark');
  await navigate(page, 'Abmelden');
  await expect(page.locator('html')).toHaveCSS('color-scheme', 'light');
  await connect(page, 'b');
  await expect(page.getByLabel('Mein Anzeigename')).toHaveValue(originalName);
  await expect(page.getByLabel('Mein Anzeigename')).not.toBeEditable();
  await expect(page.getByLabel('Farbschema')).toHaveValue('dark');
  await expect(page.getByLabel('Abstände')).toHaveValue('compact');
  await expect(page.locator('html')).toHaveAttribute('data-density', 'compact');
  await page.addScriptTag({ content: axeCore.source });
  const errors = await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
  })).violations.map(v => v.id));
  expect(errors).toEqual([]);
  await page.getByLabel('Farbschema').selectOption('system');
  await page.getByLabel('Abstände').selectOption('standard');
  await button(page, 'Profil speichern').click();
  await expect(page.getByRole('status')).toHaveText('Profil gespeichert.');
});

test('manages a user independently of tenant membership after migration', async ({ page }) => {
  await connect(page, 'a');
  await expect(page.getByLabel('Abstände')).toHaveValue('standard');
  await expect(page.getByLabel('Farbschema')).toHaveValue('light');
  await expect(page.getByLabel('Mein Anzeigename')).not.toBeEditable();
  await expect(page.getByText('Den Anzeigenamen ändern Sie in der Benutzerverwaltung.')).toBeVisible();
  const name = page.getByLabel('Mein Anzeigename');
  await name.focus();
  await expect(name).toBeFocused();
  await expect(name).toHaveAccessibleDescription('Den Anzeigenamen ändern Sie in der Benutzerverwaltung.');
  await button(page, 'Benutzerverwaltung').click();
  await button(page, 'Neuer Benutzer').click();
  const accounts = page.getByRole('table', { name: 'Benutzerkonten' });
  const entry = accounts.getByRole('row').filter({ hasText: 'bau.nord' });
  await page.getByLabel('Benutzername', { exact: true }).fill('bau.nord');
  await page.getByLabel('Anzeigename', { exact: true }).fill('Bau Nord');
  await button(page, 'Benutzer speichern').click();
  await expect(entry.getByText('Aktiv', { exact: true })).toBeVisible();
  await button(page, 'bau.nord bearbeiten').click();
  await page.getByLabel('Anzeigename').fill('Leitung Nord');
  await page.getByLabel('Kontostatus').selectOption('no');
  await button(page, 'Benutzer speichern').click();
  await expect(entry.getByText('Gesperrt', { exact: true })).toBeVisible();
  await button(page, 'Alle anzeigen').click();
  await expect(page.getByText('Mein Konto')).toBeVisible();
  const own = accounts.getByRole('row').filter({ hasText: 'Mein Konto' });
  await own.getByRole('button', { name: / bearbeiten$/ }).click();
  await expect(page.getByLabel('Anzeigename')).toBeEditable();
  await expect(page.getByLabel('Kontostatus')).toBeDisabled();
  await button(page, 'Abbrechen').click();
  await page.getByLabel('Name oder Benutzername').fill('Leitung Nord');
  await button(page, 'Suchen').click();
  await expect(accounts.getByRole('rowheader')).toHaveCount(1);
  await button(page, 'bau.nord bearbeiten').click();
  await page.getByLabel('Kontostatus').selectOption('yes');
  await button(page, 'Benutzer speichern').click();
  await expect(entry.getByText('Aktiv', { exact: true })).toBeVisible();
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await button(page, 'Neuer Benutzer').click();
  await page.getByLabel('Benutzername', { exact: true }).fill('BAU.NORD');
  await page.getByLabel('Anzeigename', { exact: true }).fill('Zweiter Name');
  await button(page, 'Benutzer speichern').click();
  await expect(page.getByRole('alert')).toContainText('belegt');
  await expect(page.getByRole('alert')).toBeInViewport();
  await expect(page.getByLabel('Anzeigename')).toHaveValue('Zweiter Name');
  await button(page, 'Abbrechen').click();
  await navigate(page, 'Mandanten');
  await expect(page.getByTestId('account-id')).toBeVisible();
});
