import { navigate } from './navigation';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;
test.use({ hasTouch: true });
test('resumes setup after signing out and opens exactly one configured company after migration', async ({ page }) => {
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const signIn = async () => {
    await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(process.env.CRAFTOS_E2E_ACCOUNTS!, 'a'), 'utf8').trim());
    await button('Verbinden').click();
    await expect(page.getByTestId('account-id')).toBeVisible();
  };
  await page.goto('/mandanten');
  await signIn();
  await page.getByLabel('Neuer Mandantenname').fill('Erster Betrieb');
  await button('Mandant anlegen').click();
  const id = await page.getByTestId('tenant-id').innerText();
  await navigate(page, 'Einrichtungsassistent');
  await page.getByLabel('Firmenname').fill('Weserlicht GmbH');
  await page.getByLabel('Rechtsform').fill('GmbH');
  await button('Gesellschaft vormerken').click();
  await expect(page.getByLabel('Sitz')).toBeFocused();
  await page.getByLabel('Sitz').fill('Bremen');
  await button('Gesellschaft vormerken').click();
  await expect(page.getByLabel('Name der Niederlassung')).toBeVisible();
  await navigate(page, 'Abmelden');
  await page.reload();
  await signIn();
  await page.getByLabel('Aktiver Mandant').selectOption({ value: id });
  await expect(page.getByLabel('Aktiver Mandant').locator('option:checked')).toHaveText('Erster Betrieb');
  await navigate(page, 'Einrichtungsassistent');
  await expect(page.getByText('Weserlicht GmbH', { exact: true })).toBeVisible();
  await page.getByLabel('Name der Niederlassung').fill('Werkstatt');
  await page.getByLabel('Kürzel').fill('hb-01');
  let setupWrites = 0;
  page.on('request', request => {
    if (['POST', 'PUT', 'PATCH', 'DELETE'].includes(request.method()) &&
        new URL(request.url()).pathname.startsWith('/api/v1/')) setupWrites++;
  });
  const numbering = page.getByRole('checkbox', {
    name: 'Interne Rechenbelege (M36) und deren Nummernkreise aktivieren', exact: true
  });
  const help = button('Hilfe: Interne Rechenbelege (M36)');
  const explanation = page.getByText('Die Aktivierung ist freiwillig. M36 ermöglicht interne Rechenbelege', { exact: false });
  await expect(numbering).toBeVisible();
  await expect(numbering).not.toBeChecked();
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  await expect(explanation).toBeHidden();
  await help.focus();
  await page.keyboard.press('Enter');
  await expect(explanation).toBeVisible();
  await expect(help).toHaveAttribute('aria-expanded', 'true');
  await expect(explanation).toContainText('ist auch für Angebote und eigene Auftragsnummernformate erforderlich.');
  await expect(explanation).toContainText('Die Auswahl aktiviert keine Rechnungsstellung und legt keine Nummernkreise an.');
  await page.keyboard.press('Escape');
  await expect(help).toBeFocused();
  await expect(explanation).toBeHidden();
  await page.setViewportSize({ width: 320, height: 720 });
  await help.tap();
  await expect(explanation).toBeVisible();
  await expect(numbering).not.toBeChecked();
  await expect(page.getByLabel('Name der Niederlassung')).toHaveValue('Werkstatt');
  await expect(page.getByLabel('Kürzel')).toHaveValue('hb-01');
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  expect(await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
  })).violations.map(v => v.id))).toEqual([]);
  await help.tap();
  await expect(explanation).toBeHidden();
  expect(setupWrites).toBe(0);
  await button('Angaben prüfen').click();
  await expect(page.getByText('HB-01', { exact: true })).toBeVisible();
  await expect(page.getByText('Interne Rechenbelege (M36)', { exact: true })).toBeVisible();
  await expect(page.getByText('Deaktiviert lassen', { exact: true })).toBeVisible();
  expect(setupWrites).toBe(1);
  await button('Gesellschaft ändern').click();
  await page.getByLabel('Sitz').fill('Nicht gespeichert');
  await button('Aktualisieren').click();
  await expect(page.getByText('Bremen', { exact: true })).toBeVisible();
  await button('Gesellschaft ändern').click();
  await page.getByLabel('Sitz').fill('Verden');
  await button('Gesellschaft vormerken').click();
  await expect(page.getByText('Verden', { exact: true })).toBeVisible();
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  expect(await page.evaluate(async () => (await axe.run({
    runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
  })).violations.map(v => v.id))).toEqual([]);
  await button('Einrichtung abschließen').click();
  await expect(page.getByRole('heading', { name: 'Einrichtung abgeschlossen' })).toBeVisible();
  const refreshed = page.waitForResponse(response => response.request().method() === 'GET' &&
    new URL(response.url()).pathname.endsWith('/setup'));
  await button('Aktualisieren').click();
  expect((await refreshed).status()).toBe(200);
  await expect(button('Einrichtung abschließen')).toHaveCount(0);
  await expect(button('Gesellschaft öffnen')).toHaveCount(1);
  await expect(button('Gesellschaft öffnen')).toBeEnabled();
  await button('Gesellschaft öffnen').click();
  await expect(page.locator('#company-profile')).toHaveText('Weserlicht GmbH');
  await expect(page.getByText('Verden', { exact: true })).toBeVisible();
  await expect(page.getByRole('listitem').filter({ hasText: 'HB-01' })).toContainText('Werkstatt');
  await button('Unternehmenskonfiguration').click();
  const activate = button('Nummernkreise und Rechenbelege aktivieren');
  await expect(activate).toBeVisible();
  const orders = page.getByRole('region', { name: 'Auftragsnummern', exact: true });
  const format = orders.getByLabel('Nummernformat');
  await button('Auftragsnummernkreis öffnen').click();
  await expect(orders.getByText('Standard', { exact: true })).toBeVisible();
  await expect(format).toHaveCount(0);
  await button('Zur Nummernkreisübersicht').click();

  // Enabling M36 permits configuration without creating a series.
  const beforeActivation = setupWrites;
  await activate.click();
  await expect(page.getByText('Noch kein Rechenbelegkreis eingerichtet.')).toBeVisible();
  await button('Auftragsnummernkreis öffnen').click();
  await expect(orders.getByText('Standard', { exact: true })).toBeVisible();
  await expect(format).toBeEditable();
  expect(setupWrites).toBe(beforeActivation + 1);
  await navigate(page, 'Übersicht');
  await expect(button('Angebote öffnen')).toBeVisible();
});
