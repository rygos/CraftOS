import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { navigate } from './navigation';

declare const axe: typeof axeCore;

test('checks a supplier on the order date, expires the discount and withdraws it on mobile after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const click = (name: string) => button(name).click();
  const field = (name: string) => page.getByLabel(name, { exact: true });
  const fill = (name: string, value: string) => field(name).fill(value);
  await page.goto('/mandanten');
  await fill('Lokaler Zugang', readFileSync(join(directory, 'a'), 'utf8').trim());
  await click('Verbinden');
  await fill('Neuer Mandantenname', 'Rahmenwerk Einkauf');
  await click('Mandant anlegen');
  await navigate(page, 'Unternehmensstruktur');
  await click('Neue Gesellschaft');
  await fill('Firmenname', 'Rahmenwerk GmbH');
  await fill('Rechtsform', 'GmbH');
  await fill('Sitz', 'Kiel');
  await click('Gesellschaft speichern');
  await expect(page.getByRole('heading', { name: 'Rahmenwerk GmbH', exact: true })).toBeVisible();
  await navigate(page, 'Lieferanten');
  await click('Lieferant anlegen');
  await fill('Lieferantennummer', 'kw-42');
  await fill('Firmenname', 'Küstenwerk');
  await fill('Straße und Hausnummer', 'Am Steg 5');
  await fill('Postleitzahl', '24103');
  await fill('Ort', 'Kiel');
  await click('Speichern');
  await expect(page.getByRole('heading', { name: 'Küstenwerk' })).toBeVisible();
  const on = await field('Bestelldatum').inputValue();
  const next = new Date(on + 'T00:00:00Z');
  next.setUTCDate(next.getUTCDate() + 1);
  await click('Bewerten');
  for (const [name, value] of [['Qualität', '5'], ['Termintreue', '4'], ['Service', '5']]) {
    await page.getByRole('combobox', { name, exact: true }).selectOption(value);
  }
  await fill('Begründung', 'Ware in sehr gutem Zustand');
  await click('Speichern');
  await expect(page.getByText('4,67', { exact: true })).toBeVisible();
  await click('Neuer Vertrag');
  await fill('Vertragsnummer', 'rv-7');
  await fill('Gültig bis', on);
  await fill('Rabatt in Prozent', '7,5');
  await fill('Sonderkonditionen', 'Lieferung frei Baustelle');
  await fill('Vertragsgrund', 'Projektvertrag');
  await click('Speichern');
  const discount = page.getByText('7,50 %', { exact: true });
  await expect(discount).toBeVisible();
  await page.setViewportSize({ width: 320, height: 720 });
  const theme = page.getByRole('switch', { name: 'Dunkelmodus' });
  const original = await theme.isChecked();
  const system = await page.locator('html').getAttribute('data-appearance') === 'system';
  try {
    if (system) await page.emulateMedia({ colorScheme: 'dark' });
    else if (!original) await theme.click();
    await expect(theme).toBeChecked();
    await expect(theme).toBeEnabled();
    await page.addScriptTag({ content: axeCore.source });
    const audit = await page.evaluate(async () => {
      const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
      return report.violations.map(v => ({ rule: v.id, elements: v.nodes.map(node => node.target) }));
    });
    expect(audit).toEqual([]);
    expect(await page.getByRole('main').evaluate(el => el.scrollWidth - el.clientWidth)).toBe(0);
  } finally {
    if (system) await page.emulateMedia({ colorScheme: null });
    else if (await theme.isChecked() !== original) await theme.click();
    await expect(theme).toBeChecked({ checked: original });
    await expect(theme).toBeEnabled();
  }
  await page.setViewportSize({ width: 1440, height: 1100 });
  const refresh = button('Aktualisieren');
  await refresh.scrollIntoViewIfNeeded();
  const position = await refresh.boundingBox();
  let release!: () => void;
  const pending = new Promise<void>(resolve => { release = resolve; });
  await page.route('**/purchasing/companies/*/suppliers/*?on=*', async route => {
    await pending;
    await route.abort('failed');
  }, { times: 1 });
  try {
    await refresh.click();
    await expect(page.getByText('Bitte warten …', { exact: true })).toBeVisible();
    await expect(refresh).toBeDisabled();
    await expect(refresh).toBeFocused();
    await page.keyboard.press('Enter');
    expect(await refresh.boundingBox()).toEqual(position);
  } finally {
    release();
  }
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(button('Aktualisieren')).toBeFocused();
  await click('Aktualisieren');
  await expect(page.getByRole('alert')).toHaveCount(0);
  await expect(button('Aktualisieren')).toBeEnabled();
  await page.setViewportSize({ width: 320, height: 720 });
  await fill('Bestelldatum', next.toISOString().slice(0, 10));
  await expect(discount).toHaveCount(0);
  await click('Stand anzeigen');
  await expect(page.getByText(/gilt kein Rahmenvertrag/)).toBeVisible();
  await fill('Bestelldatum', on);
  await click('Stand anzeigen');
  await expect(discount).toBeVisible();
  await click('Aufheben');
  await fill('Grund der Aufhebung', 'Auftrag aufgehoben');
  const withdrawals: string[] = [];
  page.on('request', request => {
    if (request.method() === 'POST' && request.url().endsWith('/agreements')) withdrawals.push(request.url());
  });
  await field('Grund der Aufhebung').press('Enter');
  await page.keyboard.press('Tab');
  await expect(button('Abbrechen')).toBeFocused();
  expect(withdrawals).toHaveLength(0);
  await page.keyboard.press('Tab');
  await expect(button('Aufhebung bestätigen')).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByText(/gilt kein Rahmenvertrag/)).toBeVisible();
  expect(withdrawals).toHaveLength(1);
  await page.getByText('Alle Vertragsfassungen (2)').click();
  await expect(page.getByText('Aufgehoben', { exact: true })).toBeVisible();
  await click('Zum Verzeichnis');
  await fill('Lieferant, Nummer oder Ort', 'KW-42');
  await click('Suchen');
  await expect(page.locator('#supplier-suggestions option[value="KW-42"]')).toHaveCount(1);
  await click('Küstenwerk');
  await expect(page.getByText('4,67', { exact: true })).toBeVisible();
  await expect(page.getByText(/gilt kein Rahmenvertrag/)).toBeVisible();
});
