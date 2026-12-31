import { expect, test } from 'vitest';
import { DraftAttempts } from './draftAttempts';

test('only an unresolved write in the same verified personal, company and quotation scope is visible', () => {
  const host = new DraftAttempts();
  const quote = host.forQuote('a', 'tenant', 'company', 'quote', 2);
  expect(quote.sent).toThrow();
  host.identify('a');
  host.select('a', 'tenant');
  expect(quote.unresolved()).toBe(false);
  const old = quote.sent();
  host.identify('a');
  host.select('a', 'tenant');
  expect(host.forQuote('a', 'tenant', 'company', 'quote', 2).unresolved()).toBe(true);
  expect(host.forQuote('a', 'tenant', 'other', 'quote', 2).unresolved()).toBe(false);
  expect(host.forQuote('a', 'tenant', 'company', 'other', 2).unresolved()).toBe(false);
  expect(host.forQuote('a', 'tenant', 'company', 'quote', 3).unresolved()).toBe(false);
  const fresh = quote.sent();
  expect(old).toThrow();
  expect(quote.unresolved()).toBe(true);
  fresh();
  expect(quote.unresolved()).toBe(false);
});

test('verified actor and tenant switches or logout erase the prior attempt irreversibly', () => {
  const host = new DraftAttempts();
  for (const change of [() => host.identify('b'), () => host.select('a', 'other'), () => host.clear()]) {
    host.identify('a');
    host.select('a', 'tenant');
    const quote = host.forQuote('a', 'tenant', 'company', 'quote', 2);
    const old = quote.sent();
    change();
    expect(quote.unresolved()).toBe(false);
    host.identify('a');
    host.select('a', 'tenant');
    expect(quote.unresolved()).toBe(false);
    const fresh = quote.sent();
    expect(old).toThrow();
    expect(quote.unresolved()).toBe(true);
    fresh();
  }
});
