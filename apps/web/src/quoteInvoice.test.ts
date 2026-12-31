import { expect, test } from 'vitest';
import { quoteInvoice } from './quoteInvoiceSource';
import type { FileState } from './billing';
import type { ProtectedApi } from './SignInPanel';

const id = (n: number) => '00000000-0000-4000-8000-' + n.toString().padStart(12, '0');
const companyId = id(1), customerId = id(2), orderId = id(3);
const quote = { id: id(4), companyId, customer: { id: customerId, name: 'Nord', number: 'K1' },
  variants: [{ id: id(7) }], state: 'accepted' as const, currency: 'EUR', revision: 2 };
const conversion = '/projects/orders/from-quote/' + quote.id + '?companyId=' + companyId + '&revision=2';
const path = '/billing/companies/' + companyId;
const link = '/customers/' + customerId + '/orders/' + orderId;
const lookup = path + link;
const contract = '/projects' + link + '/contract';
const rulesPath = lookup + '/draft-rules-v1?quoteId=' + quote.id + '&quoteRevision=2&contractId=' +
  id(8) + '&edition=3&recipientId=' + id(9) + '&routeRevision=6';
const sequence = [conversion, '/billing', contract, lookup, conversion, '/billing', lookup, rulesPath];

function fixture() {
  const entry = { id: orderId, companyId, customerId, title: 'Bad', number: 'A1', fromQuote: true };
  const work = { lines: [{ name: 'Ventil', quantity: '2', unit: 'Stk', net: '40.00' }],
    delivery: '2030-01-01', net: '40.00', currency: 'EUR' };
  const terms = { quoteId: quote.id, revision: 2, companyId, customerId, acceptanceId: id(5), releaseId: id(6),
    variantId: id(7), digest: 'A'.repeat(64), currency: 'EUR' };
  const edition = { id: id(8), number: 3, work };
  const party = { customerId, recipientId: id(9), recipientRevision: 2, customerRevision: 8, addressId: id(10),
    address: { street: 'Markt 1', postalCode: '10115', city: 'Berlin', country: 'DE' }, name: 'Hausverwaltung' };
  const source = { fileId: null as string | null, recipient: { current: true, party, route: { revision: 6, party } },
    order: { ...entry, orderId, contractId: edition.id, edition: edition.number, net: work.net,
      lines: work.lines, agreedDate: work.delivery } };
  const index = { rights: { edit: true }, companies: [{ id: companyId, name: 'Nord' }] };
  const basis = { order: entry, terms };
  return structuredClone({ basis, index, agreement: { order: entry, versions: [edition],
    changes: [{ status: 'pending', proposed: { quantity: '99' } }] }, source,
    rules: [{ revision: 3 }] });
}

function check() {
  const first = fixture(), last = fixture();
  const responses = [first.basis, first.index, first.agreement, first.source, last.basis, last.index, last.source, last.rules];
  const paths: string[] = [];
  const read: ProtectedApi = async <T>(path: string, method = 'GET', body?: object) => {
    expect([method, body]).toEqual(['GET', undefined]);
    paths.push(path);
    return responses.shift() as T;
  };
  return { first, last, paths, read };
}

test('exact accepted order only, pass the fresh source and rules without invoice rows', async () => {
  const { paths, read, last } = check();
  const result = await quoteInvoice(quote, read);
  expect(paths).toEqual(sequence);
  expect(result.page).toEqual({ rules: [{ revision: 3 }] });
  expect(result.source).toBe(last.source);
  expect(result.source.recipient.party.recipientId).toBe(id(9));
  expect(result.source.order.lines[0].quantity).toBe('2');
});

test('no lookup for a follow-up draft, invalid revision, currency or invalid identity', async () => {
  const { read, paths } = check();
  for (const change of [{ state: 'draft' as const }, { acceptedRevision: 1 }, { currency: 'USD' },
    { revision: 0 }, { companyId: '../other' }, { id: '00000000-0000-0000-0000-000000000000' }]) {
    await expect(quoteInvoice({ ...quote, ...change }, read)).rejects.toBe(409);
  }
  expect(paths).toEqual([]);
});

test('a similar name, customer or company cannot substitute another order or accepted revision', async () => {
  for (const change of [{ id: id(90) }, { fromQuote: false }, { companyId: id(90) }, { customerId: id(90) }]) {
    const { first, read } = check();
    first.agreement.order = { ...first.agreement.order, ...change };
    await expect(quoteInvoice(quote, read)).rejects.toBe(409);
  }
  for (const change of [{ revision: 1 }, { acceptanceId: id(99) }, { digest: 'F'.repeat(64) },
    { quoteId: id(99) }, { releaseId: id(99) }, { variantId: id(99) }]) {
    const { last, read } = check();
    Object.assign(last.basis.terms, change);
    await expect(quoteInvoice(quote, read)).rejects.toBe(409);
  }
  for (const variants of [[], [{ id: id(20) }], [...quote.variants, ...quote.variants]]) {
    await expect(quoteInvoice({ ...quote, variants }, check().read)).rejects.toBe(409);
  }
  const { first, paths, read } = check();
  Object.assign(first.basis, { order: null, canCreate: true });
  await expect(quoteInvoice(quote, read)).rejects.toBe(409);
  expect(paths).toEqual([conversion]);
});

test('no first editor on an existing file, stale contract, pending lines or changed recipient', async () => {
  const changes: ((s: ReturnType<typeof fixture>['source']) => void)[] = [s => { s.fileId = id(99); },
    s => { s.order.contractId = id(99); }, s => { s.order.edition++; }, s => { s.order.orderId = id(90); },
    s => { s.order.lines[0].quantity = '99'; }, s => { s.order.net = '0'; }, s => { s.recipient.current = false; },
    s => { s.recipient.party.recipientId = id(90); }, s => { s.recipient.route.revision++; },
    s => { s.recipient.party.address.street = 'Markt 2'; }];
  for (const change of changes) {
    const { last, read } = check();
    change(last.source);
    await expect(quoteInvoice(quote, read)).rejects.toBeOneOf([404, 409]);
  }
});

test('loss of edit rights or company before the final source read stops the handoff', async () => {
  for (const change of [{ rights: { edit: false } }, { companies: [] }]) {
    const { last, paths, read } = check();
    Object.assign(last.index, change);
    await expect(quoteInvoice(quote, read)).rejects.toBe(403);
    expect(paths).toEqual(sequence.slice(0, -2));
  }
});


test('a company page or missing rule cannot replace the order-specific projection', async () => {
  for (const rules of [[], { rules: [{ revision: 2 }], items: [] }, [{ revision: 0 }]]) {
    const { read } = check();
    await expect(quoteInvoice(quote, async <T>(path: string) =>
      path === rulesPath ? rules as T : read<T>(path))).rejects.toBe(409);
  }
});

test('an unavailable or denied last lookup never returns the earlier source', async () => {
  for (const status of [401, 403, 404, 409]) {
    const { paths, read } = check();
    await expect(quoteInvoice(quote, async <T>(path: string) => {
      if (paths.length === 7 && path === rulesPath) throw status;
      return read<T>(path);
    })).rejects.toBe(status);
    expect(paths).toEqual(sequence.slice(0, -1));
  }
});

test('only the matching first draft receipt for this actor, contract and route can confirm a save', async () => {
  const { read, last } = check();
  const { checkDraft } = await quoteInvoice(quote, read);
  const sent = { subject: ' Bad ', serviceDate: '2030-01-02', months: 0, until: null,
    orderReference: ' Bestellnummer ', note: '  ', propertyService: false, ruleRevision: 3 };
  const receipt = { id: id(22), revision: 1, status: 'draft', approval: null, invoices: [], preparedBy: id(21),
    terms: { order: last.source.order, route: last.source.recipient.route, subject: 'Bad',
      serviceDate: sent.serviceDate, months: 0, until: null, propertyService: false, orderReference: 'Bestellnummer',
      note: null, rule: { revision: 3 } } } as unknown as FileState;
  expect(() => checkDraft(receipt, id(21), sent)).not.toThrow();
  expect(() => checkDraft(receipt, id(20), sent)).toThrow();
  for (const change of [{ subject: 'Anders' }, { serviceDate: '2030-01-01' }, { months: 3 },
    { until: '2030-12-31' }, { propertyService: true }, { orderReference: 'Andere' }, { note: 'Hinweis' },
    { rule: { revision: 2 } }]) {
    const other = structuredClone(receipt);
    Object.assign(other.terms, change);
    expect(() => checkDraft(other, id(21), sent)).toThrow();
  }
  for (const mutate of [
    (file: FileState) => { file.terms.order.contractId = id(90); },
    (file: FileState) => { file.terms.order.orderId = id(90); },
    (file: FileState) => { file.terms.route.party.recipientId = id(90); },
    (file: FileState) => { file.status = 'issued'; },
  ]) {
    const other = structuredClone(receipt);
    mutate(other);
    expect(() => checkDraft(other, id(21), sent)).toThrow();
  }
});
