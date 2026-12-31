import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ hasTouch: true, viewport: { width: 320, height: 720 } });

test('shows the current task site and permitted suborder without leaving the schedule after migration', async ({ page }) => {
  // schedule_smoke.py assigns the two tasks to different sites of PR-18.
  const button = await openPlanning(page, 'Terminwerkstatt', 'Projekte & Aufträge');
  await button('Akte öffnen für PR-18').click();
  const picker = page.getByRole('combobox', { name: 'Projektbereich', exact: true });
  await picker.selectOption('schedule');
  const chart = page.getByRole('group', { name: 'Gantt-Diagramm' });
  const task = chart.getByRole('button', { name: /Trasse montieren/ });
  const detail = page.getByRole('region', { name: 'Trasse montieren', exact: true });
  const calls: string[] = [];
  page.on('request', r => { if (r.url().includes('/api/v1/')) calls.push(r.method()); });
  await task.press('Enter');
  await expect(page.locator('#schedule-item')).toBeFocused();
  await expect(detail.getByText(/^Halle · /)).toBeVisible();
  await expect(detail.getByText('AU-000001', { exact: true })).toBeVisible();
  await checkPlanning(page);

  await detail.getByRole('button', { name: /^Prüfung Lager · / }).tap();
  const next = page.getByRole('region', { name: 'Prüfung Lager', exact: true });
  await expect(next.getByText(/^Lager · /)).toBeVisible();
  await expect(next.getByText(/^Halle · /)).toHaveCount(0);
  await button('Zum Terminplan').click();
  await expect(task).toBeVisible();
  expect(calls).toEqual([]);

  // Simulate loss of order access on refresh, even with old order data still in the response.
  await page.route(/\/projects\/customers\/[^/]+\/projects\/[^/]+\/file$/, async route => {
    const response = await route.fetch();
    const record = await response.json();
    await route.fulfill({ response, json: { ...record, rights: { ...record.rights, orders: false } } });
  }, { times: 1 });
  await button('Akte aktualisieren').click();
  await expect(page.getByText('Projektakte aktualisiert.', { exact: true })).toBeVisible();
  await task.tap();
  await expect(detail.getByText(/^Halle · /)).toBeVisible();
  await expect(detail).not.toContainText('AU-000001');
  await expect(detail).not.toContainText('Teilauftrag');
  expect(calls).toEqual(['GET']);
});
