// No traces, callback URLs, credentials or provider data in test results.
import { readFileSync } from 'node:fs';
import { chromium, expect, type Page } from '@playwright/test';
import axeCore from 'axe-core';

declare const axe: typeof axeCore;
let stage = 1;

async function verify() {
  const { address, provider, owner, member, certificate } = JSON.parse(readFileSync(0, 'utf8'));
  if (!/^http:\/\/127\.0\.0\.1:\d{4,5}$/.test(address) || !/^https:\/\/127\.0\.0\.1:\d{4,5}$/.test(provider)
    || !/^[A-Za-z0-9+/]{43}=$/.test(certificate)) throw new Error();
  // Only trust the public key of this run's disposable TLS certificate.
  const browser = await chromium.launch({ args: ['--ignore-certificate-errors-spki-list=' + certificate] });
  try {
    const context = await browser.newContext({ timezoneId: 'America/New_York', serviceWorkers: 'block' });
    let unexpected = false;
    await context.route('**/*', route => {
      const url = new URL(route.request().url());
      if (url.origin === address || (url.origin === provider && (url.pathname === '/accounts.google.com/o/oauth2/v2/auth'
        || /^\/login\.microsoftonline\.com\/[0-9a-f-]{36}\/oauth2\/v2\.0\/authorize$/.test(url.pathname)))) {
        return route.continue();
      }
      unexpected = true;
      return route.abort();
    });
    const page = await context.newPage();
    page.setDefaultTimeout(10000);
    const button = (name: string) => page.getByRole('button', { name, exact: true });
    async function open(token: string) {
      await page.getByLabel('Lokaler Zugang').fill(token);
      await button('Verbinden').click();
      await expect(page.locator('#my-tenants')).toBeVisible();
      while (!await button('Kalenderlabor').isVisible() && await button('Weitere Mandanten').isVisible()) {
        const total = await page.locator('.choice-list li').count();
        await button('Weitere Mandanten').click();
        await expect.poll(() => page.locator('.choice-list li').count()).toBeGreaterThan(total);
      }
      await button('Kalenderlabor').click();
      await expect(page.getByRole('combobox', { name: 'Aktiver Mandant' })).toBeVisible();
      if (await button('Menü öffnen').isVisible()) await button('Menü öffnen').click();
      await button('Kalender').click();
      await page.getByLabel('Ab dem', { exact: true }).fill('2031-05-05');
      await button('Zeitraum anzeigen').click();
      await expect(page.getByText('Testfenster', { exact: true })).toBeVisible();
      if (token === owner) await expect(button('Testfenster bearbeiten')).toBeVisible();
    }
    await page.goto(address + '/mandanten');
    await open(owner);
    await button('Verbindungen anzeigen').focus();
    await page.keyboard.press('Enter');
    if (member) {
      await recovery(page, member, open);
    } else {
      stage = 2;
      for (const name of ['Google Calendar', 'Outlook']) {
        const section = page.getByRole('region', { name, exact: true });
        const action = (label: string) => section.getByRole('button', { name: label, exact: true });
        await action(name + ' verbinden').focus();
        await page.keyboard.press('Enter');
        await expect(section.getByText('Verbunden', { exact: true })).toBeVisible({ timeout: 15000 });
        stage++;
        await action('Sieben Tage prüfen').click();
        await expect(section.locator(':scope > ul:not(.calendar-transfers) li').filter({ hasText: '09:00–10:00 Uhr' })).toBeVisible();
        await expect(section.locator(':scope > ul:not(.calendar-transfers) li').filter({ hasText: '12:00–13:00 Uhr' })).toBeVisible();
        await expect(section.getByText('Gelöscht oder nicht mehr im Zielkalender', { exact: false })).toBeVisible();
        await action('CraftOS-Termin beibehalten').click();
        await expect(section.getByText('Geprüft · CraftOS beibehalten')).toBeVisible();
        stage++;
        await action('Testfenster für ' + name + ' freigeben').click();
        const slot = section.locator('.calendar-transfers li').filter({ hasText: '17:00–18:00' });
        await slot.getByRole('button', { name: 'Neutralen Termin senden' }).click();
        await expect(slot.getByText('Übertragen', { exact: true })).toBeVisible();
        stage++;
        if (name === 'Outlook') {
          await action('Zuordnung nachprüfen').click();
          await expect(section.getByText('Anlage ungeklärt')).toBeVisible();
          await expect(section.getByText(/Antwort unvollständig/)).toBeVisible();
        }
      }
      stage = 12;
      await page.setViewportSize({ width: 390, height: 844 });
      await page.addScriptTag({ content: axeCore.source });
      expect(await page.evaluate(async () => (await axe.run()).violations.map(v => v.id))).toEqual([]);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth
        && [...document.querySelectorAll('main')].every(m => m.scrollWidth <= m.clientWidth))).toBe(true);
      stage = 13;
      for (const name of ['Google Calendar', 'Outlook']) {
        await button(name + ' lokal trennen').click();
        await expect(button(name + ' verbinden')).toBeVisible();
        await expect(page.getByRole('region', { name, exact: true }).locator('.calendar-transfers')).toHaveCount(0);
      }
    }
    expect(context.pages().length).toBe(1);
    expect(unexpected).toBe(false);
    expect(await page.evaluate(() => !/access_token|refresh_token|code_verifier|client_secret/.test(
      JSON.stringify([localStorage, sessionStorage]) + location.href + document.body.innerText))).toBe(true);
  } finally { await browser.close(); }
}

async function recovery(page: Page, member: string, open: (token: string) => Promise<void>) {
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const google = page.getByRole('region', { name: 'Google Calendar', exact: true });
  const outlook = page.getByRole('region', { name: 'Outlook', exact: true });
  const bars = (region: typeof google) => region.locator(':scope > ul:not(.calendar-transfers) li');
  const poll = (region: typeof google) => region.getByRole('button', { name: 'Sieben Tage prüfen' });
  const empty = 'Keine externen Belegtzeiten im geprüften Zeitraum.';
  async function unknown(region: typeof google, status: string) {
    await expect(region.getByText(status, { exact: true })).toBeVisible();
    await expect(region.getByText(/Keine aktuelle Prüfung/)).toBeVisible();
    await expect(region.getByText(empty)).toHaveCount(0);
    await expect(bars(region)).toHaveCount(0);
    await expect(page.getByText('Stand der Testkalender aktualisiert.')).toHaveCount(0);
  }

  stage = 21;
  await unknown(google, 'Antwort fehlt. Offene Übertragungen prüfen.');
  await expect(bars(outlook)).toHaveCount(2);
  await expect(google.getByText('Externe Änderung prüfen')).toBeVisible();
  await expect(google.getByText('Übertragen', { exact: true })).toBeVisible();
  await expect(outlook.getByText('Anlage ungeklärt')).toBeVisible();
  await expect(google.getByText('Anlage ungeklärt')).toHaveCount(0);
  await expect(outlook.getByText('Übertragen', { exact: true })).toHaveCount(0);
  const untouched = await outlook.innerText();
  await poll(google).click();
  await unknown(google, 'Antwort unvollständig. Erneut prüfen.');
  expect(await outlook.innerText()).toBe(untouched);
  await poll(google).click();
  await expect(bars(google)).toHaveCount(2);
  await expect(google.getByText('Externe Änderung prüfen')).toBeVisible();
  await expect(google.getByText('Übertragen', { exact: true })).toBeVisible();
  expect(await outlook.innerText()).toBe(untouched);

  stage = 22;
  // Stop the actual browser request before it reaches the Host. Never fabricate a response.
  let release!: () => void;
  const gate = new Promise<void>(resolve => { release = resolve; });
  await page.route('**/test-calendars/outlook/poll', async route => {
    await gate;
    await route.abort('failed');
  }, { times: 1 });
  try {
    await poll(outlook).click();
    await unknown(outlook, 'Prüfung läuft');
    await expect(bars(google)).toHaveCount(2);
    await expect(outlook.getByText('Anlage ungeklärt')).toBeVisible();
  } finally { release(); }
  await expect(page.getByText(/Ergebnis unklar\. Verbindungen neu laden/)).toBeVisible();
  await expect(page.locator('.test-calendar')).toHaveCount(0);
  await button('Verbindungen anzeigen').click();
  await expect(bars(outlook)).toHaveCount(2);

  stage = 23;
  await page.getByLabel('Ab dem', { exact: true }).fill('2031-07-07');
  await button('Zeitraum anzeigen').click();
  await button('Verbindungen anzeigen').click();
  await unknown(google, 'Verbunden');
  await unknown(outlook, 'Verbunden');
  await poll(outlook).click();
  await expect(outlook.getByText(empty)).toBeVisible();
  await expect(bars(outlook)).toHaveCount(0);
  await unknown(google, 'Verbunden');

  stage = 24;
  await page.getByLabel('Ab dem', { exact: true }).fill('2031-05-05');
  await button('Zeitraum anzeigen').click();
  await expect(button('Testfenster bearbeiten')).toBeVisible();
  await button('Verbindungen anzeigen').click();
  await expect(bars(google)).toHaveCount(2);
  await unknown(outlook, 'Verbunden');
  // The fixture revokes this connection during the second HTTPS page.
  const rejected = page.waitForResponse(r => r.url().endsWith('/test-calendars/google/poll'));
  await poll(google).click();
  expect((await rejected).status()).toBe(403);
  await expect(page.locator('#my-tenants')).toBeVisible();
  await expect(page.locator('.test-calendar')).toHaveCount(0);
  await expect(page.getByText('Stand der Testkalender aktualisiert.')).toHaveCount(0);

  stage = 25;
  if (await button('Menü öffnen').isVisible()) await button('Menü öffnen').click();
  await button('Abmelden').click();
  let accessed = false;
  page.on('request', request => { if (request.url().includes('/test-calendars')) accessed = true; });
  await open(member);
  await expect(page.locator('#calendar-links, .test-calendar, .calendar-transfers')).toHaveCount(0);
  await expect(page.getByText('Anlage ungeklärt')).toHaveCount(0);
  await expect(page.getByText('Externe Änderung prüfen')).toHaveCount(0);
  await expect(button('Verbindungen anzeigen')).toHaveCount(0);
  expect(accessed).toBe(false);
}

verify().catch(() => { process.exitCode = stage; });
