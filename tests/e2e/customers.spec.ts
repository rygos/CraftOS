import { navigate } from './navigation';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

declare const axe: typeof axeCore;

test('maintains customers, separate contacts and an archive after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByLabel(name, { exact: true });
  await page.goto('/mandanten');
  await field('Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button('Verbinden').click();
  await field('Neuer Mandantenname').fill('Vertrieb Nord');
  await button('Mandant anlegen').click();
  await navigate(page, 'Kundenstamm');
  await button('Kunde anlegen').click();
  await page.getByRole('combobox', { name: 'Kundenart', exact: true }).selectOption('business');
  await field('Kundennummer').fill('kd-41');
  await field('Kundenname').fill('Musterbau GmbH');
  for (const [index, name] of ['Ada Sommer', 'Uwe Winter'].entries()) {
    await button('Neuer Kontakt').click();
    const group = page.getByRole('group', { name: 'Kontakt ' + (index + 1), exact: true });
    await group.getByLabel('Name', { exact: true }).fill(name);
    await group.getByLabel('E-Mail').fill(index ? 'winter@example.test' : 'sommer@example.test');
  }
  await button('Kunde speichern').click();
  await expect(page.getByRole('heading', { name: 'Musterbau GmbH' })).toBeVisible();
  await button('Zur Kundenliste').click();
  await button('Musterbau GmbH').click();
  for (const name of ['Ada Sommer', 'Uwe Winter']) await expect(page.getByText(name, { exact: true })).toBeVisible();
  await button('Kontakt bearbeiten: Ada Sommer').click();
  await field('Telefon').fill('040 12345');
  await button('Kontakt speichern').click();
  await expect(page.getByText('040 12345', { exact: true })).toBeVisible();
  await button('Zur Kundenliste').click();
  await button('Kunde anlegen').click();
  await page.getByRole('combobox', { name: 'Kundenart', exact: true }).selectOption('prospect');
  await field('Kundennummer').fill('KD-41');
  await field('Kundenname').fill('Büro am Park');
  await field('Kontakt suchen').fill('Winter');
  await button('Kontakte finden').click();
  await button('Verknüpfen: Uwe Winter').click();
  await button('Kunde speichern').click();
  await expect(page.getByRole('alert')).toContainText('Kundennummer');
  await expect(field('Kundenname')).toHaveValue('Büro am Park');
  await field('Kundennummer').fill('I-42');
  await button('Kunde speichern').click();
  await expect(page.getByRole('heading', { name: 'Büro am Park' })).toBeVisible();
  await expect(page.getByText('Uwe Winter', { exact: true })).toBeVisible();
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  await page.addScriptTag({ content: axeCore.source });
  const violations = await page.evaluate(async () => {
    const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
    return report.violations.map(v => v.id);
  });
  expect(violations).toEqual([]);
  await button('Kunde archivieren').click();
  await button('Archivierung bestätigen').click();
  await button('Zur Kundenliste').click();
  await expect(button('Büro am Park')).toHaveCount(0);
  await page.getByRole('combobox', { name: 'Bestand', exact: true }).selectOption('archived');
  await button('Suchen').click();
  await button('Büro am Park').click();
  await button('Kunde reaktivieren').click();
  await expect(button('Kunde archivieren')).toBeVisible();
  await navigate(page, 'Abmelden');
  await expect(page.getByText('Uwe Winter', { exact: true })).toHaveCount(0);
});

test('paginates customers and replaces results when filters change after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const access = readFileSync(join(directory, 'a'), 'utf8').trim();
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByLabel(name, { exact: true });
  await page.goto('/mandanten');
  await field('Lokaler Zugang').fill(access);
  await button('Verbinden').click();
  await field('Neuer Mandantenname').fill('Kundensuche Nord');
  const created = page.waitForResponse(response => response.url().endsWith('/api/v1/tenants')
    && response.request().method() === 'POST' && response.status() === 201);
  await button('Mandant anlegen').click();
  const tenant = await (await created).json();
  await expect(field('Aktiver Mandant')).toHaveValue(tenant.id);

  const customers = `/api/v1/tenants/${tenant.id}/crm/customers`;
  const headers = { Authorization: `Bearer ${access}` };
  async function seed(number: string, name: string, kind = 'business', archived = false) {
    const response = await page.request.post(customers, {
      headers, data: { requestId: crypto.randomUUID(), customer: { number, name, kind } }
    });
    expect(response.status()).toBe(201);
    const { customer } = await response.json();
    if (archived) {
      const archive = await page.request.put(`${customers}/${customer.id}/archive`, {
        headers, data: { revision: customer.revision, archived: true }
      });
      expect(archive.status()).toBe(200);
    }
    return { id: customer.id as string, name };
  }

  await seed('NW-A', 'Nordwerk Archiv', 'business', true);
  await seed('NW-B', 'Nordwerk Archiv privat', 'private', true);
  await seed('SW-A', 'Südwerk Archiv', 'business', true);
  await seed('NW-P', 'Nordwerk Privat', 'private');
  await seed('SW-1', 'Südwerk');
  const matches = [];
  for (let i = 1; i <= 27; i++) matches.push(await seed(`NW-${i}`, `Nordwerk ${i}`));
  // The API pages by customer ID, independently of the display name.
  const names = matches.sort((a, b) => a.id.localeCompare(b.id)).map(customer => customer.name);

  await navigate(page, 'Kundenstamm');
  const rows = page.getByRole('table', { name: 'Kunden im gewählten Bestand' }).getByRole('rowheader');
  const more = button('Weitere Kunden laden');
  await field('Name oder Nummer').fill('Nordwerk');
  await page.getByRole('combobox', { name: 'Kundenart', exact: true }).selectOption('business');
  await button('Suchen').click();
  await expect(rows).toHaveText(names.slice(0, 25));
  await more.click();
  await expect(rows).toHaveText(names);
  await expect(more).toHaveCount(0);

  await field('Name oder Nummer').fill('NW-10');
  await button('Suchen').click();
  await expect(rows).toHaveText(['Nordwerk 10']);
  await field('Name oder Nummer').fill('NW-');
  await page.getByRole('combobox', { name: 'Bestand', exact: true }).selectOption('archived');
  await button('Suchen').click();
  await expect(rows).toHaveText(['Nordwerk Archiv']);
  await expect(more).toHaveCount(0);
});
