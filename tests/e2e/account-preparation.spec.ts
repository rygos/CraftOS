import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { randomBytes, randomUUID } from 'node:crypto';
import { navigate } from './navigation';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const field = (page: Page, name: string) => page.getByLabel(name, { exact: true });
async function connect(page: Page, actor: 'a' | 'b') {
  await page.goto('/mandanten');
  await field(page, 'Lokaler Zugang').fill(readFileSync(join(process.env.CRAFTOS_E2E_ACCOUNTS!, actor), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await expect(page.getByTestId('account-id')).toBeVisible();
}

test('direct account preparation keeps activation and selected tenant membership explicit after migration', async ({ browser, page }) => {
  test.setTimeout(60_000);
  const individual = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  const reader = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  const password = randomBytes(28).toString('base64url');
  const handle = 'setup.' + randomUUID().slice(0, 8);
  const tenantName = 'Erstzugang ' + randomUUID().slice(0, 8);
  try {
    await connect(page, 'a');
    await field(page, 'Neuer Mandantenname').fill(tenantName);
    await button(page, 'Mandant anlegen').click();
    await expect(page.getByRole('status')).toHaveText('Mandant angelegt.');
    await expect(page.getByTestId('tenant-id')).toBeVisible();
    const tenantId = await page.getByTestId('tenant-id').innerText();
    await button(page, 'Neues Anmeldekonto vorbereiten').focus();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: 'Benutzer anlegen' })).toBeVisible();
    await expect(page.locator('main#inhalt')).toBeFocused();
    await field(page, 'Benutzername').focus();
    await expect(field(page, 'Benutzername')).toBeFocused();
    await button(page, 'Abbrechen').click();
    await expect(field(page, 'Benutzername')).toHaveCount(0);
    await navigate(page, 'Mandanten');
    await button(page, 'Neues Anmeldekonto vorbereiten').click();
    await field(page, 'Benutzername').fill(handle);
    await field(page, 'Anzeigename').fill('Montage Muster');
    await button(page, 'Benutzer speichern').click();
    const entry = page.getByRole('table', { name: 'Benutzerkonten' }).getByRole('row').filter({ hasText: handle });
    await expect(entry).toBeVisible();
    const userId = await entry.locator('code').innerText();
    await expect(entry.getByText('Mitglied im aktuellen Mandanten')).toHaveCount(0);
    await expect(field(page, 'Einmalcode')).toHaveCount(0);

    // Deliberately leave and resume from the existing searchable directory without issuing any secret.
    await button(page, 'Zur Mandantenverwaltung').click();
    await page.getByRole('button', { name: /^Mein Profil\b/ }).click();
    await button(page, 'Benutzerverwaltung').click();
    await field(page, 'Name oder Benutzername').fill(handle);
    await button(page, 'Suchen').click();
    await expect(entry).toBeVisible();
    await page.setViewportSize({ width: 320, height: 720 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => (await axe.run({
      runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
    })).violations.map(v => v.id))).toEqual([]);
    const add = entry.getByRole('button', { name: 'Als Mitglied aufnehmen: ' + handle + ' in ' + tenantName });
    await add.focus();
    await expect(add).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(entry.getByText('Mitglied im aktuellen Mandanten')).toBeVisible();
    await expect(add).toHaveCount(0);
    await expect(field(page, 'Einmalcode')).toHaveCount(0);
    // Explicit membership may precede activation. Only now issue the confidential code.
    await button(page, 'Aktivierungscode für ' + handle).click();
    const previousCode = await field(page, 'Einmalcode').inputValue();
    await button(page, 'Anzeige schließen').click();
    await expect(field(page, 'Einmalcode')).toHaveCount(0);
    await button(page, 'Aktivierungscode für ' + handle).click();
    const code = await field(page, 'Einmalcode').inputValue();
    await button(page, 'Anzeige schließen').click();
    await expect(field(page, 'Einmalcode')).toHaveCount(0);

    // Independent real personal login: the replaced code must fail and the new one succeeds.
    await individual.goto('/mandanten');
    await button(individual, 'Konto aktivieren').click();
    async function activate(value: string) {
      await field(individual, 'Aktivierungscode').fill(value);
      await field(individual, 'Neues Passwort').fill(password);
      await field(individual, 'Gerätename').fill('Montage');
      await button(individual, 'Aktivieren und anmelden').click();
    }
    await activate(previousCode);
    await expect(individual.getByRole('alert')).toContainText('Anmeldung ungültig');
    await expect(individual.getByTestId('account-id')).toHaveCount(0);
    await activate(code);
    await expect(individual.getByTestId('account-id')).toHaveText(userId);
    await expect(field(individual, 'Aktiver Mandant').locator('option[value="' + tenantId + '"]')).toHaveCount(1);
    await field(individual, 'Aktiver Mandant').selectOption({ value: tenantId });
    await navigate(individual, 'Mandanten');
    await expect(individual.getByRole('heading', { name: tenantName })).toBeVisible();
    await expect(button(individual, 'Neues Anmeldekonto vorbereiten')).toHaveCount(0);
    await expect(field(individual, 'Konto-ID des neuen Mitglieds')).toHaveCount(0);

    // Tenant ownership by an ordinary platform account does not grant global account administration.
    await connect(reader, 'b');
    const readerId = await reader.getByTestId('account-id').innerText();
    await field(reader, 'Neuer Mandantenname').fill('Eigene Werkstatt ' + randomUUID().slice(0, 8));
    await button(reader, 'Mandant anlegen').click();
    await expect(reader.getByRole('status')).toHaveText('Mandant angelegt.');
    await expect(reader.getByText(/Neue Konten und Aktivierungscodes stellt ausschließlich/)).toBeVisible();
    await expect(button(reader, 'Neues Anmeldekonto vorbereiten')).toHaveCount(0);
    await reader.getByRole('button', { name: /^Mein Profil\b/ }).click();
    await expect(button(reader, 'Benutzerverwaltung')).toHaveCount(0);
    await button(page, 'Zur Mandantenverwaltung').click();
    const row = page.getByRole('listitem').filter({ has: page.getByText(userId, { exact: true }) });
    await expect(row.getByRole('button', { name: /^Entfernen:/ })).toBeVisible();

    // Reuse the already established personal session. Only its own tenant has an editor.
    await field(individual, 'Neuer Mandantenname').fill('Übergaben ' + randomUUID().slice(0, 8));
    await button(individual, 'Mandant anlegen').click();
    await expect(individual.getByRole('status')).toHaveText('Mandant angelegt.');
    await field(individual, 'Konto-ID des neuen Mitglieds').fill(readerId);
    await button(individual, 'Mitglied hinzufügen').click();
    await button(individual, 'Rollen und Rechte').click();
    const votes = individual.locator('select[name^="timetracking.transfer."]');
    await expect(votes).toHaveCount(4);
    const publication = individual.getByLabel('Auftragsunterlagen veröffentlichen und entziehen');
    await expect(individual.locator('#selected-member code')).toHaveText(readerId);
    await expect(publication).toHaveValue('inherit');
    await expect(publication.locator('option:checked')).toHaveText('Nicht erteilt');
    await button(individual, 'Neue Rolle').click();
    await expect(individual.locator('[value^="timetracking.transfer."]')).toHaveCount(0);
    await expect(individual.locator('[value="fieldservice.checklists.publish"]')).toHaveCount(0);
    await expect(publication).toHaveCount(0);
    await button(individual, 'Abbrechen').click();
    const payroll = individual.locator('select[name="timetracking.transfer.payroll.original.vote"]');
    await expect(payroll).toHaveValue('inherit');
    await payroll.selectOption('allow');
    await button(individual, 'Rechte speichern').click();
    await expect(individual.getByText('Aktuell wirksam · Lohnübergabe · bisherige Niederlassung abstimmen')).toBeVisible();
    const effective = individual.getByText('Aktuell wirksam · Lohnübergabe · bisherige Niederlassung abstimmen', { exact: true });
    const assigned = individual.getByText('Auftragsunterlagen veröffentlichen und entziehen · Zugewiesen.', { exact: false });
    await individual.getByRole('searchbox', { name: 'Rechte filtern' }).fill('Auftragsunterlagen');
    await publication.selectOption('allow');
    await button(individual, 'Rechte speichern').click();
    await expect(assigned).toBeVisible();
    await expect(effective).toBeVisible();
    await button(individual, 'Ansicht schließen').click();
    await button(individual, 'Rollen und Rechte').click();
    await expect(publication).toHaveValue('allow');
    await expect(payroll).toHaveValue('allow');
    await publication.selectOption('inherit');
    await button(individual, 'Rechte speichern').click();
    await expect(assigned).toHaveCount(0);
    await expect(publication).toHaveValue('inherit');
    await expect(effective).toBeVisible();
    await payroll.selectOption('inherit');
    await button(individual, 'Rechte speichern').click();
    await expect(individual.getByText('Aktuell wirksam · Keine zusätzlichen Rechte')).toBeVisible();
  } finally { await reader.close(); await individual.close(); }
});
