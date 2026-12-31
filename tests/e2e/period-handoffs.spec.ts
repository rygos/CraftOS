import { expect, test } from '@playwright/test';
import { checkPeriodHelp } from './period-help';
import { checkPlanning, openPlanning } from './planning';

test.use({ hasTouch: true, timezoneId: 'America/New_York' });

test('receives two independent monthly receipts without personal times after migration', async ({ page }) => {
  const open = () => openPlanning(page, 'Monatsübergabe · Werkstatt', 'Monatszeiten übernehmen', 'b');
  const button = await open();
  await expect(page.locator('#period-inbox')).toBeFocused();
  await expect(button('Eigene Zeiten')).toHaveCount(0);
  await button('Lohneingang').press('Enter');
  const item = page.getByRole('listitem').filter({ hasText: '02.2025 · Version 1' });
  await expect(item).toHaveCount(1);
  await expect(item).not.toContainText(/Alex Werk|Rohzeit|Pause|Monatsabschnitte/);
  await checkPlanning(page);
  async function receive(recipient: string, label: string) {
    const received = page.waitForResponse(r => r.request().method() === 'POST' &&
      r.url().includes('/handoffs/' + recipient + '/'));
    await button(label).press('Enter');
    const response = await received;
    expect(response.status()).toBe(200);
    expect(response.request().postDataJSON()).toEqual({ version: 1 });
    const data = await response.json();
    expect(Object.keys(data).sort()).toEqual(['id', 'receiptId', 'receivedAt', 'version']);
    await expect(item).toContainText(data.receiptId);
    await expect(button(label)).toHaveCount(0);
    return data.receiptId;
  }
  const pay = await receive('payroll', 'Für Lohn übernehmen');
  await button('Projekteingang').click();
  await expect(item).not.toContainText(pay);
  await page.setViewportSize({ width: 390, height: 900 });
  await checkPeriodHelp(page, 'Hilfe: Monatszeiten übernehmen', /getrennte Eingänge/);
  await expect(page.getByRole('heading', { name: 'Eingang für Projekt' })).toBeVisible();
  const project = await receive('projects', 'Für Projekt übernehmen');
  expect(project).not.toBe(pay);
  await checkPlanning(page);
  await open();
  // Only reduce the first page size. Both next-page requests hit the real
  // authenticated endpoint and must preserve the server's cursor.
  await page.route('**/handoffs/payroll', async route => {
    const response = await route.fetch();
    const { items } = await response.json();
    expect(items).toHaveLength(3);
    await route.fulfill({ response, json: { items: items.slice(0, 2), next: items[1].id } });
  }, { times: 1 });
  await button('Lohneingang').click();
  const next = () => page.waitForRequest(r => r.url().includes('/handoffs/payroll?after='));
  const [first] = await Promise.all([next(), button('Weitere Monatsstände').click()]);
  await expect(item).toContainText(pay);
  const [again] = await Promise.all([next(), button('Liste neu laden').click()]);
  expect(again.url()).toEqual(first.url());
  await expect(item).toContainText(pay);
  await expect(item).not.toContainText(project);
  await checkPlanning(page);
});
