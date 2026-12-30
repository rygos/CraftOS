import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import axeCore from 'axe-core';
import { navigate } from './navigation';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });

async function connect(page: Page) {
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(process.env.CRAFTOS_E2E_ACCOUNTS!, 'a'), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await expect(page.getByTestId('account-id')).toBeVisible();
}

async function audit(page: Page) {
  await page.addScriptTag({ content: axeCore.source });
  const result = await page.evaluate(async () => {
    await document.fonts.ready;
    await Promise.all(document.getAnimations().map(anim => anim.finished.catch(() => {})));
    const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
    const main = document.querySelector('main')!;
    return {
      overflow: document.documentElement.scrollWidth > window.innerWidth || main.scrollWidth > main.clientWidth,
      violations: report.violations.map(v => ({ id: v.id, nodes: v.nodes.map(n => n.target) }))
    };
  });
  expect(result).toEqual({ overflow: false, violations: [] });
}

test('opens the responsive dashboard and persists the profile theme after migration', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'light', reducedMotion: 'reduce' });
  await connect(page);
  const theme = page.getByRole('switch', { name: 'Dunkelmodus' });
  await expect(theme).not.toBeChecked();
  await page.getByLabel('Neuer Mandantenname').fill('Planung Nord');
  await button(page, 'Mandant anlegen').click();
  await expect(page.getByTestId('tenant-id')).toBeVisible();
  await navigate(page, 'Übersicht');
  await expect(page.getByRole('heading', { name: 'Gesellschaft für Angebote' })).toBeVisible();
  await expect(page.getByText('Im aktiven Kundenstamm gibt es noch keine Einträge.')).toBeVisible();
  await audit(page);
  await page.evaluate(() => { document.documentElement.style.fontSize = '200%'; });
  await page.setViewportSize({ width: 1280, height: 750 });
  await expect(theme).toBeInViewport({ ratio: 1 });
  await expect(page.getByRole('button', { name: /^Mein Profil\b/ })).toBeInViewport({ ratio: 1 });
  await audit(page);
  await page.evaluate(() => { document.documentElement.style.removeProperty('font-size'); });
  await button(page, 'Navigation einklappen').click();
  await expect(button(page, 'Übersicht')).toHaveAttribute('aria-current', 'page');
  await page.keyboard.press('Control+k');
  await expect(page.getByRole('searchbox', { name: 'Suchbegriff' })).toBeFocused();
  await button(page, 'Navigation ausklappen').click();
  await navigate(page, 'Übersicht');
  await theme.press('Space');
  await expect(theme).toBeChecked();
  await expect(theme).toBeEnabled();
  await page.setViewportSize({ width: 320, height: 660 });
  await expect(button(page, 'Einrichtung öffnen')).toBeVisible();
  await audit(page);
  const main = page.getByRole('main');
  await main.evaluate(el => el.scrollTo(0, el.scrollHeight));
  await expect(page.getByRole('switch', { name: 'Dunkelmodus' })).toBeInViewport({ ratio: 1 });
  const menu = button(page, 'Menü öffnen');
  await menu.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Navigation' });
  await expect(dialog).toBeVisible();
  await expect(button(page, 'Menü schließen')).toBeFocused();
  await audit(page);
  await page.keyboard.press('Escape');
  await expect(dialog).toHaveCount(0);
  await expect(menu).toBeFocused();
  await menu.click();
  await page.setViewportSize({ width: 1280, height: 780 });
  await expect(dialog).toHaveCount(0);
  await expect(page.getByRole('main')).toBeFocused();
  await expect(page.getByRole('navigation', { name: 'Hauptnavigation' })).toHaveCount(1);
  await page.setViewportSize({ width: 320, height: 660 });
  await navigate(page, 'Kundenstamm');
  await expect(page.getByRole('heading', { name: 'Kunden finden' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Kunden finden' })).toBeFocused();
  await expect(page.getByRole('heading', { name: 'Kunden finden' })).toBeInViewport({ ratio: 1 });
  await navigate(page, 'Abmelden');
  await expect(theme).not.toBeChecked();
  await connect(page);
  await expect(theme).toBeChecked();
  await theme.click();
  await expect(theme).not.toBeChecked();
  await expect(theme).toBeEnabled();
  await navigate(page, 'Abmelden');
});

test('recovers from a partial overview and a rejected profile update after migration', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'light' });
  await connect(page);
  const theme = page.getByRole('switch', { name: 'Dunkelmodus' });
  const previous = await theme.isChecked();
  await page.route('**/api/v1/users/me', route => route.fulfill({ status: 409 }), { times: 1 });
  await theme.click();
  await expect(page.getByRole('alert')).toContainText('Ihr Profil hat sich geändert');
  await expect(theme).toBeChecked({ checked: previous });
  await page.getByLabel('Neuer Mandantenname').fill('Planung West');
  await button(page, 'Mandant anlegen').click();
  await expect(page.getByTestId('tenant-id')).toBeVisible();
  const summary = '**/crm/customers/summary';
  await page.route(summary, route => route.fulfill({ status: 503, body: 'internal details' }));
  await navigate(page, 'Übersicht');
  await expect(page.getByRole('alert')).toContainText('nicht vollständig geladen');
  await expect(page.getByText('internal details')).toHaveCount(0);
  const shortcuts = page.getByRole('navigation', { name: 'Schnellzugriff' });
  await expect(shortcuts.getByRole('button')).toHaveCount(5);
  await expect(button(page, 'Eigene Zeiten öffnen')).toBeEnabled();
  await expect(button(page, 'Einrichtung öffnen')).toBeVisible();
  await page.unroute(summary);
  await button(page, 'Erneut versuchen').click();
  await expect(page.getByRole('heading', { name: 'Kundenstruktur' })).toBeVisible();
  await expect(page.getByRole('alert')).toHaveCount(0);
  await page.route(summary, route => route.fulfill({ status: 403 }));
  await button(page, 'Übersicht aktualisieren').click();
  await expect(page.getByRole('alert')).toContainText('nicht erlaubt');
  await expect(page.getByRole('heading', { name: 'Kundenstruktur' })).toHaveCount(0);
  await expect(page.getByLabel('Aktiver Mandant')).toHaveValue('');
  await expect(shortcuts).toHaveCount(0);
});
