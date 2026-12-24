import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { registerValveWarehouse } from './inventory-fixture';
import { navigate } from './navigation';

declare const axe: typeof axeCore;
test.use({ hasTouch: true });

test('tracks supplier ownership, storage permissions and availability by bin after migration', async ({ page }) => {
  const { button, click, fill, combo, main, bin, article, own } = await registerValveWarehouse(page, 'Platzprüfung');
  const viewport = page.viewportSize()!;
  const setupWrites: string[] = [];
  page.on('request', request => {
    if (request.method() === 'POST' && /\/warehouses(?:\/|$)/.test(new URL(request.url()).pathname)) {
      setupWrites.push(request.url());
    }
  });
  await click('Zum Lager');
  await click('Zur Lagerübersicht');
  await click('Lager anlegen');
  await page.setViewportSize({ width: 390, height: 844 });
  await fill('Lagername', 'Nicht speichern');
  const kindHelp = button('Hilfe: Lagertyp');
  const kindExplanation = main.getByText('Wählen Sie, wo der Bestand geführt wird:', { exact: false });
  await expect(kindHelp).toHaveAttribute('aria-expanded', 'false');
  await expect(kindExplanation).toBeHidden();
  await kindHelp.focus();
  await page.keyboard.press('Enter');
  await expect(kindExplanation).toBeVisible();
  await expect(kindHelp).toHaveAttribute('aria-expanded', 'true');
  await page.keyboard.press('Escape');
  await expect(kindHelp).toBeFocused();
  await expect(kindExplanation).toBeHidden();
  const placeHelp = button('Hilfe: Lagerort und Lagerplatz');
  await placeHelp.tap();
  await expect(main.getByText('Halle A und Regal 01 ergeben A / 01.', { exact: false })).toBeVisible();
  await expect(page.getByLabel('Lagername', { exact: true })).toHaveValue('Nicht speichern');
  await expect(combo('Lagertyp')).toHaveValue('main');
  expect(await main.evaluate(el => el.scrollWidth - el.clientWidth)).toBe(0);
  await page.addScriptTag({ content: axeCore.source });
  expect(await page.evaluate(async () =>
    (await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] })).violations.map(v => v.id))).toEqual([]);
  await placeHelp.tap();
  await click('Abbrechen');
  expect(setupWrites).toEqual([]);
  await page.setViewportSize(viewport);
  await main.getByRole('button', { name: /Teilelager.*NORD/ }).click();
  await click('Lagerzugriff');
  await button('Hilfe: Lagerzugriff').click();
  await expect(main.getByText('Ohne das entsprechende Buchungsrecht', { exact: false })).toBeVisible();
  await click('Zurück zum Lager');
  await article.click();
  const movements: string[] = [];
  page.on('request', request => {
    if (request.url().endsWith('/movements') && request.method() === 'POST') movements.push(request.url());
  });
  for (const [kind, quantity, reason] of [['in', '10', 'Gezählt'], ['consign', '8', 'Beistellung'], ['take', '3', 'Übernahme']]) {
    await click('Bestand buchen');
    await combo('Buchungsart').selectOption(kind);
    if (kind !== 'in') await expect(combo('Lieferant').locator('option:checked')).toContainText('Küstenwerk');
    await fill('Menge in STK', quantity);
    await fill('Buchungsgrund', reason);
    const submit = button(kind === 'take' ? 'Eigentum übernehmen' : 'Buchung bestätigen');
    await page.keyboard.press('Enter');
    await expect(submit).toBeEnabled();
    if (kind === 'take') {
      expect(movements).toHaveLength(2);
      let release!: () => void;
      const pending = new Promise<void>(resolve => { release = resolve; });
      await page.route('**/inventory/companies/*/levels/*/movements', async route => {
        await pending;
        await route.abort('failed');
      }, { times: 1 });
      try {
        await submit.click();
        await expect(page.getByText('Bestand wird gebucht …', { exact: true })).toBeVisible();
        await expect(submit).toBeDisabled();
        await expect(submit).toBeFocused();
        await page.keyboard.press('Enter');
        expect(movements).toHaveLength(3);
      } finally {
        release();
      }
      await expect(page.getByRole('alert')).toContainText('Die Rückmeldung fehlt.');
      await expect(page.getByLabel('Menge in STK')).toHaveValue('3');
      await expect(page.getByLabel('Buchungsgrund')).toHaveValue('Übernahme');
    }
    await submit.click();
    await expect(main.getByText(reason, { exact: true })).toBeVisible();
    await expect(own).toHaveText(kind === 'take' ? '13 STK' : '10 STK');
  }
  expect(movements).toHaveLength(4);
  await expect(main.getByText('5 STK', { exact: true })).toBeVisible();
  await click('Zum Lager');
  await bin.click();
  await expect(bin).toHaveAttribute('aria-pressed', 'true');
  await expect(bin.locator('svg.lucide-check')).toBeVisible();
  await expect(button('Alle Plätze')).toHaveAttribute('aria-pressed', 'false');
  await click('Platzfreigabe');
  await button('Hilfe: Platzfreigabe für Gefahrstoffe').tap();
  await expect(main.getByText('CraftOS beurteilt nicht die tatsächliche Eignung', { exact: false })).toBeVisible();
  await expect(button('Für Gefahrstoffe freigeben')).toBeVisible();
  expect(setupWrites).toEqual([]);
  await fill('Begründung', 'Synthetische Prüfung');
  await click('Für Gefahrstoffe freigeben');
  await expect(bin).toHaveAttribute('aria-pressed', 'true');
  await expect(main.getByText('Gefahrstoffe freigegeben', { exact: true })).toBeVisible();
  await article.click();
  await click('Gefahrstoff kennzeichnen');
  await fill('Gefahrstoffnummer', 'TEST-1');
  await fill('Stoffbezeichnung', 'Prüfmuster');
  await fill('Begründung', 'Stoffprüfung');
  await click('Eintrag speichern');
  await click('Bestand buchen');
  await expect(main.getByText('Eine freigegebene Sicherheitsinformation fehlt.')).toBeVisible();
  await expect(button('Buchung bestätigen')).toBeDisabled();
  await click('Abbrechen');
  await click('Sicherheitsinformation');
  await click('Eintrag ändern');
  await page.getByLabel('Sicherheitsinformation liegt vor').check();
  await fill('Dokument und Fassung', 'Muster 1');
  await fill('Sicherheitsinformation', 'Fiktive Sicherheitsinformation für die Prüfung.');
  await fill('Begründung', 'Muster hinterlegt');
  await click('Eintrag speichern');
  await click('Sicherheitsinformation');
  await click('Information freigeben');
  await fill('Begründung', 'Fiktive Prüfung');
  await click('Entscheidung bestätigen');
  await click('Bestand buchen');
  await expect(button('Buchung bestätigen')).toBeEnabled();
  await expect(combo('Lagerplatz').locator('option:checked')).toContainText('Armaturen');
  await click('Abbrechen');
  await navigate(page, 'Bedarfsermittlung');
  await main.getByRole('button', { name: /Eckventil.*NORD/ }).click();
  await expect(own).toHaveText('13 STK');
  await expect(button('Bestand buchen')).toHaveCount(0);
  await click('Lagerplätze öffnen');
  await expect(article).toBeVisible();
  await page.setViewportSize({ width: 320, height: 780 });
  await expect(bin).toBeVisible();
  await article.click();
  await expect(own).toHaveText('13 STK');
  await expect(main.getByText('5 STK', { exact: true })).toBeVisible();
  await expect(main.getByText('Freigegeben · Muster 1', { exact: true })).toBeVisible();
  expect(await main.evaluate(el => el.scrollWidth - el.clientWidth)).toBe(0);
  const issues = await page.evaluate(async () =>
    (await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] })).violations.map(v => v.id));
  expect(issues).toEqual([]);
});
