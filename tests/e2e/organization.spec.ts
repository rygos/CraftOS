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
  await button('Unternehmensstruktur').click();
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
  await button('Abmelden').click();
  await expect(page.getByText('Zentrale Bremen', { exact: true })).toHaveCount(0);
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
    await button(page, 'Unternehmensstruktur').click();
    await button(page, 'Neue Gesellschaft').click();
    await page.getByLabel('Firmenname').fill('Partner KG');
    await page.getByLabel('Rechtsform').fill('KG');
    await page.getByLabel('Sitz').fill('Bamberg');
    await button(page, 'Gesellschaft speichern').click();
    await button(reader, 'Aktualisieren').click();
    await reader.getByLabel('Aktiver Mandant').selectOption({ value: id });
    await button(reader, 'Unternehmensstruktur').click();
    await expect(reader.getByText('Keine Gesellschaft freigegeben.')).toBeVisible();
    const grants = page.getByText('Lesefreigaben für diese Gesellschaft');
    await grants.click();
    await button(page, 'Lesen erlauben').click();
    await expect(page.getByRole('status')).toHaveText('Lesefreigabe erteilt.');
    await button(reader, 'Aktualisieren').click();
    await button(reader, 'Partner KG').click();
    await expect(reader.getByText('Bamberg')).toBeVisible();
    await expect(button(reader, 'Gesellschaft bearbeiten')).toHaveCount(0);
    await grants.click();
    await button(page, 'Freigabe entziehen').click();
    await expect(page.getByRole('status')).toHaveText('Lesefreigabe entzogen.');
    await button(reader, 'Aktualisieren').click();
    await expect(reader.getByText('Keine Gesellschaft freigegeben.')).toBeVisible();
    await expect(reader.getByText('Bamberg')).toHaveCount(0);
  } finally { await reader.close(); }
});
