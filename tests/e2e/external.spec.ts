import { expect, test } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

test('uses all four configured providers without local test credentials after providers migration', async ({ page }) => {
  const inputs = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!inputs) throw new Error('Expected isolated directory fixture');
  const origin = 'http://localhost:' + process.env.CRAFTOS_E2E_WEB_PORT;
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByLabel(name, { exact: true });
  await page.goto(origin + '/mandanten');
  let owner: string | null = null;
  for (const [provider, login] of [['OpenID Test', ''], ['SAML Test', ''], ['Testverzeichnis', 'aktiv.ldap'], ['Testdomäne', 'aktiv.ad']]) {
    await button('Firmenkonto verwenden').click();
    await button(provider).click();
    if (login) {
      await field('Verzeichnisname').fill(login);
      await field('Verzeichnispasswort').fill(readFileSync(join(inputs, 'directory'), 'utf8'));
    } else {
      await expect(page).toHaveURL(origin + '/mandanten#sso');
      await expect(page.getByRole('heading', { name: 'Anmeldung abschließen' })).toBeVisible();
      expect(await page.evaluate(() => document.cookie)).toBe('');
    }
    await field('Firmengerät').fill('Außendienst');
    await button('Firmenkonto anmelden').click();
    await expect(page.getByTestId('account-id')).toBeVisible();
    await expect(page).toHaveURL(origin + '/mandanten');
    owner ??= await page.getByTestId('account-id').textContent();
    await expect(page.getByTestId('account-id')).toHaveText(owner!);
    await button('Abmelden').click();
    await expect(button('Firmenkonto verwenden')).toBeVisible();
  }
  await page.setViewportSize({ width: 320, height: 720 });
  await button('Firmenkonto verwenden').click();
  await button('Testdomäne').click();
  await field('Verzeichnisname').fill('gesperrt.ad');
  await field('Verzeichnispasswort').fill(readFileSync(join(inputs, 'directory'), 'utf8'));
  await field('Firmengerät').fill('Ausgabe');
  await button('Firmenkonto anmelden').click();
  await expect(page.getByRole('alert')).toContainText('ungültig');
  await expect(page.getByTestId('account-id')).toHaveCount(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
});
