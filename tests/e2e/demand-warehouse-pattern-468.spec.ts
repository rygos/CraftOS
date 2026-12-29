import { expect, test } from '@playwright/test';
import { navigate } from './navigation';

test('warehouse codes block invalid demand submissions in the browser (mock API)', async ({ page }) => {
  const tenant = { id: 'fixture', name: 'Testbetrieb', canManage: true, members: ['owner'], revision: 1 };
  const access = { companies: [{ id: 'office', name: 'Werk' }], rights: { edit: true } };
  const office = '/purchasing/companies/office';
  const empty = { items: [], next: null };
  const responses = new Map<string, unknown>([
    ['/tenants', { userId: 'owner', tenantIds: [tenant.id] }],
    ['/users/me', { account: { id: 'owner', displayName: 'Test' }, theme: 'light', density: 'standard' }],
    ['/tenants/choices', { items: [tenant], next: null }], ['/tenants/fixture', tenant],
    ['/workspace', { purchases: true }], ['/purchasing/access', access],
    [office + '/board', { access, open: empty, orders: empty }],
    ['/purchasing/suppliers', { items: [{ id: 's', number: 'GH', name: 'Beispiel', active: true }], next: null }],
    ['/purchasing/suppliers/s/article', { number: 'V', name: 'Ventil', supplierNumber: '17', variants: [] }]
  ]);
  const writes: unknown[] = [];
  const patternErrors: string[] = [];
  page.on('console', message => {
    if (message.text().includes('not a valid regular expression')) patternErrors.push(message.text());
  });
  await page.route('**/api/v1/**', route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.replace(/^\/api\/v1(\/tenants\/fixture(?=\/))?/, '');
    if (request.method() === 'POST' && path === office + '/demands') {
      writes.push(request.postDataJSON());
      return route.fulfill({ json: { orderId: null } });
    }
    if (request.method() !== 'GET' || !responses.has(path)) return route.fulfill({ status: 403 });
    return route.fulfill({ json: responses.get(path) });
  });

  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const field = (name: string) => page.getByLabel(name, { exact: true });
  await page.goto('/mandanten');
  await field('Lokaler Zugang').fill('synthetic-ui-only');
  await button('Verbinden').click();
  await field('Aktiver Mandant').selectOption(tenant.id);
  await navigate(page, 'Bestellungen');
  await button('Bedarf erfassen').click();
  await page.getByRole('combobox', { name: 'Lieferant', exact: true }).selectOption('s');
  await field('Lieferantenartikelnummer').fill('17');
  await button('Artikel suchen').click();
  await field('Menge').fill('2');
  await field('Einheit').fill('STK');
  await field('Einzelpreis netto in EUR').fill('12,50');
  await field('Benötigt bis').fill('2040-02-29');

  const warehouse = field('Lagerkürzel');
  const save = button('Bedarf speichern');
  const validity = () => warehouse.evaluate((input: HTMLInputElement) =>
    [input.validity.patternMismatch, input.form!.checkValidity(), input.form!.reportValidity()]);
  await expect(warehouse).toHaveAttribute('maxlength', '48');
  for (const code of ['H H', '-HH', '/HH', '_HH', '.HH', 'H@H', 'HÄ', 'H\\H',
    ' \u00a0 ', 'H\u00a0H', '\ufeffHH', 'HH\t']) {
    await warehouse.fill(code);
    expect(await validity(), code).toEqual([true, false, false]);
    await save.click();
    await expect(warehouse).toBeFocused();
  }
  // A scripted value can exceed the interactive maxlength.
  for (const code of ['A'.repeat(49), ' ' + 'A'.repeat(47) + '\u00a0']) {
    await warehouse.evaluate((input: HTMLInputElement, value) => { input.value = value; }, code);
    expect(await validity(), code).toEqual([true, false, false]);
    await save.click();
    await expect(warehouse).toBeFocused();
  }
  for (const code of ['1', 'a.b_c/D-2', 'A'.repeat(48), 'HH-01', ' HH-01 ',
    ' ' + 'A'.repeat(46) + '\u00a0', '\u00a0HH-01 ']) {
    await warehouse.fill(code);
    await expect(warehouse).toHaveValue(code);
    expect(await validity(), code).toEqual([false, true, true]);
  }
  const source = page.getByRole('combobox', { name: 'Art des Bedarfs', exact: true });
  await expect(source.getByRole('option')).toHaveText(['Lager']);
  const values = () => page.locator('form input, form select').evaluateAll(fields =>
    fields.map(field => (field as HTMLInputElement | HTMLSelectElement).value));
  const before = await values();
  const requests: string[] = [];
  page.on('request', request => requests.push(request.method()));
  for (const [topic, description] of [
    ['Art des Bedarfs', 'Lager: Geben Sie Lagerkürzel, Menge und Einheit ein. ' +
      'Ein Bedarf ändert keinen Bestand, löst keine Bestellung aus und gibt keinen Versand frei.'],
    ['Einzelpreis netto in EUR', 'Geben Sie den Nettopreis pro Einheit vor Abzug eines Rahmenrabatts ein.']
  ]) {
    const help = button('Hilfe: ' + topic);
    await help.focus();
    await page.keyboard.press('Enter');
    await expect(help).toHaveAttribute('aria-expanded', 'true');
    await expect(help).toHaveAccessibleDescription(description);
    await expect(page.getByText(description, { exact: true })).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(help).toHaveAttribute('aria-expanded', 'false');
    await expect(help).toBeFocused();
    expect(await values()).toEqual(before);
    expect(await validity()).toEqual([false, true, true]);
  }
  expect(requests).toEqual([]);
  expect(patternErrors).toEqual([]);
  expect(writes).toEqual([]);
  await save.click();
  await expect(button('Bedarf erfassen')).toBeVisible();
  expect(writes).toEqual([expect.objectContaining({
    warehouse: 'HH-01', quantity: '2', unit: 'STK', unitNet: '12.50', neededBy: '2040-02-29',
    supplierId: 's', supplierItem: '17', project: null, releasePlan: false
  })]);
});
