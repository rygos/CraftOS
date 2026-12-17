import { navigate } from './navigation';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;

test('links a building tree and a tenant change to the same property after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByRole('textbox', { name, exact: true });
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button('Verbinden').click();
  await field('Neuer Mandantenname').fill('Immobilien Nord');
  await button('Mandant anlegen').click();
  await navigate(page, 'Kundenstamm');
  for (const [number, name] of [['N-1', 'Ute Mai'], ['N-2', 'Jan Juni'], ['N-3', 'Hofbau']]) {
    await button('Kunde anlegen').click();
    await field('Kundennummer').fill(number);
    await field('Kundenname').fill(name);
    await button('Kunde speichern').click();
    await expect(page.getByRole('heading', { name })).toBeVisible();
    if (number !== 'N-3') await button('Zur Kundenliste').click();
  }
  await button('Immobilien').click();
  await button('Immobilie anlegen').click();
  await field('Objektnummer').fill('O-10');
  await field('Objektname').fill('Hof Süd');
  await button('Immobilie speichern').click();
  for (const [add, name] of [['Gebäude hinzufügen', 'Haus A'], ['Geschoss hinzufügen: Haus A', 'EG'],
    ['Raum hinzufügen: EG', 'Werkstatt']]) {
    await button(add).click();
    await field('Bezeichnung').fill(name);
    await button('Eintrag speichern').click();
    await expect(page.getByText(name, { exact: true })).toBeVisible();
  }
  for (const [party, since] of [['Ute Mai', '2025-01-01'], ['Jan Juni', '2025-06-01']]) {
    await button('Beziehung ändern').click();
    await page.getByRole('combobox', { name: 'Objektrolle' }).selectOption('tenant');
    await page.getByLabel('Gültig ab').fill(since);
    await page.getByRole('searchbox', { name: 'Kunde suchen' }).fill(party);
    await button('Kunden finden').click();
    await button('Wählen: ' + party).click();
    await button('Beziehung speichern').click();
    await expect(page.getByRole('status')).toContainText('Beziehung gespeichert');
  }
  await button('Zur Objektliste').click();
  await button('Hof Süd').click();
  await expect(page.getByText('Jan Juni', { exact: true })).toBeVisible();
  await page.getByText('Bisherige Beziehungen').click();
  await expect(page.getByText('Ute Mai', { exact: true })).toBeVisible();
  await button('Angebotsbetreff anzeigen').click();
  await expect(page.getByText('Angebot für Hofbau · Hof Süd (O-10)', { exact: true })).toBeVisible();
  await button('Einsatzort anzeigen').click();
  await expect(page.getByText('O-10 · Hof Süd · Kunde N-3', { exact: true })).toBeVisible();
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  const violations = await page.evaluate(async () => {
    const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
    return report.violations.map(v => v.id);
  });
  expect(violations).toEqual([]);
  await navigate(page, 'Abmelden');
  await expect(page.getByText('Werkstatt', { exact: true })).toHaveCount(0);
});
