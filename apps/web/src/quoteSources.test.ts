import { expect, test } from 'vitest';
import type { CatalogControls } from './catalog';
import { quoteSources } from './quoteSources';

const company = { id: 'north', name: 'Nord' };
const rights = { compose: true, print: false, release: false, orders: false, proof: false, assemblies: true, estimates: true };
const forms = { enabled: true, print: true, items: [{ id: 'first', available: true }], next: null };
const templates = '/documents/companies/north/templates';
const search = '/crm/customers/search';
const catalog = '/catalog/assemblies';
const costs = '/sales/estimates';

function fixture() {
  const request = new AbortController();
  const calls: string[] = [];
  const replies = new Map<string, ReturnType<typeof Promise.withResolvers<unknown>>>();
  const api: CatalogControls['api'] = async <T>(path: string, method?: string, body?: object, signal?: AbortSignal) => {
    expect(signal).toBe(request.signal);
    expect([method, body]).toEqual(path === search ? ['POST', {}] : ['GET', undefined]);
    calls.push(path);
    const reply = Promise.withResolvers<unknown>();
    replies.set(path, reply);
    // Deliberately deliver late responses even when the transport has been cancelled.
    return await reply.promise as T;
  };
  return { request, api, calls, reply: (path: string) => replies.get(path)! };
}

test('no editor data before a usable template, no automatic pagination or denied access', async () => {
  for (const page of [{ ...forms, items: [] }, { ...forms, enabled: false },
    { ...forms, items: [{ available: false }], next: 'more' }]) {
    const f = fixture();
    const result = quoteSources(f.api, company, rights, f.request);
    f.reply(templates).resolve(page);
    await expect(result).resolves.toEqual({ kind: 'missing', next: page.next });
    expect(f.calls).toEqual([templates]);
  }
  const f = fixture();
  await expect(quoteSources(f.api, company, { ...rights, compose: false }, f.request)).rejects.toBe(403);
  expect(f.calls).toEqual([]);
  const result = quoteSources(f.api, company, rights, f.request);
  f.reply(templates).resolve({ ...forms, print: false });
  await expect(result).rejects.toBe(403);
  expect(f.calls).toEqual([templates]);
});

test('one template page first, then all and only the allowed independent sources in parallel', async () => {
  for (const assemblies of [true, false]) for (const estimates of [true, false]) {
    const f = fixture();
    const result = quoteSources(f.api, company, { ...rights, assemblies, estimates }, f.request, 'more');
    const path = templates + '?after=more';
    expect(f.calls).toEqual([path]);
    f.reply(path).resolve(forms);
    await expect.poll(() => f.calls.length).toBe(2 + Number(assemblies) + Number(estimates));
    expect(f.calls).toEqual([path, search, ...assemblies ? [catalog] : [], ...estimates ? [costs] : []]);
    if (estimates) f.reply(costs).resolve('costs');
    if (assemblies) f.reply(catalog).resolve('catalog');
    f.reply(search).resolve('customers');
    await expect(result).resolves.toEqual({ kind: 'ready', customers: 'customers',
      resources: { forms, company, assemblies: assemblies ? 'catalog' : null, estimates: estimates ? 'costs' : null } });
  }
});

test('late access denials outrank transient errors and 401 cancels outstanding reads', async () => {
  for (const denial of [401, 403, 404]) {
    const f = fixture();
    const result = quoteSources(f.api, company, rights, f.request);
    f.reply(templates).resolve(forms);
    await expect.poll(() => f.calls.length).toBe(4);
    f.reply(search).reject(new Error('offline'));
    f.reply(catalog).reject(denial === 401 ? 403 : 409);
    f.reply(costs).reject(denial);
    await expect(result).rejects.toBe(denial);
    expect(f.request.signal.aborted).toBe(denial === 401);
  }
});

test('cancellation stops follow-up requests and rejects late complete responses', async () => {
  for (const early of [true, false]) {
    const f = fixture();
    const result = quoteSources(f.api, company, rights, f.request);
    if (early) f.request.abort();
    f.reply(templates).resolve(forms);
    if (!early) {
      await expect.poll(() => f.calls.length).toBe(4);
      f.request.abort();
      for (const path of [search, catalog, costs]) f.reply(path).resolve({});
    }
    await expect(result).rejects.toMatchObject({ name: 'AbortError' });
    expect(f.calls).toHaveLength(early ? 1 : 4);
  }
});
