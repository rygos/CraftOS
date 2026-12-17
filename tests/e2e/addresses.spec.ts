import { navigate } from './navigation';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;

test('separates selected addresses and commercial parties after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByRole('textbox', { name, exact: true });
  const choice = (name: string) => page.getByRole('combobox', { name, exact: true });
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button('Verbinden').click();
  await field('Neuer Mandantenname').fill('Wohnbau Mitte');
  await button('Mandant anlegen').click();
  await navigate(page, 'Kundenstamm');
  for (const [number, name] of [['B-10', 'Hausdienst'], ['B-20', 'Eigentum West'], ['B-30', 'Hofbau KG']]) {
    await button('Kunde anlegen').click();
    await choice('Kundenart').selectOption('business');
    await field('Kundennummer').fill(number);
    await field('Kundenname').fill(name);
    await button('Kunde speichern').click();
    await expect(page.getByRole('heading', { name })).toBeVisible();
    if (number !== 'B-30') await button('Zur Kundenliste').click();
  }
  await button('Adressen und Geschäftsrollen').click();
  for (const [kind, street] of [['billing', 'Am Park 8'], ['site', 'Weg 12']]) {
    await button('Adresse anlegen').click();
    await choice('Adressart').selectOption(kind);
    await field('Straße und Hausnummer').fill(street);
    await field('Postleitzahl').fill('01234');
    await field('Ort').fill('Dresden');
    await button('Adresse speichern').click();
    await expect(page.getByText(street, { exact: true })).toBeVisible();
  }
  await button('Auswahl bearbeiten').click();
  await choice('Rechnungsadresse').selectOption({ index: 1 });
  await choice('Baustellenadresse').selectOption({ index: 1 });
  await expect(choice('Lieferadresse').getByRole('option')).toHaveCount(1);
  for (const [role, name] of [['principal', 'Hofbau KG'], ['owner', 'Eigentum West'], ['recipient', 'Hausdienst']]) {
    await choice('Geschäftsrolle').selectOption(role);
    await page.getByRole('searchbox', { name: 'Partei suchen' }).fill(name);
    await button('Parteien finden').click();
    await button('Zuordnen: ' + name).click();
  }
  await button('Auswahl speichern').click();
  await expect(page.getByRole('status')).toContainText('Auswahl gespeichert');
  await button('Zurück zum Kunden').click();
  await button('Adressen und Geschäftsrollen').click();
  await expect(page.getByText('Ausgewählt', { exact: true })).toHaveCount(2);
  const parties = page.getByRole('region', { name: 'Geschäftsrollen', exact: true });
  for (const name of ['Hofbau KG', 'Eigentum West', 'Hausdienst']) await expect(parties).toContainText(name);
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  const violations = await page.evaluate(async () => {
    const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
    return report.violations.map(v => v.id);
  });
  expect(violations).toEqual([]);
  await button('Adresse bearbeiten: Am Park 8').click();
  await field('Straße und Hausnummer').fill('Am Park 9');
  await button('Adresse speichern').click();
  await expect(page.getByText('Am Park 9', { exact: true })).toBeVisible();
  await expect(page.getByText('Ausgewählt', { exact: true })).toHaveCount(2);
  await navigate(page, 'Abmelden');
  await expect(page.getByText('Am Park 9', { exact: true })).toHaveCount(0);
});
