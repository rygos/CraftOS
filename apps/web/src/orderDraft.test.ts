import { expect, test } from 'vitest';
import type { ContractFile, ContractVersion } from './contracts';
import { draftEligible, orderDraft } from './orderDraft';
import type { RegisterItem } from './projects';
import type { ProtectedApi } from './SignInPanel';

const id = (n: number) => '00000000-0000-4000-8000-00000000000' + n;
const item = { id: id(1), companyId: id(2), customerId: id(3), archived: false, fromQuote: true, canReadContract: true } as RegisterItem;
const lines = [{ name: 'Rohr', unit: 'm', quantity: '2.5', net: '15.00' }];
const current = { id: id(4), number: 2, work: { lines, currency: 'EUR', net: '15.00', delivery: '2030-01-03' } } as ContractVersion;
const order = { companyId: item.companyId, customerId: item.customerId, orderId: item.id, contractId: current.id,
  edition: 2, lines, agreedDate: current.work.delivery, net: current.work.net };
const party = { customerId: item.customerId, customerRevision: 5, recipientId: id(5), recipientRevision: 2, addressId: id(6) };
const route = { party, revision: 2 };
const recipient = { current: true, party, route };
const source = { order, recipient, fileId: id(7) };
const terms = { order, route };
const file = { id: source.fileId, status: 'draft', revision: 3, terms, invoices: [], approval: null };

test('offers a draft only for an active linked order with the same readable agreement', () => {
  const data = { order: { ...item }, versions: [current] } as unknown as ContractFile;
  expect(draftEligible(item, data)).toBe(true);
  for (const change of [{ archived: true }, { fromQuote: false }, { canReadContract: false },
    { id: id(8) }, { companyId: id(8) }, { customerId: id(8) }]) {
    expect(draftEligible({ ...item, ...change }, data)).toBe(false);
  }
  expect(draftEligible(item, { ...data, order: { ...data.order, fromQuote: false } })).toBe(false);
  expect(draftEligible(item, { ...data, versions: [] })).toBe(false);
});

function read(first: object, second?: object, abort?: number) {
  const scope = new AbortController();
  const paths: string[] = [];
  const api: ProtectedApi = async <T>(path: string, method?: string, body?: object, signal?: AbortSignal) => {
    expect([method, body]).toEqual(['GET', undefined]);
    expect(signal).toBe(scope.signal);
    paths.push(path);
    if (paths.length === abort) scope.abort();
    return (paths.length === 1 ? first : second) as T;
  };
  return { paths, result: orderDraft(api, item, current, scope.signal) };
}

test('follows only the exact source and its saved draft, including a verified alternate recipient', async () => {
  const { paths, result } = read(source, file);
  await expect(result).resolves.toBe(file);
  const company = '/billing/companies/' + item.companyId;
  expect(paths).toEqual([company + '/customers/' + item.customerId + '/orders/' + item.id, company + '/files/' + file.id]);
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

test('discards either late read after a scope change', async () => {
  for (const at of [1, 2]) {
    const { paths, result } = read(source, file, at);
    await expect(result).rejects.toMatchObject({ name: 'AbortError' });
    expect(paths).toHaveLength(at);
  }
});
