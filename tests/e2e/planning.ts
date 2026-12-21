import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { navigate } from './navigation';

declare const axe: typeof axeCore;

export async function openPlanning(page: Page, tenant: string, destination: string, account = 'a') {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(directory, account), 'utf8').trim());
  await button('Verbinden').click();
  await expect(page.locator('#my-tenants')).toBeVisible();
  while (!await button(tenant).isVisible() && await button('Weitere Mandanten').isVisible()) {
    const total = await page.locator('.choice-list li').count();
    await button('Weitere Mandanten').click();
    await expect.poll(() => page.locator('.choice-list li').count()).toBeGreaterThan(total);
  }
  await button(tenant).click();
  await navigate(page, destination);
  return button;
}

export async function checkPlanning(page: Page) {
  await page.addScriptTag({ content: axeCore.source });
  const defects = await page.evaluate(async () => (await axe.run()).violations.map(v => v.id));
  expect(defects).toEqual([]);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth
    && [...document.querySelectorAll('main')].every(m => m.scrollWidth <= m.clientWidth))).toBe(true);
}
