import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ timezoneId: 'America/New_York' });

test('acknowledges one Berlin work warning from a second HR account after migration', async ({ page, browser }) => {
  const tenant = 'Zeitprüfung · Warnungen';
  const day = '2025-02-03';
  const self = await openPlanning(page, tenant, 'Eigene Zeiten');
  await self('Prüfwerk').press('Enter');
  await expect(self('Arbeitszeitwarnungen prüfen')).toHaveCount(0);
  await self('Tagesauswertung').press('Enter');
  await page.getByLabel('Kalendertag in Berlin').fill(day);
  await self('Tag auswerten').press('Enter');
  await expect(page.getByText('Kenntnisnahme offen', { exact: true })).toBeVisible();
  const totals = page.locator('.own-time-totals dd');
  const before = await totals.allTextContents();
  expect(before[0]).toBe('2 Std.');
  const reviewer = await browser.newPage({ baseURL: test.info().project.use.baseURL,
    timezoneId: 'Asia/Tokyo', viewport: { width: 390, height: 890 } });
  const load = async () => {
    const hr = await openPlanning(reviewer, tenant, 'Eigene Zeiten', 'b');
    await expect(hr('Zeit erfassen')).toHaveCount(0);
    await hr('Arbeitszeitwarnungen prüfen').press('Enter');
    await expect(reviewer.locator('#work-warning-review')).toBeFocused();
    await reviewer.getByLabel('Kalendertag in Berlin').fill(day);
    await hr('Warnungen laden').press('Enter');
    await expect(reviewer.getByText('Höchstzeit überschritten', { exact: true })).toBeVisible();
  };
  try {
    await load();
    await expect(reviewer.getByText(/2 Std. gemessen · Grenze 1 Std. 50 Min./)).toBeVisible();
    await expect(reviewer.getByText(/09:00 UTC\+01:00/)).toBeVisible();
    const confirm = reviewer.getByRole('button', { name: /^Kenntnisnahme bestätigen/ });
    const ref = (await confirm.getAttribute('aria-label'))!.split(' · ')[1];
    await expect(page.getByText('Hinweis ' + ref, { exact: false })).toBeVisible();
    await checkPlanning(reviewer);
    const sent = reviewer.waitForResponse(r => r.url().endsWith('/work-warnings/' + day + '/acknowledgements'));
    await confirm.press('Enter');
    const response = await sent;
    expect(response.status()).toBe(201);
    expect(response.request().postDataJSON()).toEqual({
      requestId: expect.any(String), subject: expect.any(String), reference: expect.stringMatching('^' + ref)
    });
    await expect(reviewer.getByText('Zur Kenntnis genommen', { exact: true })).toBeVisible();
    await expect(confirm).toHaveCount(0);
    await self('Tag auswerten').press('Enter');
    await expect(page.getByText('Zur Kenntnis genommen', { exact: true })).toBeVisible();
    await expect(totals).toHaveText(before);
    await load();
    await expect(reviewer.getByText('Zur Kenntnis genommen', { exact: true })).toBeVisible();
    await expect(confirm).toHaveCount(0);
  } finally {
    await reviewer.close();
  }
});
