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
  expect(patternErrors).toEqual([]);
  expect(writes).toEqual([]);
  await save.click();
  await expect(button('Bedarf erfassen')).toBeVisible();
  expect(writes).toEqual([expect.objectContaining({
    warehouse: 'HH-01', quantity: '2', unit: 'STK', unitNet: '12.50', neededBy: '2040-02-29',
    supplierId: 's', supplierItem: '17', project: null, releasePlan: false
  })]);
});
