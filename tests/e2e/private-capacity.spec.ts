import { expect, test } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test('rechecks a private calendar block before booking team duty after migration', async ({ page, browser }) => {
  const tenant = 'Disposition · Fleetweg';
  const day = '2031-04-23';
  const title = 'Persönlicher Termin 23';
  const button = await openPlanning(page, tenant, 'Ressourcen');
  const field = (name: string) => page.getByLabel(name, { exact: true });
  const choice = (name: string) => page.getByRole('combobox', { name, exact: true });
  const coverage = page.getByRole('region', { name: 'Dienstabdeckung' });
  const people = page.getByRole('region', { name: 'Personal', exact: true });
  const member = people.getByRole('listitem').filter({ hasText: 'Mira Thiel' });
  const pick = (hour: string) => page.getByRole('button', { name: new RegExp('^Auswählen .*' + hour + ':00 Uhr$') });
  const preview = async () => {
    await button('Einsatz planen').click();
    await field('Einsatz').fill('Teamdienst Fleetweg');
    await choice('Diensttyp').selectOption({ label: 'Bereitschaft' });
    await choice('Team').selectOption({ label: 'Montage Nord' });
    await choice('Verantwortlich').selectOption({ label: 'Joris Brandt · NH-024' });
    await field('Beginn in Berlin').fill('08:00');
    await field('Zeitfenster').fill('3');
    await button('Zeiten prüfen').click();
    await expect(pick('08')).toBeVisible();
    await expect(pick('10')).toBeVisible();
  };

  await field('Datum').fill(day);
  await field('Beginn in Berlin').fill('09:00');
  await field('Dauer in Minuten').fill('60');
  await button('Anzeigen').click();
  await expect(coverage).toContainText(/23\..*2031.*09:00 Uhr · 60 Min\./);
  await expect(people).toContainText('3 von 3 frei');
  await preview();
  await pick('09').click();
  await expect(page.locator('#work-confirm')).toBeFocused();

  // A team member becomes unavailable between the dispatcher's preview and confirmation.
  const personal = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    const action = await openPlanning(personal, tenant, 'Kalender', 'b');
    await action('Termin anlegen').click();
    await personal.getByLabel('Titel', { exact: true }).fill(title);
    await personal.getByRole('combobox', { name: 'Sichtbarkeit', exact: true }).selectOption('private');
    await personal.getByLabel('Datum', { exact: true }).fill(day);
    await personal.getByLabel('Beginn', { exact: true }).fill('09:00');
    await personal.getByLabel('Dauer in Minuten', { exact: true }).fill('60');
    await action('Termin speichern').click();
    await expect(personal.locator('#calendar-result')).toHaveText('Termin gespeichert');

    const booking = page.waitForResponse(r => r.url().endsWith('/resources/book') && r.request().method() === 'POST');
    await button('Einsatz buchen').click();
    expect((await booking).status()).toBe(409);
    await expect(page.getByText('Bedingungen geändert. Bitte prüfen Sie die Zeitfenster erneut.')).toBeVisible();
    await expect(page.getByRole('main')).not.toContainText(title);
    await button('Stand neu laden').click();
    await expect(member).toContainText('Belegt');
    await expect(people).toContainText('2 von 3 frei');
    // Count actual visible duty status tags, not the explanatory context-help text.
    const gaps = coverage.getByRole('listitem').getByText('Unbesetzt', { exact: true });
    await expect(gaps).toHaveCount(2);
    for (const duty of ['Bereitschaft', 'Notdienst']) {
      await expect(coverage.getByRole('listitem').filter({ hasText: duty })
        .getByText('Unbesetzt', { exact: true })).toBeVisible();
    }
    await expect(page.getByRole('main')).not.toContainText(title);
    await preview();
    await expect(pick('09')).toHaveCount(0);
    await expect(page.getByRole('listitem').filter({ hasText: '09:00 Uhr' })).toContainText('Personal belegt');
    await expect(page.getByRole('main')).not.toContainText(title);
    await checkPlanning(page);

    await action('Im Kalender anzeigen').click();
    await action(title + ' absagen').click();
    await action('Absage bestätigen').click();
    await expect(personal.locator('#calendar-result')).toHaveText('Termin abgesagt');
  } finally {
    await personal.close();
  }

  await button('Eingaben prüfen').click();
  await button('Zeiten prüfen').click();
  await pick('09').click();
  await button('Einsatz buchen').click();
  await button('Auslastung öffnen').click();
  await expect(coverage.getByRole('listitem').filter({ hasText: 'Bereitschaft' })).toContainText('Lückenlos');
  await expect(coverage.getByRole('listitem').filter({ hasText: 'Notdienst' })).toContainText('09:00–10:00');
});
