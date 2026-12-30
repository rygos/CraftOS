import { expect, test } from 'vitest';
import type { ContractFile, ContractVersion } from './contracts';
import { draftEligible, orderDraft } from './orderDraft';
import type { RegisterItem } from './projects';
import type { ProtectedApi } from './SignInPanel';

const id = (n: number) => '00000000-0000-4000-8000-00000000000' + n;
const item = { id: id(1), name: 'Einbau', number: 'A-1', companyId: id(2), customerId: id(3), archived: false, fromQuote: true, canReadContract: true } as RegisterItem;
const lines = [{ name: 'Rohr', unit: 'm', quantity: '2.5', net: '15.00' }];
const current = { id: id(4), number: 2, work: { lines, currency: 'EUR', net: '15.00', delivery: '2030-01-03' } } as ContractVersion;
const order = { number: item.number, title: item.name, companyId: item.companyId, customerId: item.customerId, orderId: item.id, contractId: current.id,
  edition: 2, lines, agreedDate: current.work.delivery, net: current.work.net };
const address = { street: 'Kai 1', postalCode: '24103', city: 'Kiel', country: 'DE' };
const party = { address, name: 'Hafen', number: 'K-1', kind: 'business', customerId: item.customerId, customerRevision: 5, recipientId: id(5), recipientRevision: 2, addressId: id(6) };
const route = { party, revision: 2, kind: 'b2b', email: 'qa@example.invalid', vendorNumber: null,
  buyerReference: 'K-1', evidence: 'Vertrag', verifiedBy: id(8), verifiedAt: '2030-01-01T00:00:00Z' };
const recipient = { current: true, party, route };
const source = { order, recipient, fileId: id(7) };
const terms = { order, route };
const file = { id: source.fileId, status: 'draft', revision: 3, terms, invoices: [], approval: null };

test('offers a draft only for an active linked order with the same readable agreement', () => {
  const data = { order: { ...item, title: item.name }, versions: [current] } as unknown as ContractFile;
  expect(draftEligible(item, data)).toBe(true);
  for (const change of [{ archived: true }, { fromQuote: false }, { canReadContract: false },
    { id: id(8) }, { companyId: id(8) }, { customerId: id(8) }]) {
    expect(draftEligible({ ...item, ...change }, data)).toBe(false);
  }
  expect(draftEligible(item, { ...data, order: { ...data.order, fromQuote: false } })).toBe(false);
  expect(draftEligible(item, { ...data, versions: [] })).toBe(false);
});

function read(first: object, second?: object, abort?: number, fresh: object = first) {
  const scope = new AbortController();
  const paths: string[] = [];
  const api: ProtectedApi = async <T>(path: string, method?: string, body?: object, signal?: AbortSignal) => {
    expect([method, body]).toEqual(['GET', undefined]);
    expect(signal).toBe(scope.signal);
    paths.push(path);
    if (paths.length === abort) scope.abort();
    return (paths.length === 1 ? first : paths.length === 2 ? second : fresh) as T;
  };
  return { paths, result: orderDraft(api, item, current, scope.signal) };
}

test('follows only the exact source and its saved draft, including a verified alternate recipient', async () => {
  const { paths, result } = read(source, file);
  await expect(result).resolves.toBe(file);
  const company = '/billing/companies/' + item.companyId;
  const lookup = company + '/customers/' + item.customerId + '/orders/' + item.id;
  expect(paths).toEqual([lookup, company + '/files/' + file.id, lookup]);
});

test('does not follow missing, ambiguous, foreign or stale source data', async () => {
  const missing = read({ ...source, fileId: null });
  await expect(missing.result).resolves.toBeNull();
  expect(missing.paths).toHaveLength(1);
  for (const change of [{ fileId: '../files' }, { fileId: [file.id] }, { order: { ...order, companyId: id(8) } },
    { order: { ...order, orderId: id(8) } }, { order: { ...order, customerId: id(8) } }]) {
    const { paths, result } = read({ ...source, ...change });
    await expect(result).rejects.toBe(404);
    expect(paths).toHaveLength(1);
  }
  for (const change of [{ recipient: { ...recipient, current: false } }, { order: { ...order, edition: 1 } },
    { order: { ...order, contractId: id(8) } }, { order: { ...order, lines: [{ ...lines[0], quantity: '3' }] } }]) {
    const { paths, result } = read({ ...source, ...change });
    await expect(result).rejects.toBe(409);
    expect(paths).toHaveLength(1);
  }
});

test('rejects mismatched file identity, stale agreement or recipient and excludes non-drafts', async () => {
  await expect(read(source, { ...file, id: id(8) }).result).rejects.toBe(404);
  for (const change of [{ order: { ...order, companyId: id(8) } }, { order: { ...order, orderId: id(8) } }]) {
    await expect(read(source, { ...file, terms: { ...terms, ...change } }).result).rejects.toBe(404);
  }
  for (const change of [{ order: { ...order, contractId: id(9) } }, { route: { ...route, revision: 1 } },
    { route: { ...route, party: { ...party, recipientRevision: 1 } } }]) {
    await expect(read(source, { ...file, terms: { ...terms, ...change } }).result).rejects.toBe(409);
  }
  for (const change of [{ status: 'issued' }, { status: 'submitted' }, { approval: {} }, { invoices: [{}] }]) {
    await expect(read(source, { ...file, ...change }).result).resolves.toBeNull();
  }
});

test('rechecks identity, accepted work and recipient after the file, without guessing name equivalence', async () => {
  for (const change of [{ companyId: id(9) }, { customerId: id(9) }, { orderId: id(9) }]) {
    const fresh = { ...source, order: { ...order, ...change } };
    await expect(read(source, file, undefined, fresh).result).rejects.toBe(404);
  }
  const changes = [
    { fileId: null }, { fileId: id(9) }, { recipient: { ...recipient, current: false } },
    ...[{ contractId: id(9) }, { edition: 3 }, { title: 'einbau' }, { number: 'A-2' }, { net: '14.00' },
      ...[{ name: 'rohr' }, { name: ' Rohr' }, { unit: 'mm' }, { net: '14.00' }, { quantity: '2.6' }]
        .map(change => ({ lines: [{ ...lines[0], ...change }] }))].map(change => ({ order: { ...order, ...change } })),
    ...[{ revision: 3 }, { email: 'other@example.invalid' }].map(change => ({
      recipient: { ...recipient, route: { ...route, ...change } }
    })),
    ...[{ customerRevision: 6 }, { recipientId: id(9) }, { recipientRevision: 3 }, { addressId: id(9) },
      { address: { ...address, street: 'Kai 2' } }].map(change => {
      const updated = { ...party, ...change };
      return { recipient: { party: updated, current: true, route: { ...route, party: updated } } };
    })
  ];
  for (const change of changes) {
    const { paths, result } = read(source, file, undefined, { ...source, ...change });
    await expect(result).rejects.toBe(409);
    expect(paths).toHaveLength(3);
  }
});

test('discards a late response after scope loss even if the transport ignores cancellation', async () => {
  for (const at of [1, 2, 3]) {
    const { paths, result } = read(source, file, at);
    await expect(result).rejects.toMatchObject({ name: 'AbortError' });
    expect(paths).toHaveLength(at);
  }
});
