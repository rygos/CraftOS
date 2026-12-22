import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test('filters project hours and their sources by suborder and site after migration', async ({ page }) => {
  // The PostgreSQL fixture in project_work_smoke.py closes PR-401 after a correction and second approval.
  await page.setViewportSize({ width: 390, height: 844 });
  const button = await openPlanning(page, 'Angebotswerkstatt', 'Projekte & Aufträge');
  await button('Akte öffnen für PR-401').click();
  await page.getByRole('combobox', { name: 'Projektbereich' }).selectOption('values');
  const select = page.getByRole('combobox', { name: 'Vergleich für' });
  const order = (number: string) => select.getByRole('option', { name: new RegExp('^Zeiten · ' + number + ' · ') });
  const show = async (number: string) => {
    await select.selectOption((await order(number).getAttribute('value'))!);
    return page.getByRole('table', { name: 'Projektzeiten · ' + number });
  };
  const north = await show('AU-000002');
  await expect(north.getByRole('rowheader')).toHaveCount(2);
  const shell = north.getByRole('row').filter({ hasText: 'Rohbau' });
  await expect(shell.getByText('2 Std.', { exact: true })).toBeVisible();
  await expect(shell.getByText('2,5 Std.', { exact: true })).toBeVisible();
  await expect(shell.getByText('+0,5 Std.', { exact: true })).toBeVisible();
  await expect(shell).toContainText('Zeit-1');
  await expect(shell).not.toContainText('Zeit-3');
  await expect(north.getByRole('row').filter({ hasText: 'Leitungen' })).toContainText('Zeit-3');
  await expect(north).not.toContainText('Zeit-2');
  await checkPlanning(page);

  const west = await show('AU-000003');
  await expect(west.getByRole('rowheader')).toHaveCount(1);
  await expect(west).toContainText('Kabelwege');
  await expect(west).toContainText('Soll-Zeit-2');
  await expect(west).toContainText('4,5 Std.');
  await expect(west).not.toContainText('Zeit-1');

  await page.getByRole('combobox', { name: 'Baustellenansicht' }).selectOption({ label: 'Werkhalle · A' });
  await expect(order('AU-000003')).toHaveCount(0);
  await expect((await show('AU-000002')).getByRole('rowheader')).toHaveCount(2);
  await expect(page.getByRole('main')).not.toContainText('Kabelwege');
});
