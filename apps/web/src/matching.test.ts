import { expect, test } from 'vitest';
import { comparisonState, priceDifference, type Comparison, type MatchLine } from './matching';

const item: MatchLine = {
  bill: { id: '1', name: 'Kabel', quantity: '3', unit: 'MTR', basis: '1', price: '1.50', net: '4.50' },
  problem: null, position: 1, article: 'Kabel', unit: 'M', ordered: '3', available: '3', invoiced: '0',
  expectedNet: '4.50', deliveries: [], account: null,
};
const match: Comparison = { incomingId: 'R', digest: 'D', invoice: 'RE-1', seller: 'Kabelbau', orderNumber: 'B-1',
  net: '4.50', orderId: 'B', revision: 1, problem: null, lines: [item], matchedAt: null, receiptKey: 'key', canConfirm: true };

test('keeps discrepancies ahead of posting and distinguishes a missing project entry from an open approval', () => {
  expect(comparisonState(match)).toBe('ready');
  expect(comparisonState({ ...match, problem: 'order', lines: [] })).toBe('blocked');
  expect(comparisonState({ ...match, lines: [item, { ...item, problem: 'receipt' }] })).toBe('blocked');
  const stored = { ...match, matchedAt: '2027-01-02T10:00:00Z' };
  const account = { project: { number: 'P', name: 'Verkabelung' }, target: null, options: null,
    recorded: false, approved: false };
  expect(comparisonState(stored)).toBe('complete');
  expect(comparisonState({ ...stored, lines: [{ ...item, account }] })).toBe('pending');
  expect(comparisonState({ ...stored, lines: [{ ...item, account: { ...account, recorded: true } }] })).toBe('complete');
});

test('states the difference in cents even for a large invoice', () => {
  expect(priceDifference('111.00', '111.00')).toBe('Preis prüfen');
  expect(priceDifference('111.00', '117.00')).toBe('+6,00 EUR');
  expect(priceDifference('12.10', '12.09')).toBe('−0,01 EUR');
  expect(priceDifference('999999999999.99', '99999999999999999.00')).toBe('+99998999999999999,01 EUR');
});
