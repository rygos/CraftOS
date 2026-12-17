import { expect, test } from 'vitest';
import { inSixDays, quoteState, series } from './dashboard';
import { choiceName } from './workspace';

const row = { state: 'draft' as const, title: 'Ausbau', id: 'a', revision: 1, issued: '2026-03-04', validUntil: '2026-03-18', currency: 'EUR' };

test('seven days include today and six more days, independent of DST or leap years', () => {
  expect(inSixDays('2026-03-26')).toBe('2026-04-01');
  expect(inSixDays('2024-02-23')).toBe('2024-02-29');
  expect(inSixDays('2026-12-30')).toBe('2027-01-05');
});

test('each issued date belongs to only one comparison period', () => {
  const days = [
    { date: '2026-11-30', count: 100 }, { date: '2026-12-01', count: 1 },
    { date: '2026-12-07', count: 3 }, { date: '2026-12-08', count: 2 },
    { date: '2026-12-14', count: 4 }, { date: '2026-12-15', count: 100 }
  ];
  const week = series(days, '2026-12-14', 'week');
  expect(week.map(day => day.current)).toEqual([2, 0, 0, 0, 0, 0, 4]);
  expect(week.map(day => day.previous)).toEqual([1, 0, 0, 0, 0, 0, 3]);
  const month = series(days, '2026-12-14', 'month');
  expect(month.map(day => day.current)).toEqual([0, 0, 0, 101, 5, 4]);
  expect(series([], '2026-12-14', 'half')).toHaveLength(6);
});

test('calendar-month buckets keep years separate and stop at the reference date', () => {
  const bars = series([
    { date: '2025-03-31', count: 10 }, { date: '2025-04-01', count: 1 },
    { date: '2025-09-30', count: 2 }, { date: '2025-10-01', count: 3 },
    { date: '2026-02-28', count: 4 }, { date: '2026-03-01', count: 5 }, { date: '2026-03-02', count: 10 }
  ], '2026-03-01', 'half');
  expect(bars.map(day => day.current)).toEqual([3, 0, 0, 0, 4, 5]);
  expect(bars.map(day => day.previous)).toEqual([1, 0, 0, 0, 0, 2]);
});

test('expiry is inclusive and never turns a future quote into a current one', () => {
  expect(quoteState(row, '2026-03-03').tone).toBe('neutral');
  expect(quoteState(row, '2026-03-04').text).toBe('Gültig');
  expect(quoteState(row, '2026-03-11').tone).toBe('success');
  expect(quoteState(row, '2026-03-12').text).toBe('Endet bald');
  expect(quoteState(row, '2026-03-18').text).toBe('Bis heute');
  expect(quoteState(row, '2026-03-19').text).toBe('Abgelaufen');
});

test('duplicate tenant names get distinct labels without exposing the full ID by default', () => {
  const item = { id: 'section-00000001', name: 'West' };
  expect(choiceName([item], item)).toBe('West');
  expect(choiceName([item, { ...item, id: 'section-00000002' }], item)).toBe('West · 00000001');
});

test('a final decision overrides the expiry label, including historical dates', () => {
  expect(quoteState({ ...row, state: 'accepted' }, '2026-03-19').text).toBe('Angenommen');
  expect(quoteState({ ...row, state: 'withdrawn' }, '2026-03-17').text).toBe('Zurückgezogen');
  expect(quoteState({ ...row, state: 'released' }, '2026-03-05').text).toBe('Freigegeben');
});

test('a later internal draft is not an expiring customer offer', () => {
  expect(quoteState({ ...row, revision: 3, acceptedRevision: 2 }, row.validUntil))
    .toEqual({ tone: 'neutral', text: 'Interner Entwurf' });
});
