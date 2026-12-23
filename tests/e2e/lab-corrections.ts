// Standalone Chromium pass against the real ./test.sh proxy. No traces, reports or account files.
import { readFileSync } from 'node:fs';
import { chromium, expect, type Page } from '@playwright/test';

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const totals = (page: Page) => page.locator('.own-time-totals').first().locator('dd');
const history = (page: Page) => page.locator('.time-corrections li');

async function connect(page: Page, address: string, access: string, tenant = 'Zeitwerk · Vier Augen',
  destination = 'Eigene Zeiten') {
  await page.goto(address);
  await page.getByLabel('Lokaler Zugang').fill(access);
  await button(page, 'Verbinden').click();
  await expect(page.locator('#my-tenants')).toBeVisible();
  await button(page, tenant).click();
  await expect(page.getByRole('combobox', { name: 'Aktiver Mandant' })).toBeVisible();
  const menu = button(page, 'Menü öffnen');
  if (await menu.isVisible()) await menu.click();
  await button(page, destination).click();
}

async function openRecord(page: Page, duration: string) {
  await page.getByRole('button', { name: /Aufzeichnung ab 04\.05\.2027 · 08:00 UTC\+02:00 öffnen/ }).click();
  await expect(totals(page)).toHaveText([duration, '0 Min.', '0 Min.']);
  await button(page, 'Zeitkorrekturen').click();
  await expect(totals(page)).toHaveText(['2 Std.', duration]);
}

async function decide(page: Page, reason: string, choice: 'Genehmigen' | 'Ablehnen') {
  await expect(history(page)).toHaveCount(1);
  await expect(history(page)).toContainText(reason);
  await page.getByRole('combobox', { name: /Entscheidung für Antrag/ }).selectOption({ label: choice });
  await button(page, 'Entscheidung speichern').click();
  await expect(page.getByText('Keine offenen Anträge in Ihrer Niederlassung.')).toBeVisible();
}

let stage = 1;
async function verifyPeriod(applicant: Page, checker: Page, address: string, owner: string, reviewer: string, month: string) {
  const tenant = 'Monatswerk · Monatsfreigabe';
  const amounts = ['2 Std.', '30 Min.', '15 Min.', '5 Min.'];
  const record = applicant.locator('.time-periods > li');
  const pending = checker.locator('.time-periods > li');
  async function load() {
    await connect(applicant, address, owner, tenant);
    await button(applicant, 'Eigene Monatszeiten').click();
    await applicant.getByLabel('Monat', { exact: true }).fill(month);
    await button(applicant, 'Monatsstand laden').click();
    await expect(totals(applicant)).toHaveText(amounts);
  }

  stage = 6;
  await load();
  await expect(record).toHaveCount(0);
  const sent = applicant.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/me/periods/' + month));
  await button(applicant, 'Monat einreichen').click();
  const response = await sent;
  expect(response.status()).toBe(201);
  const { id } = await response.json();
  await expect(record).toContainText('Version 1 · Offen');
  await expect(record).toContainText(id);
  await button(applicant, 'Zur Übersicht').click();
  await button(applicant, 'Monatszeiten prüfen').click();
  await expect(applicant.getByText('Keine offenen Monatsanträge in Ihrer Niederlassung.')).toBeVisible();
  await expect(button(applicant, 'Entscheidung speichern')).toHaveCount(0);

  stage = 7;
  await connect(checker, address, reviewer, tenant);
  await expect(button(checker, 'Eigene Monatszeiten')).toHaveCount(0);
  await button(checker, 'Monatszeiten prüfen').click();
  await expect(pending).toHaveCount(1);
  await expect(pending).toContainText(id);
  await expect(totals(checker)).toHaveText(amounts);
  await pending.getByRole('combobox').selectOption({ label: 'Genehmigen' });
  await button(checker, 'Entscheidung speichern').click();
  await expect(pending).toHaveCount(0);

  stage = 8;
  await load();
  await expect(record).toContainText('Version 1 · Genehmigt');
  await expect(record).toContainText(id);
  await expect(button(applicant, 'Monat einreichen')).toHaveCount(0);
}

async function verifyWeek(hr: Page, self: Page, address: string, owner: string, reviewer: string) {
  const tenant = 'Wochenwerk · Wochenmodell';
  const warning = self.getByText('Höchstzeit überschritten', { exact: true });
  async function openDay() {
    await connect(self, address, reviewer, tenant);
    await button(self, 'Tagesauswertung').click();
    await self.getByLabel('Kalendertag in Berlin').fill('2027-01-18');
  }
  async function evaluate(version: 1 | 2) {
    const response = self.waitForResponse(r => r.url().endsWith('/me/work-days/2027-01-18'));
    await button(self, 'Tag auswerten').click();
    expect((await response).status()).toBe(200);
    await expect(self.getByText(`Montagsmodell · Profilversion ${version} · Zuordnungsversion ${version}`)).toBeVisible();
    await expect(totals(self)).toHaveText(['1 Std. 30 Min.', '30 Min.', '15 Min.', '45 Min.', '1 Std. 50 Min.',
      ...(version === 1 ? ['2 Std.', '+10 Min.', '10 Min.'] : ['1 Std. 45 Min.', '−5 Min.', '0 Min.'])]);
    if (version === 1) await expect(warning).toBeVisible();
    else await expect(warning).toHaveCount(0);
  }

  stage = 9;
  await openDay();
  await evaluate(1);
  stage = 10;
  await connect(hr, address, owner, tenant, 'Mitarbeitende');
  await button(hr, 'Wochenmodelle').click();
  await button(hr, 'Neue Version · Montagsmodell').click();
  await hr.getByLabel('Fahrt anrechnen').selectOption('no');
  await hr.getByLabel('Pause anrechnen').selectOption('yes');
  await button(hr, 'Speichern').click();
  await expect(hr.getByText('Montagsmodell · Version 2', { exact: true }).first()).toBeVisible();
  await evaluate(1);

  stage = 11;
  await button(hr, 'Zum Verzeichnis').click();
  await button(hr, 'Wochenmodell von Kim Beispiel · WW-01').click();
  await hr.getByRole('button', { name: /^Korrigieren · Montagsmodell · Version 1/ }).click();
  const version = hr.getByRole('combobox', { name: 'Modellversion', exact: true });
  await expect(version).toHaveCount(1);
  await expect(hr.getByRole('button', { name: 'Hilfe: Modellversion und Gültigkeit', exact: true })).toBeVisible();
  await version.selectOption({ label: 'Montagsmodell · Version 2' });
  await button(hr, 'Speichern').click();
  await expect(hr.getByRole('button', { name: /^Korrigieren · Montagsmodell · Version 2/ })).toBeVisible();
  await evaluate(2);

  stage = 12;
  await openDay();
  await evaluate(2);
}

async function verify() {
  const { address, owner, reviewer, month } = JSON.parse(readFileSync(0, 'utf8'));
  if (!/^http:\/\/127\.0\.0\.1:\d{4,5}\/mandanten$/.test(address) || owner === reviewer) throw new Error();
  const browser = await chromium.launch();
  try {
    // browser.newPage creates a separate non-persistent context for each login.
    stage = 2;
    const first = await browser.newPage();
    await connect(first, address, owner);
    await button(first, 'Zeitkorrekturen prüfen').click();
    await expect(first.getByText('Keine offenen Anträge in Ihrer Niederlassung.')).toBeVisible();
    await expect(button(first, 'Entscheidung speichern')).toHaveCount(0);
    await button(first, 'Zur Übersicht').click();
    await openRecord(first, '2 Std.');
    await expect(history(first)).toContainText('Offen');

    stage = 3;
    const second = await browser.newPage();
    await connect(second, address, reviewer);
    await button(second, 'Zeitkorrekturen prüfen').click();
    await expect(history(second)).toContainText('09:30 UTC+02:00');
    await decide(second, 'Montage früher beendet', 'Genehmigen');
    await button(first, 'Verlauf neu laden').click();
    await expect(totals(first)).toHaveText(['2 Std.', '1 Std. 30 Min.']);
    await first.close();

    stage = 4;
    const reopened = await browser.newPage();
    await connect(reopened, address, owner);
    await openRecord(reopened, '1 Std. 30 Min.');
    await expect(history(reopened)).toContainText('Genehmigt');
    stage = 5;
    await reopened.getByLabel('Neues Ende · Uhrzeit').fill('09:45');
    await reopened.getByLabel('Begründung', { exact: true }).fill('Ende erneut prüfen');
    await button(reopened, 'Korrektur beantragen').click();
    await expect(history(reopened).first()).toContainText('Offen');
    await button(second, 'Liste neu laden').click();
    await decide(second, 'Ende erneut prüfen', 'Ablehnen');
    await button(reopened, 'Verlauf neu laden').click();
    await expect(history(reopened)).toHaveCount(2);
    await expect(history(reopened).first()).toContainText('Abgelehnt');
    await expect(history(reopened).last()).toContainText('Genehmigt');
    await expect(totals(reopened)).toHaveText(['2 Std.', '1 Std. 30 Min.']);
    await reopened.close();
    await second.close();
    await verifyPeriod(await browser.newPage({ timezoneId: 'America/New_York' }),
      await browser.newPage(), address, owner, reviewer, month);
    await verifyWeek(await browser.newPage(), await browser.newPage({ timezoneId: 'America/New_York' }),
      address, owner, reviewer);
  } finally {
    await browser.close();
  }
}

// Never pass Playwright call logs (including field values) to the CI reporter.
verify().catch(() => { process.exitCode = stage; });
