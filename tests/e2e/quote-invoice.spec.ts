import { expect, test } from '@playwright/test';
import { navigate } from './navigation';

const id = (n: number) => '00000000-0000-4000-8000-' + n.toString().padStart(12, '0');
const tenant = { id: id(20), name: 'Werkstatt', canManage: false, revision: 1, members: [] };
const actor = id(21), root = '/tenants/' + tenant.id;
const companyId = id(1), customerId = id(2), orderId = id(3);
const company = { id: companyId, name: 'Montage Nord' };
const quote = { id: id(4), companyId, customer: { id: customerId, name: 'Besteller', number: 'K1' },
  title: 'Angebot Bad', state: 'accepted', currency: 'EUR', revision: 2, issued: '2029-12-01', validUntil: '2030-01-31',
  occurredAt: '2029-12-01T10:00:00Z', actorId: actor, german: { title: 'Angebot Bad', recipient: 'Besteller' },
  variants: [{ id: id(7), name: 'Bad', net: '30.00', items: [], packages: [] }] };
const order = { id: orderId, companyId, customerId, title: 'Bad', number: 'A1', fromQuote: true };
const terms = { quoteId: quote.id, revision: 2, companyId, customerId, acceptanceId: id(5), releaseId: id(6),
  variantId: id(7), digest: 'A'.repeat(64), currency: 'EUR' };
const work = { lines: [{ name: 'Ventil', quantity: '2', unit: 'Stk', net: '40.00' }],
  delivery: '2030-01-01', net: '40.00', currency: 'EUR' };
const edition = { id: id(8), number: 3, work };
const party = { customerId, recipientId: id(9), recipientRevision: 2, customerRevision: 8, addressId: id(10),
  address: { street: 'Markt 1', postalCode: '10115', city: 'Berlin', country: 'DE' },
  name: 'Hausverwaltung', kind: 'business', number: 'K2' };
const source = { fileId: null, recipient: { current: true, party,
  route: { revision: 6, party, kind: 'b2b', email: 'test@example.invalid', buyerReference: 'R1' } },
  order: { ...order, orderId, contractId: edition.id, edition: edition.number, net: work.net,
    lines: work.lines, agreedDate: work.delivery } };
const query = '?companyId=' + companyId;
const conversion = '/projects/orders/from-quote/' + quote.id + query + '&revision=2';
const path = '/billing/companies/' + companyId;
const link = '/customers/' + customerId + '/orders/' + orderId;
const lookup = path + link, contract = '/projects' + link + '/contract';
const rulesPath = lookup + '/draft-rules-v1?quoteId=' + quote.id + '&quoteRevision=2&contractId=' +
  id(8) + '&edition=3&recipientId=' + id(9) + '&routeRevision=6';
const sequence = [conversion, '/billing', contract, lookup, conversion, '/billing', lookup, rulesPath];

test.use({ timezoneId: 'Europe/Berlin' });

for (const scenario of ['cancel', 'save', 'conflict', 'expiry', 'revoked'] as const) {
  test('accepted quote to first invoice · intercepted ' + scenario + ' after migration', async ({ page, baseURL }) => {
    const reads: string[] = [], errors: string[] = [], writes: unknown[] = [];
    const button = (name: string) => page.getByRole('button', { name, exact: true });
    let release!: () => void;
    const held = new Promise<void>(resolve => { release = resolve; });
    page.on('pageerror', e => errors.push(e.name));
    if (scenario === 'cancel') await page.setViewportSize({ width: 390, height: 844 });
    await page.clock.install({ time: new Date('2030-01-01T06:00:00Z') });
    await page.route('**/*', async route => {
      const req = route.request(), url = new URL(req.url());
      const unexpected = () => { errors.push(req.method() + ' ' + url.pathname); return route.abort(); };
      if (url.origin !== baseURL) return unexpected();
      if (req.method() === 'GET' && /^\/(mandanten|assets\/[A-Za-z0-9_.-]+|craftos\.svg)$/.test(url.pathname))
        return route.continue();
      if (!url.pathname.startsWith('/api/v1/')) return unexpected();
      const api = url.pathname.slice('/api/v1'.length) + url.search;
      const reply = (json: unknown, status = 200) =>
        route.fulfill({ status, json, headers: { 'cache-control': 'no-store' } });
      if (api === '/auth/providers' && req.method() === 'GET') return reply([]);
      if (api === '/auth/login' && req.method() === 'POST') return reply({ access: 'synthetic', sessionId: id(61),
        expiresAt: '2030-01-01T06:01:00Z', absoluteEnd: '2030-01-01T06:06:00Z' });
      if (req.headers().authorization !== 'Bearer synthetic') return unexpected();
      if (req.method() === 'POST' && api === root + '/organization/search' && !reads.length)
        return reply({ items: [company], next: null });
      if (req.method() === 'POST' && api === root + path + '/files' && (scenario === 'conflict' || scenario === 'save')) {
        writes.push(req.postDataJSON());
        if (scenario === 'conflict') return reply({}, 409);
        return reply({ id: id(22), revision: 1, status: 'draft', approval: null, invoices: [], preparedBy: actor,
          terms: { order: source.order, route: source.recipient.route, rule: { revision: 3 },
            subject: 'Bad', serviceDate: '2030-01-01', months: 0, propertyService: false, until: null,
            orderReference: null, note: null } });
      }
      if (req.method() !== 'GET') return unexpected();
      if (api === '/tenants') return reply({ userId: actor, tenantIds: [tenant.id] });
      if (api === '/users/me') return reply({ account: { id: actor, handle: 'office', displayName: 'Test',
        enabled: true, revision: 1 }, theme: 'light', density: 'standard', canManageUsers: false });
      if (api === '/tenants/choices') return reply({ items: [tenant], next: null });
      if (api === root) return reply(tenant);
      if (!api.startsWith(root + '/')) return unexpected();
      const p = api.slice(root.length);
      if (p === '/workspace') return reply({ quotes: true, invoices: true, orders: true });
      if (p === '/crm/customers/summary') return reply([]);
      if (p === '/sales/quotes/availability' + query) return reply({ enabled: true });
      if (p === '/sales/quotes/overview?through=2030-01-01&companyId=' + companyId && !reads.length)
        return reply({ total: 1, active: 0, expiring: 0, days: [], recent: [] });
      if (p === '/sales/quotes' + query) return reply({ items: [quote], rights: { orders: true }, next: null });
      if (p === '/sales/quotes/' + quote.id + query + '&revision=2') return reply(quote);
      reads.push(p);
      if (p === conversion) return reply({ order, terms });
      if (p === '/billing') return reply({ rights: { edit: true, verify: true }, companies: [company], today: '2030-01-01' });
      if (p === contract) return reply({ order, versions: [edition], changes: [{ status: 'pending', proposed: { lines: [{ name: 'Zusatz', quantity: '99', unit: 'Stk', net: '990.00' }] } }] });
      if (reads.length === sequence.length) {
        if (scenario === 'revoked') return reply({}, 403);
        if (scenario === 'expiry') await held;
      }
      if (p === rulesPath) return reply([{ revision: 3, effective: '2029-01-01', version: 'A',
        paymentDays: 14, taxBasisPoints: 1900, approvalRequired: true, autoDispatch: false, policy: null }]);
      if (p === lookup) return reply(source);
      return unexpected();
    });
    await page.goto('/mandanten');
    await page.getByLabel('Benutzername', { exact: true }).fill('office');
    await page.getByLabel('Passwort', { exact: true }).fill('synthetic-local-office-only');
    await page.getByLabel('Gerätename', { exact: true }).fill('Test');
    await button('Anmelden').click();
    await button(tenant.name).click();
    await navigate(page, 'Angebote');
    await expect(button(company.name)).toBeVisible();
    await button(company.name).click();
    await button(quote.title).click();
    const open = button('Rechnung vorbereiten');
    await expect(open).toBeEnabled();
    expect(reads).toEqual([]);
    await open.press('Enter');
    const editor = page.getByRole('dialog', { name: 'Rechnung vorbereiten' });
    await expect.poll(() => reads).toEqual(sequence);
    expect(writes).toEqual([]);
    if (scenario === 'revoked' || scenario === 'expiry') {
      if (scenario === 'expiry') {
        await page.clock.fastForward(61000);
        release();
      }
      await expect(open).toHaveCount(0);
    } else {
      await expect(editor).toBeVisible();
      await expect(editor.locator('#billing-compose')).toBeFocused();
      await expect(editor.getByLabel('Rechnungsbetreff')).toHaveValue('Bad');
      await expect(editor.getByText('Hausverwaltung', { exact: true })).toBeVisible();
      await expect(editor.getByRole('list', { name: 'Vereinbarte Positionen' })).toHaveText(/Ventil.*2 Stk.*40,00 EUR/);
      await expect(editor).not.toContainText(/Zusatz|Fremder Vorgang|30,00 EUR/);
      await expect(button('Empfängerdaten ändern')).toHaveCount(0);
      if (scenario === 'cancel') {
        await editor.getByLabel('Rechnungsbetreff').fill('Geändert');
        page.once('dialog', d => d.dismiss());
        await page.keyboard.press('Escape');
        await expect(editor.getByLabel('Rechnungsbetreff')).toHaveValue('Geändert');
        page.once('dialog', d => d.accept());
        await button('Zurück zum Angebot').click();
        await expect(open).toBeFocused();
      } else {
        await editor.getByLabel('Vertragsstand, Empfänger und Beträge geprüft.').check();
        expect(writes).toEqual([]);
        await button('Entwurf speichern').click();
        await expect(open).toBeEnabled();
        const saved = page.getByText('Entwurf gespeichert.', { exact: true });
        if (scenario === 'save') await expect(saved).toBeVisible();
        else await expect(saved).toHaveCount(0);
        expect(writes).toEqual([expect.objectContaining({ requestId: expect.any(String), draft: expect.objectContaining({
          customerId, orderId, contractId: edition.id, ruleRevision: 3, recipientRevision: 6, subject: 'Bad' }) })]);
      }
    }
    await expect(editor).toHaveCount(0);
    if (scenario !== 'conflict' && scenario !== 'save') expect(writes).toEqual([]);
    expect(reads).toEqual(sequence);
    expect(errors).toEqual([]);
  });
}
