import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ hasTouch: true });

test('previews a manual route without changing the board after migration', async ({ page }) => {
  const button = await openPlanning(page, 'Plantafel · Routenprüfung', 'Plantafel', 'b');
  const writes: string[] = [];
  page.on('request', request => {
    const path = new URL(request.url()).pathname;
    if (request.method() === 'POST' && path.includes('/scheduling/')) writes.push(path);
  });
  await button('Routenfolge prüfen').press('Enter');
  await expect(page.locator('#route-preview')).toBeFocused();
  await expect(page.getByRole('main')).toContainText('manuell vorgegebenen Fahrzeiten');
  await page.keyboard.press('Tab');
  await expect(button('Zur Plantafel')).toBeFocused();
  await page.keyboard.press('Tab');
  const day = page.getByLabel('Planungstag');
  await expect(day).toBeFocused();
  await day.fill('2031-04-17');
  const stopHelp = button('Hilfe: Zeitplanung je Stopp');
  const stopDetail = stopHelp.locator('..').locator('.context-help-content');
  await expect(stopDetail).toBeHidden();
  await stopHelp.focus();
  await stopHelp.press('Enter');
  await expect(stopHelp).toHaveAttribute('aria-expanded', 'true');
  await expect(stopDetail).toContainText('nicht die Fahrt dorthin');
  await checkPlanning(page);
  await stopHelp.press('Escape');
  await expect(stopHelp).toBeFocused();
  await expect(stopDetail).toBeHidden();
  await expect(day).toHaveValue('2031-04-17');
  expect(writes).toHaveLength(0);
  const group = (key: string) => page.getByRole('group', { name: 'Stopp ' + key, exact: true });
  const leg = (from: string, to: string) => page.getByLabel(from + ' nach ' + to + ' in Minuten');
  for (const key of ['A', 'B', 'C']) {
    await group(key).getByLabel('Beginn ab').fill(key === 'A' ? '08:00' : '08:30');
    await group(key).getByLabel('Ende bis').fill(key === 'A' ? '08:30' : '09:45');
    await group(key).getByLabel('Dauer (Min.)').fill('15');
  }
  for (const [pair, minutes] of Object.entries({ AB: 30, AC: 5, BA: 25, BC: 20, CA: 25, CB: 10 })) {
    await leg(pair[0], pair[1]).fill(String(minutes));
  }
  const result = page.locator('#route-result');
  const calculate = button('Vorschau berechnen');
  await calculate.press('Enter');
  await expect(result).toBeFocused();
  await expect(result).toHaveText('A → C → B');
  const summary = page.locator('.route-result');
  await expect(summary).toContainText('15 Min. Fahrt · 10 Min. Wartezeit');
  await expect(summary.locator('li').nth(1)).toContainText(/C · 08:30.*08:45.*5 Min. Fahrt · 10 Min. Warten/);
  await expect(summary.locator('li').last()).toContainText(/B · 08:55.*09:10/);
  await checkPlanning(page);

  await page.setViewportSize({ width: 390, height: 844 });
  const directionHelp = button('Hilfe: Richtung und unbekannte Fahrzeiten');
  const directionDetail = directionHelp.locator('..').locator('.context-help-content');
  await expect(directionDetail).toBeHidden();
  await directionHelp.tap();
  await expect(directionHelp).toHaveAttribute('aria-expanded', 'true');
  await expect(directionDetail).toContainText('nicht dasselbe wie 0 Minuten');
  await expect(result).toHaveText('A → C → B');
  await checkPlanning(page);
  await directionHelp.tap();
  await expect(directionDetail).toBeHidden();
  await expect(result).toHaveText('A → C → B');
  expect(writes).toHaveLength(1);
  await leg('A', 'C').fill('');
  await expect(result).toHaveCount(0);
  await calculate.click();
  await expect(leg('A', 'C')).toBeFocused();
  expect(writes).toHaveLength(1);
  await leg('A', 'C').fill('5');
  await group('B').getByLabel('Ende bis').fill('09:00');
  await calculate.click();
  await expect(result).toHaveText('A → B → C');
  await expect(summary).toContainText('50 Min. Fahrt · 0 Min. Wartezeit');
  await expect(summary.locator('li').nth(1)).toContainText(/B · 08:45.*09:00/);
  await checkPlanning(page);

  await page.getByLabel('Unerreichbar von A nach B').check();
  await expect(result).toHaveCount(0);
  await calculate.click();
  await expect(result).toHaveText('Keine zulässige Reihenfolge');
  await expect(summary.locator('li')).toHaveCount(0);
  await day.fill('2031-03-30');
  await group('A').getByLabel('Beginn ab').fill('02:15');
  await calculate.click();
  await expect(page.getByRole('alert')).toContainText('Berliner Uhrzeiten');
  await expect(result).toHaveCount(0);
  await page.getByLabel('Anzahl Stopps').selectOption('6');
  await expect(page.locator('.route-leg')).toHaveCount(30);
  await checkPlanning(page);
  await button('Zur Plantafel').press('Enter');
  await expect(page.locator('#board-period')).toBeFocused();
  expect(writes).toHaveLength(4);
  expect(writes.every(path => path.endsWith('/routes/preview'))).toBe(true);
});
