import { expect, test, type Page } from '@playwright/test';
import { checkPlanning, openPlanning } from './planning';

test.use({ hasTouch: true });
const show = 'Rechnungsentwurf ansehen';
const close = 'Zurück zum Vertrag';
const id = (n: number) => '00000000-0000-4000-8000-' + String(n).padStart(12, '0');

function example(n: number) {
  const companyId = id(1), customerId = id(2);
  const address = { street: 'Kai 1', postalCode: '24103', city: 'Kiel', country: 'DE' };
  const party = { customerId, customerRevision: 3, recipientId: customerId, recipientRevision: 3,
    address, addressId: id(3), name: 'Musterwerft', number: 'K-1', kind: 'business' };
  const route = { party, revision: 1, kind: 'b2b', email: 'qa@example.invalid', buyerReference: 'K-1',
    verifiedAt: '2030-01-01T12:00:00Z', evidence: 'Vertrag', verifiedBy: id(4) };
  const row = { id: id(10 + n), companyId, customerId, number: 'AU-' + n, name: 'Fenster', customer: party.name,
    fromQuote: true, archived: false, canReadContract: true, createdAt: route.verifiedAt };
  const work = { lines: [{ name: 'Rahmen ' + n, quantity: n + '.5', unit: 'm', net: '50.00' }],
    net: '50.00', currency: 'EUR', delivery: '2030-01-02' };
  const edition = { id: id(20 + n), work, number: 1, reference: 'Angebot ' + n, occurredAt: row.createdAt };
  const contract = { order: { ...row, title: row.name }, versions: [edition], revision: 1, changes: [], rights: {} };
  const order = { companyId, customerId, orderId: row.id, number: row.number, title: row.name, edition: 1,
    contractId: edition.id, net: work.net, lines: work.lines, agreedDate: work.delivery };
  const source = { order, recipient: { party, route, current: true }, fileId: id(30 + n) as string | null };
  const file = { id: source.fileId, revision: 3, status: 'draft', invoices: [], approval: null,
    terms: { subject: 'Leistung ' + n, order: { ...order }, route, serviceDate: work.delivery, months: 0,
      rule: { revision: 1, version: 'A', paymentDays: 14, seller: { name: 'Nord', address } },
      totals: { net: '50.00', tax: '9.50', gross: '59.50', rate: '19' } } };
  const path = '/billing/companies/' + companyId;
  const link = '/customers/' + customerId + '/orders/' + row.id;
  return { row, contract, source, file, agreement: '/projects' + link + '/contract', lookup: path + link,
    detail: path + '/files/' + file.id };
}

async function orders(page: Page, denial?: number | 'hidden') {
  if (denial === 'hidden') await page.route('**/workspace', async route => {
    const response = await route.fetch();
    expect(response.ok()).toBe(true);
    await route.fulfill({ response, json: { ...await response.json(), invoices: false } });
  });
  const initial = page.waitForResponse(r => r.url().endsWith('/projects/overview'));
  const button = await openPlanning(page, 'Angebotswerkstatt', 'Projekte & Aufträge');
  const response = await initial;
  expect(response.ok()).toBe(true);
  const root = response.url().slice(0, -'/projects/overview'.length);
  const first = example(1), selected = example(2);
  const list = '/projects/overview?orders=true';
  const reads: string[] = [], unexpected: string[] = [];
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const path = request.url().slice(root.length);
    if (request.url().startsWith(root + '/') && request.method() === 'GET' && request.postDataBuffer() === null) {
      reads.push(path);
      if (path === list) return route.fulfill({ json: { orders: true, projects: true, listingOrders: true,
        companies: [{ id: id(1), name: 'Nord' }], items: [first.row, selected.row], next: null } });
      for (const entry of [first, selected]) {
        if (path === entry.agreement) return route.fulfill({ json: entry.contract });
        if (path === entry.lookup) return route.fulfill({ json: entry.source });
        if (path === entry.detail) return typeof denial === 'number'
          ? route.fulfill({ status: denial }) : route.fulfill({ json: entry.file });
      }
    }
    unexpected.push(request.method());
    return route.abort();
  });
  await button('Aufträge').click();
  await expect(button('Vertrag öffnen für AU-2')).toBeVisible();
  expect(reads).toEqual([list]);
  reads.length = 0;
  return { button, first, selected, reads, unexpected, list };
}

test('opens only the linked draft in two actions and rechecks it on reopen after migration', async ({ page }) => {
  const { button, first, selected, reads, unexpected, list } = await orders(page);
  await page.setViewportSize({ width: 390, height: 844 });
  const actions: string[] = [];
  await page.exposeFunction('draftAction', (text: string) => { actions.push(text); });
  await page.evaluate(() => document.addEventListener('click', event => {
    const target = (event.target as Element).closest('button');
    if (target) void (window as Window & { draftAction?: (text: string) => void }).draftAction?.(target.textContent!.trim());
  }, true));
  await button('Vertrag öffnen für AU-2').press('Enter');
  await expect(page.getByText(/Angebot 2 ·/)).toBeVisible();
  expect(reads).toEqual([selected.agreement]);
  await button(show).tap();
  const view = page.locator('.billing-area');
  await expect(page.locator('#order-invoice-draft')).toBeFocused();
  expect(actions).toEqual(['Vertrag', show]);
  expect(reads).toEqual([selected.agreement, selected.lookup, selected.detail]);
  for (const text of ['Leistung 2', 'AU-2 · Vertrag 1', 'Musterwerft', 'Rahmen 2', '2,5 m', 'Entwurf · Stand 3 · nicht ausgestellt']) {
    await expect(view).toContainText(text);
  }
  await expect(view.locator('button')).toHaveText([close]);
  await expect(view.locator('form, input, select, a, textarea')).toHaveCount(0);
  await checkPlanning(page);
  await button(close).click();
  await expect(page.locator('#order-invoice-draft')).toHaveCount(0);
  await expect(page.getByText(/Angebot 2 ·/)).toBeVisible();
  selected.file.status = 'issued';
  await button(show).press('Enter');
  await expect(view).toContainText('Kein passender Rechnungsentwurf');
  await expect(view).not.toContainText('Leistung 2');
  await button(close).click();
  await button('Aufträge').click();
  await button('Vertrag öffnen für AU-1').click();
  await button(show).click();
  await expect(view).toContainText('Leistung 1');
  await expect(view).toContainText('1,5 m');
  expect(reads).toEqual([selected.agreement, selected.lookup, selected.detail, selected.lookup, selected.detail,
    list, first.agreement, first.lookup, first.detail]);
  expect(unexpected).toEqual([]);
});

test('never creates a missing draft or shows a superseded agreement after migration', async ({ page }) => {
  const { button, selected, reads, unexpected } = await orders(page);
  await button('Vertrag öffnen für AU-2').click();
  selected.source.fileId = null;
  await button(show).click();
  await expect(page.getByText(/Kein passender Rechnungsentwurf/)).toBeVisible();
  expect(reads).toEqual([selected.agreement, selected.lookup]);
  await button(close).click();
  selected.source.fileId = selected.file.id;
  selected.file.terms.order.contractId = id(99);
  await button(show).click();
  await expect(page.getByRole('alert')).toContainText('Stand hat sich geändert');
  await expect(page.locator('#order-invoice-draft')).toHaveCount(0);
  expect(reads).toEqual([selected.agreement, selected.lookup, selected.lookup, selected.detail]);
  expect(unexpected).toEqual([]);
});

for (const failure of ['hidden', 'company', 401, 403, 404, 409] as const) {
  test('guards the order invoice read for ' + failure + ' after migration', async ({ page }) => {
    const { button, selected, reads, unexpected } = await orders(page, failure === 'company' ? undefined : failure);
    await button('Vertrag öffnen für AU-2').click();
    await expect(page.locator('#contract-current')).toBeVisible();
    if (failure === 'hidden') {
      await expect(button(show)).toHaveCount(0);
      expect(reads).toEqual([selected.agreement]);
    } else {
      if (failure === 'company') selected.source.order.companyId = id(99);
      await button(show).click();
      await expect(page.getByRole('alert')).toContainText(failure === 401 ? 'abgelaufen' : failure === 403 ? 'nicht erlaubt'
        : failure === 409 ? 'Stand hat sich geändert' : 'Mandant nicht verfügbar');
      await expect(page.locator('#contract-current')).toHaveCount(failure === 409 ? 1 : 0);
      expect(reads).toEqual([selected.agreement, selected.lookup, ...failure === 'company' ? [] : [selected.detail]]);
    }
    await expect(page.locator('#order-invoice-draft')).toHaveCount(0);
    expect(unexpected).toEqual([]);
  });
}
