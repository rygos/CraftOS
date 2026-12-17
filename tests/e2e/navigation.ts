import { expect, type Page } from '@playwright/test';

export async function navigate(page: Page, destination: string) {
  const trigger = page.getByRole('button', { name: 'Menü öffnen' });
  await expect(page.getByRole('combobox', { name: 'Aktiver Mandant' })).toBeVisible();
  if (await trigger.isVisible()) {
    await trigger.click();
    await expect(page.getByRole('dialog', { name: 'Navigation' })).toBeVisible();
  }
  await page.getByRole('button', { name: destination, exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'Navigation' })).toHaveCount(0);
}
