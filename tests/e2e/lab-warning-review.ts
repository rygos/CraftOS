// Two ordinary ./test.sh logins. No Playwright tracing, reports or account files.
import { readFileSync } from 'node:fs';
import { chromium, expect, type Page } from '@playwright/test';

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const day = '2025-02-03';
const totals = (page: Page) => page.locator('.own-time-totals').first().locator('dd');
let stage = 1;

async function connect(page: Page, address: string, access: string, destination = 'Eigene Zeiten') {
  await page.goto(address);
  await page.getByLabel('Lokaler Zugang').fill(access);
  await button(page, 'Verbinden').click();
  await expect(page.locator('#my-tenants')).toBeVisible();
  await button(page, 'Warnwerk · Arbeitszeitwarnungen').click();
  await expect(page.getByRole('combobox', { name: 'Aktiver Mandant' })).toBeVisible();
  const menu = button(page, 'Menü öffnen');
  if (await menu.isVisible()) await menu.click();
  await button(page, destination).click();
}

async function verify() {
  const { address, worker, reviewer } = JSON.parse(readFileSync(0, 'utf8'));
  if (!/^http:\/\/127\.0\.0\.1:\d{4,5}\/mandanten$/.test(address) || worker === reviewer) throw new Error();
  const browser = await chromium.launch();
  try {
    const self = await browser.newPage({ timezoneId: 'America/New_York' });
    const hr = await browser.newPage({ timezoneId: 'Asia/Tokyo', viewport: { width: 390, height: 890 } });
    async function openDay() {
      await connect(self, address, worker);
      await expect(button(self, 'Arbeitszeitwarnungen prüfen')).toHaveCount(0);
      await button(self, 'Tagesauswertung').click();
      await self.getByLabel('Kalendertag in Berlin').fill(day);
    }
    async function evaluate(version: 1 | 2, confirmed: boolean) {
      const loaded = self.waitForResponse(r => r.url().endsWith('/me/work-days/' + day));
      await button(self, 'Tag auswerten').click();
      expect((await loaded).status()).toBe(200);
      await expect(self.getByText(`Montagewoche · Profilversion ${version} · Zuordnungsversion ${version}`)).toBeVisible();
      await expect(totals(self)).toHaveText(['2 Std.', '0 Min.', '0 Min.', '0 Min.', '1 Std. 50 Min.',
        '2 Std.', '+10 Min.', '10 Min.']);
      await expect(self.getByText(confirmed ? 'Zur Kenntnis genommen' : 'Kenntnisnahme offen', { exact: true })).toBeVisible();
    }
    async function month() {
      await connect(self, address, worker);
      await button(self, 'Eigene Monatszeiten').click();
      await self.getByLabel('Monat', { exact: true }).fill('2025-02');
      await button(self, 'Monatsstand laden').click();
      await expect(totals(self)).toHaveText(['2 Std.', '0 Min.', '0 Min.', '0 Min.']);
      const approved = self.locator('.time-periods > li');
      await expect(approved).toContainText('Version 1 · Genehmigt');
      return approved.innerText();
    }
    async function review(minutes: 50 | 55) {
      await connect(hr, address, reviewer);
      await expect(button(hr, 'Monatszeiten prüfen')).toHaveCount(0);
      await button(hr, 'Arbeitszeitwarnungen prüfen').click();
      await hr.getByLabel('Kalendertag in Berlin').fill(day);
      await button(hr, 'Warnungen laden').click();
      await expect(hr.getByText('Höchstzeit überschritten', { exact: true })).toBeVisible();
      await expect(hr.getByText(`2 Std. gemessen · Grenze 1 Std. ${minutes} Min.`)).toBeVisible();
      const confirm = hr.getByRole('button', { name: /^Kenntnisnahme bestätigen/ });
      const ref = (await confirm.getAttribute('aria-label'))!.split(' · ')[1];
      await expect(self.getByText('Hinweis ' + ref)).toBeVisible();
      return { confirm, ref };
    }

    stage = 2;
    const original = await month();
    await openDay();
    await evaluate(1, false);
    stage = 3;
    const { confirm, ref } = await review(50);
    const sent = hr.waitForResponse(r => r.url().endsWith('/work-warnings/' + day + '/acknowledgements'));
    await confirm.click();
    expect((await sent).status()).toBe(201);
    await expect(hr.getByText('Zur Kenntnis genommen', { exact: true })).toBeVisible();
    await expect(confirm).toHaveCount(0);
    stage = 4;
    await evaluate(1, true);
    await expect(self.getByText('Hinweis ' + ref)).toBeVisible();
    expect(await month()).toBe(original);
    stage = 5;
    await connect(hr, address, reviewer, 'Mitarbeitende');
    await button(hr, 'Wochenmodell von Eli Beispiel · WA-01').click();
    await hr.getByRole('button', { name: /^Korrigieren · Montagewoche · Version 1/ }).click();
    const version = hr.getByRole('combobox', { name: 'Modellversion', exact: true });
    await expect(version).toHaveCount(1);
    await expect(hr.getByRole('button', { name: 'Hilfe: Modellversion und Gültigkeit', exact: true })).toBeVisible();
    await version.selectOption({ label: 'Montagewoche · Version 2' });
    await button(hr, 'Speichern').click();
    await expect(hr.getByRole('button', { name: /^Korrigieren · Montagewoche · Version 2/ })).toBeVisible();
    stage = 6;
    await openDay();
    await evaluate(2, false);
    expect((await review(55)).ref).not.toBe(ref);
    expect(await month()).toBe(original);
  } finally {
    await browser.close();
  }
}

// Playwright call logs can include input values. Return only the fixed step number.
verify().catch(() => { process.exitCode = stage; });
