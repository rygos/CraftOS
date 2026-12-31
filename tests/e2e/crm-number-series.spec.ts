import { expect, test } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { navigate } from './navigation';

declare const axe: typeof axeCore;
test.use({ hasTouch: true });
test('configures tenant-wide CRM numbers and creates immutable automatic customers and properties after migration', async ({ page }) => {
  const button = (name: string) => page.getByRole('button', { name, exact:true });
  const click = (name:string) => button(name).click();
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill(readFileSync(join(process.env.CRAFTOS_E2E_ACCOUNTS!, 'a'), 'utf8').trim());
  await click('Verbinden');
  await page.getByLabel('Neuer Mandantenname').fill('CRM Nummern Test');
  await click('Mandant anlegen');
  await navigate(page,'Unternehmensstruktur');
  await click('Neue Gesellschaft');
  await page.getByLabel('Firmenname').fill('Nummernwerk GmbH');
  await page.getByLabel('Rechtsform').fill('GmbH');
  await page.getByLabel('Sitz').fill('Bremen');
  await click('Gesellschaft speichern');
  await click('Unternehmenskonfiguration');
  let writes = 0, previews = 0, saves = 0;
  page.on('request', request => {
    const path = new URL(request.url()).pathname;
    const method = request.method();
    if (path.startsWith('/api/v1/') && ['POST', 'PUT', 'PATCH', 'DELETE'].includes(method)) writes++;
    if (method === 'POST' && /\/crm\/number-series\/(customer|property)\/preview$/.test(path)) previews++;
    if (method === 'PUT' && /\/crm\/number-series\/(customer|property)$/.test(path)) saves++;
  });
  async function configure(kind:string, pattern:string, start:string, expected:string) {
    await click(kind+'nummernkreis öffnen');
    const panel = page.getByRole('region',{name:kind+'nummernkreis',exact:true});
    await expect(panel).toContainText('Mandantenweit · alle Gesellschaften');
    const before = { writes, previews, saves };
    // The existing labels contain option/help text; use the same scoped
    // nonexact locators as the deliberate input actions below.
    const fields = ['Vergabemodus', 'Nummernformat', 'Mindeststellen', 'Gewünschter nächster Zähler', 'Grund der Änderung']
      .map(name => panel.getByLabel(name));
    async function snapshotFields() {
      const current: string[] = [];
      for (const field of fields) {
        await expect(field).toHaveCount(1);
        await expect(field).toBeVisible();
        current.push(await field.inputValue());
      }
      return current;
    }
    const values = await snapshotFields();
    const save = panel.getByRole('button', { name: 'CRM-Nummernkreis speichern', exact: true });
    await expect(save).toBeDisabled();
    await page.setViewportSize({ width: 320, height: 720 });
    await page.addScriptTag({ content: axeCore.source });
    for (const [topic, explanation] of [
      ['Geltungsbereich der CRM-Nummernkreise', 'Jeder Kreis gilt für alle Gesellschaften dieses Mandanten'],
      ['Sicherer nächster CRM-Zähler', 'Übernehmen Sie die Untergrenze oder ändern Sie Eingaben, prüfen Sie erneut'],
    ]) {
      const help = panel.getByRole('button', { name: 'Hilfe: ' + topic, exact: true });
      const text = panel.getByText(explanation, { exact: false });
      await expect(help).toHaveAttribute('aria-expanded', 'false');
      await expect(text).toBeHidden();
      await help.focus();
      await page.keyboard.press('Enter');
      await expect(help).toHaveAttribute('aria-expanded', 'true');
      await expect(text).toBeVisible();
      await page.keyboard.press('Escape');
      await expect(help).toBeFocused();
      await expect(text).toBeHidden();
      await help.tap();
      await expect(text).toBeVisible();
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
      expect(await page.evaluate(async () => (await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] })).violations.map(v => v.id))).toEqual([]);
      await help.tap();
      await expect(help).toHaveAttribute('aria-expanded', 'false');
      await expect(text).toBeHidden();
    }
    expect(await snapshotFields()).toEqual(values);
    await expect(save).toBeDisabled();
    expect({ writes, previews, saves }).toEqual(before);
    await panel.getByLabel('Vergabemodus').selectOption('automatic');
    await panel.getByLabel('Nummernformat').fill(pattern);
    await panel.getByLabel('Mindeststellen').fill('4');
    await panel.getByLabel('Gewünschter nächster Zähler').fill(start);
    await panel.getByLabel('Grund der Änderung').fill('Synthetische Prüfung');
    await panel.getByRole('button',{name:'Sicheren Zähler prüfen'}).click();
    await expect(panel.getByRole('status')).toContainText(expected);
    expect({ writes, previews, saves }).toEqual({ writes: before.writes + 1, previews: before.previews + 1, saves: before.saves });
    await page.setViewportSize({width:320,height:720});
    expect(await page.evaluate(()=>document.documentElement.scrollWidth)).toBe(320);
    await page.addScriptTag({content:axeCore.source});
    expect(await page.evaluate(async ()=>(await axe.run({runOnly:['wcag2a','wcag2aa','wcag21a','wcag21aa']})).violations.map(v=>v.id))).toEqual([]);
    await panel.getByRole('button',{name:'CRM-Nummernkreis speichern'}).click();
    await expect(panel).toContainText('Aktueller Modus: Automatisch');
    await expect(panel).toContainText(expected);
    expect({ writes, previews, saves }).toEqual({ writes: before.writes + 2, previews: before.previews + 1, saves: before.saves + 1 });
    await click('Zur Nummernkreisübersicht');
  }
  await configure('Kunden','KD-{NR}','5','KD-0005');
  await configure('Objekt','OB-{NR}','7','OB-0007');
  await navigate(page,'Kundenstamm');
  // Hold a real config response: the list's identically named filter must disappear immediately.
  let release!: () => void;
  const gate = new Promise<void>(resolve => { release = resolve; });
  await page.route('**/crm/number-series/customer', async route => {
    await gate;
    await route.continue();
  }, { times: 1 });
  const held = page.waitForRequest(r => r.url().endsWith('/crm/number-series/customer') && r.method() === 'GET');
  const settled = page.waitForResponse(r => r.url().endsWith('/crm/number-series/customer') && r.request().method() === 'GET');
  try {
    await click('Kunde anlegen');
    await held;
    await expect(page.locator('#customer-editor-loading')).toBeVisible();
    await expect(page.locator('#customer-search')).toHaveCount(0);
    await expect(page.getByLabel('Kundenart', { exact: true })).toHaveCount(0);
    await click('Abbrechen');
    await expect(page.locator('#customer-search')).toBeVisible();
  } finally { release(); }
  expect((await settled).status()).toBe(200);
  await expect(page.locator('#customer-editor')).toHaveCount(0);
  await expect(page.locator('#customer-search')).toBeVisible();

  // Failure must not guess a mode; retry with a real unmodified server response.
  await page.route('**/crm/number-series/customer', route => route.abort('failed'), { times: 1 });
  await click('Kunde anlegen');
  await expect(page.getByText('Der Kundennummernmodus konnte nicht geladen werden.', { exact: false })).toBeVisible();
  await expect(page.getByLabel('Kundenart', { exact: true })).toHaveCount(0);
  await click('Erneut versuchen');
  const editor = page.getByRole('region', { name: 'Kunde anlegen', exact: true });
  await expect(editor).toBeVisible();
  await editor.getByRole('combobox', { name: 'Kundenart', exact: true }).selectOption('business');
  await expect(editor.getByRole('combobox', { name: 'Kundenart', exact: true })).toHaveValue('business');
  await expect(page.getByLabel('Kundennummer',{exact:true})).toHaveCount(0);
  await expect(page.getByText('Automatische Vergabe beim Speichern.',{exact:false})).toContainText('KD-0005');
  await page.getByLabel('Kundenname').fill('Automatischer Kunde');
  await click('Kunde speichern');
  await expect(page.locator('#customer-profile')).toHaveText('Automatischer Kunde');
  await expect(page.getByText('Geschäftskunde', { exact: true })).toBeVisible();
  await expect(page.getByText('KD-0005',{exact:true})).toBeVisible();
  await click('Kunde bearbeiten');
  await expect(page.getByLabel('Kundennummer',{exact:true})).toHaveAttribute('readonly','');
  await page.getByLabel('Kundenname').fill('Automatischer Kunde korrigiert');
  await click('Kunde speichern');
  await expect(page.locator('#customer-profile')).toHaveText('Automatischer Kunde korrigiert');
  await expect(page.getByText('KD-0005',{exact:true})).toBeVisible();
  await page.getByRole('button',{name:'Immobilien',exact:true}).click();
  await click('Immobilie anlegen');
  await expect(page.getByLabel('Objektnummer',{exact:true})).toHaveCount(0);
  await expect(page.getByText('Automatische Vergabe beim Speichern.',{exact:false})).toContainText('OB-0007');
  await page.getByLabel('Objektname').fill('Automatisches Objekt');
  const created = page.waitForResponse(r => r.url().endsWith('/properties') && r.request().method() === 'POST');
  await click('Immobilie speichern');
  expect((await created).status()).toBe(200);
  const object = page.getByRole('region', { name: 'Automatisches Objekt', exact: true });
  await expect(object).toBeVisible();
  await expect(object.getByText('OB-0007 · Automatischer Kunde korrigiert · Aktiv', { exact: true })).toBeVisible();
  await click('Zur Objektliste');
  const row = page.getByRole('row').filter({ has: button('Automatisches Objekt') });
  await expect(row.getByText('OB-0007', { exact: true })).toBeVisible();
});
