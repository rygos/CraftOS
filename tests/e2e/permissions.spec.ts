import { navigate } from './navigation';
import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });

test('delegates an action and withdraws it for an active account after migration', async ({ browser, page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS!;
  const member = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    for (const [tab, file] of [[page, 'a'], [member, 'b']] as const) {
      await tab.goto('/mandanten');
      await tab.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, file), 'utf8').trim());
      await button(tab, 'Verbinden').click();
      await expect(tab.getByTestId('account-id')).toBeVisible();
    }
    await expect(button(member, 'Netzregeln')).toHaveCount(0);
    await expect(button(member, 'Sicherheit')).toHaveCount(0);
    await navigate(page, 'Sicherheit');
    await button(page, 'Netzregeln').focus();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: 'Netzregeln' })).toBeFocused();
    await page.getByLabel('Gesperrte Netze').fill('127.0.0.1/32');
    await button(page, 'Netzregeln speichern').click();
    await expect(page.getByRole('alert')).toContainText('Ihr aktueller Zugang');
    await page.getByLabel('Gesperrte Netze').fill('192.0.2.0/24');
    await button(page, 'Netzregeln speichern').click();
    await expect(page.getByRole('status')).toHaveText('Netzregeln gespeichert.');
    await page.getByLabel('Gesperrte Netze').clear();
    await button(page, 'Netzregeln speichern').click();
    await expect(page.getByRole('status')).toHaveText('Netzregeln gespeichert.');
    await button(page, 'Schließen').click();
    await expect(button(page, 'Netzregeln')).toBeFocused();

    await navigate(page, 'Mandanten');
    await page.getByLabel('Neuer Mandantenname').fill('Zentrale West');
    await button(page, 'Mandant anlegen').click();
    const id = await page.getByTestId('tenant-id').innerText();
    await page.getByLabel('Konto-ID des neuen Mitglieds').fill(await member.getByTestId('account-id').innerText());
    await button(page, 'Mitglied hinzufügen').click();
    await button(page, 'Rollen und Rechte').click();
    await expect(page.getByRole('heading', { name: 'Rollen und Rechte' })).toBeFocused();
    const roleHelp = button(page, 'Hilfe: Rollen und Rechte');
    await roleHelp.focus();
    await page.keyboard.press('Enter');
    await expect(roleHelp).toHaveAttribute('aria-expanded', 'true');
    await expect(page.getByText('deren Lesefreigabe wird getrennt eingerichtet.', {exact: false})).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(roleHelp).toBeFocused();
    await expect(roleHelp).toHaveAttribute('aria-expanded', 'false');
    await expect(page.locator('[name^="timetracking.transfer."]')).toHaveCount(0);
    await expect(page.locator('[name="fieldservice.checklists.publish"]')).toHaveCount(0);
    await button(page, 'Neue Rolle').click();
    await expect(page.locator('[value="fieldservice.checklists.publish"]')).toHaveCount(0);
    await expect(page.locator('[value^="timetracking.transfer."]')).toHaveCount(0);
    await page.getByLabel('Rollenname').fill('Koordination');
    await button(page, 'Hilfe: Rolle bearbeiten').click();
    await expect(page.getByLabel('Rollenname')).toHaveValue('Koordination');
    await expect(button(page, 'Rolle speichern')).toBeVisible();
    await page.keyboard.press('Escape');
    await page.getByRole('checkbox', { name: 'Mandant umbenennen' }).check();
    const filter = page.getByRole('searchbox', { name: 'Rechte filtern' });
    await filter.fill('Kalkulation und Angebote');
    await expect(page.getByRole('checkbox', { name: 'Mandant umbenennen' })).toBeHidden();
    await expect(page.getByRole('checkbox', { name: 'Angebote erstellen' })).toBeVisible();
    await filter.press('Enter');
    await expect(page.getByLabel('Rollenname')).toHaveValue('Koordination');
    await button(page, 'Rolle speichern').click();
    await expect(page.locator('#selected-member code')).toHaveText(await member.getByTestId('account-id').innerText());
    await page.getByRole('checkbox', { name: 'Koordination' }).check();
    await button(page, 'Rechte speichern').click();
    await expect(page.getByText('Aktuell wirksam · Mandant umbenennen')).toBeVisible();

    await button(member, 'Aktualisieren').click();
    await member.getByLabel('Aktiver Mandant').selectOption(id);
    await navigate(member, 'Mandanten');
    await member.getByLabel('Anzeigename').fill('Zentrale Süd');
    await button(member, 'Name speichern').click();
    await expect(member.getByRole('heading', { name: 'Zentrale Süd' })).toBeVisible();
    await expect(button(member, 'Rollen und Rechte')).toHaveCount(0);
    await expect(button(member, 'Hilfe: Rollen und Rechte')).toHaveCount(0);
    await expect(button(member, 'Hilfe: Persönliche Rechte')).toHaveCount(0);
    await expect(button(member, 'Mitglied hinzufügen')).toHaveCount(0);

    await page.getByLabel('Mandant umbenennen').selectOption('deny');
    await page.getByLabel('Gruppen bearbeiten').selectOption('allow');
    await filter.fill('kein Treffer');
    await expect(page.getByLabel('Gruppen bearbeiten')).toBeHidden();
    await button(page, 'Filter löschen').click();
    await expect(page.getByLabel('Gruppen bearbeiten')).toHaveValue('allow');
    await filter.fill('Angebote');
    await button(page, 'Rechte speichern').click();
    await expect(page.getByText('Aktuell wirksam · Gruppen bearbeiten')).toBeVisible();
    await page.setViewportSize({ width: 320, height: 720 });
    await button(page, 'Hilfe: Persönliche Rechte').click();
    await expect(page.getByText('Sperren hat Vorrang auch gegenüber einer Rolle.', {exact:false})).toBeVisible();
    await expect(page.getByText('Aktuell wirksam · Gruppen bearbeiten')).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => (await axe.run({
      runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']
    })).violations.map(v => v.id))).toEqual([]);

    await button(member, 'Aktualisieren').click();
    await expect(member.getByText('Sie können Unternehmensgruppen bearbeiten.')).toBeVisible();
    await expect(button(member, 'Name speichern')).toHaveCount(0);
    await navigate(member, 'Unternehmensstruktur');
    await expect(button(member, 'Neue Gesellschaft')).toHaveCount(0);
    await button(member, 'Neue Gruppe').click();
    await member.getByLabel('Gruppenname').fill('Westverbund');
    await button(member, 'Gruppe speichern').click();
    await expect(member.getByText('Westverbund', { exact: true })).toBeVisible();
  } finally { await member.close(); }
});
