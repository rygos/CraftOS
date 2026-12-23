// Dedicated public OSM fixture in the isolated local lab. No traces or credential output.
import { readFileSync } from 'node:fs';
import { chromium, expect } from '@playwright/test';

let stage = 1;
async function verify() {
  const { address, owner } = JSON.parse(readFileSync(0, 'utf8'));
  if (!/^http:\/\/127\.0\.0\.1:\d{4,5}\/mandanten$/.test(address)) throw new Error();
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ timezoneId: 'America/New_York' });
    const button = (name: string) => page.getByRole('button', { name, exact: true });
    await page.goto(address);
    await page.getByLabel('Lokaler Zugang').fill(owner);
    await button('Verbinden').click();
    await button('Nordhafen · Einsatzplanung').click();
    await expect(page.getByRole('combobox', { name: 'Aktiver Mandant' })).toBeVisible();
    if (await button('Menü öffnen').isVisible()) await button('Menü öffnen').click();
    await button('Plantafel').click();
    await button('Routenfolge prüfen').click();
    stage = 2;
    const toggle = page.getByLabel('Lokale Fahrzeiten für Monaco verwenden');
    await toggle.check();
    await expect(page.getByRole('link', { name: /OpenStreetMap/ })).toBeVisible();
    await page.getByLabel('Planungstag').fill('2031-04-17');
    const group = (key: string) => page.getByRole('group', { name: 'Stopp ' + key, exact: true });
    for (const [i, key] of ['A', 'B', 'C'].entries()) {
      await group(key).getByLabel('Ort in Monaco').selectOption(String(i));
      await group(key).getByLabel('Beginn ab').fill(key === 'A' ? '08:00' : '08:30');
      await group(key).getByLabel('Ende bis').fill(key === 'A' ? '08:30' : '09:45');
      await group(key).getByLabel('Dauer (Min.)').fill('15');
    }
    stage = 3;
    const calculate = button('Vorschau berechnen');
    const result = page.locator('#route-result');
    await calculate.click();
    await expect(result).toHaveText('A → C → B');
    await expect(page.locator('.route-result')).toContainText('237,8 s Fahrt · 783,4 s Wartezeit');
    await expect(page.locator('.route-result li').last()).toContainText('08:47:01,2');
    stage = 4;
    await page.setViewportSize({ width: 390, height: 844 });
    await group('B').getByLabel('Ende bis').fill('09:00');
    await expect(result).toHaveCount(0);
    await calculate.click();
    await expect(result).toHaveText('A → B → C');
    await expect(page.locator('.route-result')).toContainText('239,9 s Fahrt · 704,9 s Wartezeit');
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await toggle.uncheck();
    await expect(result).toHaveCount(0);
    await expect(page.locator('.route-leg')).toHaveCount(6);
  } finally {
    await browser.close();
  }
}

verify().catch(() => { process.exitCode = stage; });
