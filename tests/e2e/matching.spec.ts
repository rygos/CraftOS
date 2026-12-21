import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { navigate } from './navigation';

declare const axe: typeof axeCore;

test('matches receipts once, holds a price discrepancy and traces the actual project cost after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const click = (name: string) => button(name).click();
  const post = button('Abgleich bestätigen');
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await click('Verbinden');
  await expect(page.locator('#my-tenants')).toBeVisible();
  const company = button('Elektro · Auftragsprüfung 207');
  while (!await company.isVisible() && await button('Weitere Mandanten').isVisible()) {
    const total = await page.locator('.choice-list li').count();
    await click('Weitere Mandanten');
    await expect.poll(() => page.locator('.choice-list li').count()).toBeGreaterThan(total);
  }
  await company.click();
  await navigate(page, 'Rechnungen');
  await click('Einkauf');
  await click('Abgleichen RE-207-B');
  await expect(page.locator('#invoice-match')).toBeFocused();
  await expect(page.getByText('Klärung erforderlich', { exact: true })).toBeVisible();
  await expect(page.getByText('+6,00 EUR', { exact: true })).toBeVisible();
  await page.setViewportSize({ width: 1050, height: 973 });
  const item = page.getByRole('rowheader').filter({ hasText: 'Montageschiene 25 mm' });
  await expect(item).toBeVisible();
  for (const word of ['Montageschiene', 'Rechnungsposition']) {
    const lines = await item.getByText(new RegExp('^' + word)).evaluate(async (label, text) => {
      await document.fonts.ready;
      const node = label.firstChild;
      if (!(node instanceof Text)) throw new Error('Expected item label');
      const range = document.createRange();
      range.setStart(node, 0);
      range.setEnd(node, text.length);
      return range.getClientRects().length;
    }, word);
    expect(lines, word).toBe(1);
  }
  await expect(post).toHaveCount(0);
  await click('Zum Einkauf');
  const theme = page.getByRole('switch', { name: 'Dunkelmodus' });
  const original = await theme.isChecked();
  const preference = await page.locator('html').getAttribute('data-appearance');
  try {
    if (preference === 'system') await page.emulateMedia({ colorScheme: 'dark' });
    else if (!original) await theme.click();
    await expect(theme).toBeChecked();
    await expect(theme).toBeEnabled();
    await page.setViewportSize({ width: 320, height: 720 });
    await click('Abgleichen RE-207-A');
    await expect(page.getByText('LS-207/1 · 7 STK')).toBeVisible();
    await expect(page.getByText('LS-207/2 · 5 STK')).toBeVisible();
    await expect(page.getByText('AU-207 · Montage der Kabelwege')).toBeVisible();
    await expect(post).toBeDisabled();
    expect(await page.getByRole('main').evaluate(el => el.scrollWidth - el.clientWidth)).toBe(0);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => (await axe.run({
      runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'],
    })).violations.map(v => v.id))).toEqual([]);
    const confirm = page.getByRole('checkbox', { name: /Ich habe Lieferant/ });
    await confirm.focus();
    await page.keyboard.press('Space');
    await page.keyboard.press('Tab');
    await expect(post).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page.getByText('Abgleich bestätigt', { exact: true })).toBeVisible();
    await expect(post).toHaveCount(0);
    await click('Erneut prüfen');
    await expect(page.getByText('Belege erneut geprüft.')).toBeVisible();
    await expect(page.getByText('In Prüfung', { exact: true })).toBeVisible();
    await click('Zum Einkauf');
    await expect(page.getByText('Abgleich erfasst', { exact: true })).toBeVisible();
    await click('Ansehen RE-207-A');
    await expect(page.getByText('Abgleich bestätigt', { exact: true })).toBeVisible();
    await navigate(page, 'Projekte & Aufträge');
    await click('Speicher am Kai');
    await page.getByRole('combobox', { name: 'Projektbereich' }).selectOption('values');
    const cost = page.getByRole('listitem').filter({ hasText: 'Rechnung RE-207-A · Position 1 · Auftrag AU-207' });
    await expect(cost).toHaveCount(1);
    await expect(cost).toContainText('111,00 EUR');
    await expect(cost).toContainText('LS-207/1 · 7 STK, LS-207/2 · 5 STK');
    await expect(cost.getByRole('button', { name: /Korrigieren/ })).toHaveCount(0);
  } finally {
    if (preference === 'system') await page.emulateMedia({ colorScheme: null });
    else if (await theme.isChecked() !== original) await theme.click();
    await expect(theme).toBeChecked({ checked: original });
    await expect(theme).toBeEnabled();
    await expect(page.locator('html')).toHaveAttribute('data-appearance', preference ?? '');
  }
});
