import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test, type Request } from '@playwright/test';
import { navigate } from './navigation';

test('prepares and saves one first draft from the accepted quote after migration', async ({ page, baseURL }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected the personal draft fixture');
  const { handle, password, actor, tenant, company, customer, recipient, quote, order, number, contract } =
    JSON.parse(readFileSync(join(directory, 'quote.json'), 'utf8'));
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  await page.goto('/mandanten');
  await page.getByLabel('Benutzername', { exact: true }).fill(handle);
  await page.getByLabel('Passwort', { exact: true }).fill(password);
  await page.getByLabel('Gerätename', { exact: true }).fill('Büro West');
  await button('Anmelden').click();
  await button('Auftragsgebundene Regeln').click();
  await navigate(page, 'Angebote');
  await button('Handwerk Nord').click();
  const row = page.getByRole('row').filter({ has: button('Bad West') });
  await expect(row).toContainText('Angenommen');

  const root = baseURL + '/api/v1/tenants/' + tenant;
  const version = '?companyId=' + company + '&revision=1';
  const conversion = '/projects/orders/from-quote/' + quote + version;
  const billing = '/billing/companies/' + company;
  const link = '/customers/' + customer + '/orders/' + order;
  const source = billing + link;
  const rules = source + '/draft-rules-v1?quoteId=' + quote + '&quoteRevision=1&contractId=' +
    contract + '&edition=1&recipientId=' + recipient + '&routeRevision=3';
  const initial = [conversion, '/billing', '/projects' + link + '/contract', source];
  const prepare = [...initial, conversion, '/billing', source, rules];

  // Observe the real requests, including unexpected searches, failed attempts and writes.
  const pending: Request[] = [];
  page.on('request', request => {
    if (new URL(request.url()).pathname.startsWith('/api/')) pending.push(request);
  });
  async function received(paths: string[], method = 'GET') {
    const requests = pending.splice(0);
    expect(requests.map(r => r.method() + ' ' + r.url())).toEqual(paths.map(p => method + ' ' + root + p));
    return Promise.all(requests.map(async request => {
      const response = await request.response();
      expect(response?.status()).toBe(200);
      return response!.json();
    }));
  }

  await button('Bad West').click();
  const open = button('Rechnung vorbereiten');
  await expect(open).toBeEnabled();
  const [selected] = await received(['/sales/quotes/' + quote + version]);
  expect(selected).toMatchObject({ id: quote, revision: 1, state: 'accepted', customer: { id: customer } });
  const editor = page.getByRole('dialog', { name: 'Rechnung vorbereiten' });
  const confirmed = editor.getByLabel('Vertragsstand, Empfänger und Beträge geprüft.');
  const lines = [{ name: 'Ventil', quantity: '2', unit: 'Stk', net: '40.00' }];

  async function prepareDraft() {
    await open.click();
    await expect(editor).toBeVisible();
    const [basis, , file, first, again, index, fresh, choices] = await received(prepare);
    expect(basis).toMatchObject({ terms: { quoteId: quote, revision: 1, items: lines }, order: { id: order } });
    expect(again).toEqual(basis);
    expect(file.versions).toMatchObject([{ id: contract, number: 1, work: { lines } }]);
    expect(first).toMatchObject({ fileId: null, order: { orderId: order, contractId: contract, lines },
      recipient: { current: true, route: { revision: 3, party: { customerId: customer, recipientId: recipient } } } });
    expect(fresh).toEqual(first);
    expect(choices).toMatchObject([{ revision: 3, version: 'Stand C' }, { revision: 2, version: 'Stand B' }]);
    await expect(editor).toContainText(number + ' · Bad West · Vertragsstand 1');
    await expect(editor.getByLabel('Rechnungsbetreff')).toHaveValue('Bad West');
    await expect(editor.getByLabel('Leistungsdatum')).toHaveValue(index.today);
    await expect(editor.getByText('Hausverwaltung K-2', { exact: true })).toBeVisible();
    await expect(editor).toContainText('Am Markt 1 · 28195 Bremen · DE');
    await expect(editor).toContainText('Käuferreferenz · N-1');
    await expect(editor.getByRole('list', { name: 'Vereinbarte Positionen' }).getByRole('listitem'))
      .toHaveText([/1\. Ventil\s*2 Stk\s*40,00 EUR/]);
    await expect(editor.getByText('Stand B', { exact: true })).toBeVisible();
    await expect(editor.locator('.bill-total')).toContainText('47,60 EUR');
    await expect(confirmed).not.toBeChecked();
    return index.today;
  }

  await prepareDraft();
  await button('Zurück zum Angebot').click();
  await expect(editor).toHaveCount(0);
  await expect(open).toBeFocused();
  expect(pending.length).toBe(0);

  const serviceDate = await prepareDraft();
  await confirmed.click();
  await expect(confirmed).toBeChecked();
  expect(pending.length).toBe(0);
  await button('Entwurf speichern').click();
  await expect(page.getByText('Entwurf gespeichert.', { exact: true })).toBeVisible();
  expect(pending.length).toBe(1);
  const submitted = pending[0].postDataJSON();
  const [saved] = await received([billing + '/files'], 'POST');
  expect(submitted).toEqual({ requestId: expect.any(String), draft: { customerId: customer, orderId: order,
    contractId: contract, recipientRevision: 3, ruleRevision: 2, serviceDate, subject: 'Bad West', months: 0,
    propertyService: false, orderReference: '', note: '', until: null, progress: null, tax: null } });
  expect(saved).toMatchObject({ id: expect.any(String), status: 'draft', revision: 1, preparedBy: actor,
    approval: null, invoices: [], terms: { subject: 'Bad West', serviceDate, rule: { revision: 2 },
      route: { revision: 3, party: { customerId: customer, recipientId: recipient } },
      order: { orderId: order, contractId: contract, lines }, totals: { net: '40.00', tax: '7.60', gross: '47.60' } } });

  await expect(editor).toHaveCount(0);
  await expect(page.locator('#quote-detail')).toHaveText('Bad West');
  await open.click();
  await expect(page.getByText(/Vorhandene Entwürfe finden Sie unter Rechnungen/)).toBeVisible();
  await expect(editor).toHaveCount(0);
  const [, , , existing] = await received(initial);
  expect(existing).toMatchObject({ fileId: saved.id, order: { orderId: order, contractId: contract } });
  expect(pending.length).toBe(0);
});
