import { expect, test } from 'vitest';
import { boardUrl, daySlots, neighboring, slots, span, targetFor, type BoardPage } from './board';

const page: BoardPage = {
  from: '2032-02-01', days: 29, branches: [{ id: 'hh', name: 'Hamburg' }, { id: 'ki', name: 'Kiel' }],
  people: [{ id: '12', name: 'Mira Thiel', number: 'NH-012', active: true, branchId: 'hh', self: false, canEdit: true }],
  entries: [{
    id: 'a', employeeId: '12', revision: 1, seriesId: 'b', count: 1, everyWeeks: 1, originalDay: '2032-02-29',
    position: 1, customerEvent: false, receipt: null, canEdit: true,
    startUtc: '2032-02-29T22:30:00Z', endUtc: '2032-02-29T23:30:00Z',
    plan: { title: 'Rufdienst', day: '2032-02-29', at: '23:30', zone: 'Europe/Berlin',
      branchId: 'ki', employeeId: '12', private: false, status: 'confirmed', minutes: 60, channel: null }
  }]
};

test('shows local week, current month length and a safe jump to short months', () => {
  expect(span('2032-02-29', 'week')).toEqual({start:'2032-02-23', days:7});
  expect(span('2032-02-29', 'month')).toEqual({start:'2032-02-01', days:29});
  expect(neighboring('2032-03-31', 'month', -1)).toBe('2032-02-29');
  expect(neighboring('2032-02-29', 'week', 1)).toBe('2032-03-07');
  expect(boardUrl('c', '2000-01-01')).toBe('/scheduling/companies/c/appointments?from=2000-01-01&days=2');
});

test('filters by destination, distinguishes home branch and keeps minutes on an hour drop', () => {
  expect(slots(page, 'hh', '')).toEqual([]);
  const [booked] = slots(page, 'ki', 'thiel');
  expect(booked.origin).toBe('Hamburg');
  expect(booked.destination).toBe('Kiel');
  expect(targetFor(booked, '2032-03-01', 8)).toEqual({ day:'2032-03-01', at:'08:30', branchId:'ki', employeeId:'12' });
  expect(daySlots([booked], '2032-03-01')[0].continuation).toBe(true);
  expect(daySlots([booked], '2032-03-02')).toEqual([]);
});

test('the exclusive midnight boundary is not another booking day', () => {
  const ending = { ...page.entries[0], endUtc: '2032-02-29T23:00:00Z' };
  const events = slots({ ...page, entries: [ending] }, '', '');
  expect(daySlots(events, '2032-03-01')).toHaveLength(0);
});

test('a protected slot reveals neither the original title nor its destination in the filters', () => {
  const masked = { ...page, entries: [{...page.entries[0], id: null, plan: null, canEdit: false}] };
  expect(slots(masked, '', 'Rufdienst')).toEqual([]);
  expect(slots(masked, 'ki', '')).toEqual([]);
  expect(slots(masked, '', '')[0].title).toBe('Belegt');
});
