import { navigate } from './navigation';
import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { randomBytes } from 'node:crypto';

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const field = (page: Page, name: string) => page.getByLabel(name, { exact: true });

test('activates a user and manages two devices and API access after migration', async ({ browser, page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const tablet = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  const password = randomBytes(28).toString('base64url');
  try {
    await page.goto('/mandanten');
    await field(page, 'Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
    await button(page, 'Verbinden').click();
    await page.getByRole('button', { name: /^Mein Profil\b/ }).click();
    await button(page, 'Benutzerverwaltung').click();
    await button(page, 'Neuer Benutzer').click();
    await field(page, 'Benutzername').fill('web.login');
    await field(page, 'Anzeigename').fill('Büro Mitte');
    await button(page, 'Benutzer speichern').click();
    await button(page, 'Aktivierungscode für web.login').click();
    const code = await field(page, 'Einmalcode').inputValue();
    await button(page, 'Anzeige schließen').click();
    await expect(field(page, 'Einmalcode')).toHaveCount(0);
    await navigate(page, 'Abmelden');
    await button(page, 'Konto aktivieren').click();
    await field(page, 'Aktivierungscode').fill(code);
    await field(page, 'Neues Passwort').fill(password);
    await field(page, 'Gerätename').fill('Büro');
    await button(page, 'Aktivieren und anmelden').click();
    await expect(page.getByTestId('account-id')).toBeVisible();

    await tablet.goto('/mandanten');
    await field(tablet, 'Benutzername').fill('web.login');
    await field(tablet, 'Passwort').fill(password);
    await field(tablet, 'Gerätename').fill('Montage');
    await button(tablet, 'Anmelden').click();
    await expect(tablet.getByTestId('account-id')).toBeVisible();
    await navigate(page, 'Sicherheit');
    await button(page, 'Sitzungen anzeigen').click();
    await expect(page.getByText('Dieses Gerät')).toBeVisible();
    await button(page, 'Montage abmelden').click();
    await expect(page.getByRole('status')).toHaveText('Sitzung widerrufen.');
    await button(tablet, 'Aktualisieren').click();
    await expect(tablet.getByRole('alert')).toContainText('abgelaufen');
    await expect(tablet.getByTestId('account-id')).toHaveCount(0);
    await button(page, 'Sitzung verlängern').click();
    await expect(page.getByRole('status')).toHaveText('Sitzung verlängert.');

    await navigate(page, 'Mandanten');
    await field(page, 'Neuer Mandantenname').fill('Büro Mitte');
    await button(page, 'Mandant anlegen').click();
    await button(page, 'API-Zugänge').click();
    await field(page, 'Bezeichnung').fill('Verzeichnis');
    await button(page, 'Token ausstellen').click();
    await expect(field(page, 'API-Token')).toBeVisible();
    await button(page, 'Anzeige schließen').click();
    await expect(field(page, 'API-Token')).toHaveCount(0);
    await button(page, 'Verzeichnis rotieren').click();
    await expect(field(page, 'API-Token')).toBeVisible();
    await button(page, 'Anzeige schließen').click();
    await button(page, 'Verzeichnis widerrufen').click();
    await expect(page.getByText('Keine aktiven Zugänge.')).toBeVisible();
    await page.setViewportSize({ width: 320, height: 720 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await navigate(page, 'Abmelden');
    await expect(button(page, 'Anmelden')).toBeVisible();
    await expect(page.getByTestId('account-id')).toHaveCount(0);
  } finally { await tablet.close(); }
});
