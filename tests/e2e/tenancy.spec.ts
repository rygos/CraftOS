import { navigate } from './navigation';
import { expect, test } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import axeCore from 'axe-core';

test('manages a tenant and withdraws access after migration', async ({ browser, page }) => {
  const accounts = process.env.CRAFTOS_E2E_ACCOUNTS!;
  const second = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  async function connect(tab: typeof page, name: string) {
    await tab.goto('/mandanten');
    const field = tab.getByLabel('Lokaler Zugang');
    await expect(field).toBeVisible();
    await field.fill(readFileSync(join(accounts, name), 'utf8').trim());
    await tab.getByRole('button', { name: 'Verbinden' }).click();
    await expect(tab.getByText('Meine Konto-ID')).toBeVisible();
  }
  try {
    await connect(second, 'b');
    const user = await second.getByTestId('account-id').innerText();
    await connect(page, 'a');
    // The creation response is authoritative even when discovery is unavailable.
    const collection = '**/api/v1/tenants';
    await page.route(collection, route => route.request().method() === 'GET'
      ? route.abort('failed') : route.continue());
    const created = page.waitForResponse(response => response.url().endsWith('/api/v1/tenants')
      && response.request().method() === 'POST' && response.status() === 201);
    await page.getByLabel('Neuer Mandantenname').fill('Werkstatt Nord');
    await page.getByRole('button', { name: 'Mandant anlegen' }).click();
    const confirmed = await (await created).json();
    await expect(page.getByRole('status')).toHaveText('Mandant angelegt.');
    await expect(page.getByLabel('Aktiver Mandant')).toHaveValue(confirmed.id);
    await expect(page.getByLabel('Anzeigename')).toHaveValue('Werkstatt Nord');
    await page.unroute(collection);
    await page.getByRole('button', { name: 'Aktualisieren' }).click();
    await expect(page.getByRole('status')).toHaveText('Zugehörigkeiten aktualisiert.');
    await expect(page.getByLabel('Aktiver Mandant')).toHaveValue(confirmed.id);
    await page.getByLabel('Anzeigename').fill('Werkstatt Süd');
    await page.getByRole('button', { name: 'Name speichern' }).click();
    await expect(page.getByRole('heading', { name: 'Werkstatt Süd' })).toBeVisible();
    await page.getByLabel('Konto-ID des neuen Mitglieds').fill(user);
    const response = page.waitForResponse(item => item.url().includes('/members/' + user) &&
      item.request().method() === 'PUT' && item.status() === 200);
    await page.getByRole('button', { name: 'Mitglied hinzufügen' }).click();
    const added = await (await response).json();
    const identity = added.memberIdentities.find((item: { id: string }) => item.id === user);
    expect(identity.displayName).toBeTruthy();
    expect(identity.handle).toBeTruthy();
    const row = page.getByRole('listitem').filter({ has: page.getByText(user, { exact: true }) });
    await expect(row.getByText(identity.displayName, { exact: true })).toBeVisible();
    await expect(row.getByText('Benutzername: ' + identity.handle)).toBeVisible();
    const remove = row.getByRole('button', { name: `Entfernen: ${identity.displayName} (${identity.handle}), ${user}` });
    await remove.focus();
    await expect(remove).toBeFocused();
    await expect(remove).toBeVisible();
    await second.getByRole('button', { name: 'Aktualisieren' }).click();
    const tenantId = await page.getByTestId('tenant-id').innerText();
    await second.getByLabel('Aktiver Mandant').selectOption({ value: tenantId });
    await navigate(second, 'Mandanten');
    await expect(second.getByRole('heading', { name: 'Werkstatt Süd' })).toBeVisible();
    await expect(second.getByLabel('Anzeigename')).toHaveCount(0);
    await page.setViewportSize({ width: 320, height: 720 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({ content: axeCore.source });
    expect(await page.evaluate(async () => {
      const axe = (window as Window & { axe?: typeof import('axe-core') }).axe;
      if (!axe) throw new Error('axe did not load');
      return (await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] })).violations.map(v => v.id);
    })).toEqual([]);
    await remove.click();
    await expect(remove).toHaveCount(0);
    await second.getByRole('button', { name: 'Aktualisieren' }).click();
    await expect(second.getByRole('status')).toHaveText('Zugehörigkeiten aktualisiert.');
    await expect(second.getByLabel('Aktiver Mandant').locator('option[value="' + tenantId + '"]')).toHaveCount(0);
    await expect(second.getByText('Werkstatt Süd')).toHaveCount(0);
    await navigate(page, 'Abmelden');
    await expect(page.getByLabel('Lokaler Zugang')).toHaveValue('');
    await expect(page.getByText('Werkstatt Süd')).toHaveCount(0);
  } finally { await second.close(); }
});
