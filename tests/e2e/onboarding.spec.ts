import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { navigate } from './navigation';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
async function signIn(page: Page, account: 'a' | 'b') {
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(process.env.CRAFTOS_E2E_ACCOUNTS!, account), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await expect(page.getByTestId('account-id')).toBeVisible();
}
async function createTenant(page: Page, name: string) {
  await page.getByLabel('Neuer Mandantenname').fill(name);
  await button(page, 'Mandant anlegen').click();
  await expect(button(page, 'Jetzt einrichten')).toBeEnabled();
  return page.getByTestId('tenant-id').innerText();
}

test('new tenant invitation, saved draft, real checklist, resume and restricted member after migration', async ({ page }) => {
  test.setTimeout(60_000);
  await page.goto('/mandanten');
  await signIn(page, 'b');
  const member = await page.getByTestId('account-id').innerText();
  await navigate(page, 'Abmelden');
  await signIn(page, 'a');
  const id = await createTenant(page, 'Ersteinrichtung ' + randomUUID().slice(0, 8));
  await expect(page.getByText('wurde angelegt.', { exact: false })).toBeVisible();
  await button(page, 'Später').click();
  await expect(button(page, 'Jetzt einrichten')).toHaveCount(0);
  await expect(page.getByTestId('tenant-id')).toHaveText(id);
  await button(page, 'Zur Ersteinrichtung').focus();
  await page.keyboard.press('Enter');
  await page.getByLabel('Firmenname').fill('Assistent Beispiel GmbH');
  await page.getByLabel('Rechtsform').fill('GmbH');
  await page.getByLabel('Sitz').fill('Bremen');
  await button(page, 'Gesellschaft vormerken').click();
  await expect(page.getByLabel('Name der Niederlassung')).toBeVisible();
  await button(page, 'Später fortsetzen').click();
  await button(page, 'Zur Ersteinrichtung').click();
  await expect(page.getByText('Assistent Beispiel GmbH', { exact: true })).toBeVisible();
  await page.getByLabel('Name der Niederlassung').fill('Werkstatt');
  await page.getByLabel('Kürzel').fill('onb-01');
  await button(page, 'Angaben prüfen').click();
  await button(page, 'Einrichtung abschließen').click();
  await expect(page.getByRole('heading', { name: 'Einrichtung abgeschlossen' })).toBeVisible();
  const checklist = page.getByRole('list', { name: 'Ersteinrichtungs-Checkliste' });
  const step = (title: string) => checklist.getByRole('listitem').filter({ has: page.getByRole('heading', { name: title, exact: true }) });
  await expect(checklist.getByRole('listitem')).toHaveCount(8);
  await expect(step('Gesellschaft und Niederlassung')).toContainText('Vorhanden');
  await expect(step('Gesellschaft und Niederlassung')).toContainText('1 Niederlassung(en)');
  await expect(step('Gruppen, Abteilungen und Teams')).toContainText('Optional offen');
  await expect(step('Benutzer, Mitglieder und Zugriffsrechte')).toContainText('1 Mitglied(er)');
  await expect(step('Benutzer, Mitglieder und Zugriffsrechte')).toContainText('Prüfen');
  await expect(step('Einstellungen und Nummernkreise')).toContainText('Modul nicht aktiv');
  await page.setViewportSize({ width: 390, height: 844 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390);
  await page.addScriptTag({ content: axeCore.source });
  expect(await page.evaluate(async () => (await axe.run({runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']})).violations.map(v => v.id))).toEqual([]);
  const refreshed = page.waitForResponse(response => response.request().method() === 'GET' &&
    new URL(response.url()).pathname.endsWith('/setup'));
  await button(page, 'Aktualisieren').click();
  expect((await refreshed).status()).toBe(200);
  await expect(checklist.getByRole('listitem')).toHaveCount(8);
  await expect(button(page, 'Einrichtung abschließen')).toHaveCount(0);
  await expect(button(page, 'Gesellschaft öffnen')).toHaveCount(1);
  await expect(button(page, 'Gesellschaft öffnen')).toBeEnabled();
  await button(page, 'Gesellschaft öffnen').click();
  await expect(page.locator('#company-profile')).toHaveText('Assistent Beispiel GmbH');
  await expect(page.getByRole('listitem').filter({ hasText: 'ONB-01' })).toHaveCount(1);
  await navigate(page, 'Mandanten');
  await page.getByLabel('Konto-ID des neuen Mitglieds').fill(member);
  await button(page, 'Mitglied hinzufügen').click();
  await expect(page.getByRole('listitem').filter({ has: page.getByText(member, { exact: true }) })
    .getByRole('button', { name: /^Entfernen:/ })).toBeVisible();
  await navigate(page, 'Einrichtungsassistent');
  await expect(step('Benutzer, Mitglieder und Zugriffsrechte')).toContainText('2 Mitglied(er)');
  await navigate(page, 'Abmelden');
  await page.reload();
  await signIn(page, 'a');
  await page.getByLabel('Aktiver Mandant').selectOption({value: id});
  await button(page, 'Zur Ersteinrichtung').click();
  await expect(step('Gesellschaft und Niederlassung')).toContainText('1 Niederlassung(en)');
  await navigate(page, 'Abmelden');
  await signIn(page, 'b');
  await page.getByLabel('Aktiver Mandant').selectOption({value: id});
  await expect(button(page, 'Jetzt einrichten')).toHaveCount(0);
  await expect(button(page, 'Zur Ersteinrichtung')).toHaveCount(0);
  await page.getByRole('button', {name:'Menü öffnen'}).click();
  await expect(button(page, 'Einrichtungsassistent')).toHaveCount(0);
});
