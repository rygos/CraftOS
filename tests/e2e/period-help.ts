import { expect, type Page } from '@playwright/test';
import { checkPlanning } from './planning';

export async function checkPeriodHelp(page: Page, name: string | RegExp, description: RegExp) {
  const button = page.getByRole('button', { name, exact: true });
  await expect(button).toHaveAttribute('type', 'button');
  await expect(button).toHaveAttribute('aria-expanded', 'false');
  const id = await button.getAttribute('aria-controls');
  expect(id).toBeTruthy();
  const panel = page.locator('[id="' + id + '"]');
  await expect(panel).toBeHidden();
  let requests = 0;
  const count = () => { requests++; };
  page.on('request', count);
  try {
    await button.press('Enter');
    await expect(button).toHaveAttribute('aria-expanded', 'true');
    await expect(button).toHaveAttribute('aria-describedby', id + '-text');
    await expect(button).toHaveAccessibleDescription(description);
    await expect(panel).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(button).toBeFocused();
    await expect(button).toHaveAttribute('aria-expanded', 'false');
    await expect(button).not.toHaveAttribute('aria-describedby');
    await expect(panel).toBeHidden();
    await button.tap();
    await expect(panel).toBeVisible();
    await checkPlanning(page);
    await button.tap();
    await expect(panel).toBeHidden();
    expect(requests).toBe(0);
  } finally {
    page.off('request', count);
  }
}
