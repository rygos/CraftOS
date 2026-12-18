import { expect, test } from 'vitest';
import { countStatus, difference, moreCounts, previousCounts, type CountFile, type CountRow } from './counts';

const row: CountRow = {
  id: 'one', accountId: 'account', placeId: 'bin', unit: 'M', closed: false, serial: null, batch: 'B',
  article: { number: 'K-10', name: 'Kabel', productId: 'p', variantId: 'v', variant: 'STD' },
  latest: { revision: 3, sequence: 6, expected: '9', counted: '8.5', difference: '-0.5', posting: null,
    action: 'recount', recordedAt: '2026-12-17T09:00:00Z', actor: 'counter', reason: 'Abgleich' }
};

test('distinguishes a shortage and surplus without rounding or changing a count', () => {
  expect(difference('-0.000001')).toBe('-0,000001');
  expect(difference('0')).toBe('0');
  expect(difference('999999999.999999')).toBe('+999999999,999999');
  expect(countStatus(row)).toBe('Offen');
  expect(countStatus({ ...row, closed: true, latest: { ...row.latest, action: 'reject' } })).toBe('Verworfen');
});

test('appends new count pages and retains the latest server permissions', () => {
  const page = { items: [row], next: 'a', record: true, approve: true };
  const last = moreCounts(page, { ...page, record: false, items: [row, { ...row, id: 'two' }], next: null });
  expect(last.items.map(item => item.id)).toEqual(['one', 'two']);
  expect(last.record).toBe(false);
  expect(last.next).toBeNull();
});

test('does not combine history after a new count or a delivery', () => {
  const file: CountFile = { row, currentSequence: 6, stale: false, canReview: true, canRecount: false,
    participated: false, history: [row.latest], earlier: 3 };
  const older = { ...file, history: [{ ...row.latest, revision: 2 }], earlier: 2 };
  expect(previousCounts(file, older).history.map(step => step.revision)).toEqual([3, 2]);
  expect(() => previousCounts(file, { ...older, currentSequence: 7, stale: true })).toThrow();
  expect(() => previousCounts(file, { ...older, row: { ...row, latest: { ...row.latest, revision: 4 } } })).toThrow();
});
