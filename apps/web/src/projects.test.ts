import { expect, test } from 'vitest';
import { actorLabel, amount, missing, timeline, type Measure, type ProjectFile, type WorkPackage } from './projects';

const lead = { userId: '01234567-abcd-0000-0000-123456789abc', name: 'S. Peters' };
const work: WorkPackage = { id: 'W', title: 'Rohbau', orderId: 'order', siteId: 'hof', trade: 'Maurer',
  responsible: lead, start: '2027-03-26', end: '2027-03-29', done: true };
const metric: Measure = { metric: 'cost', material: null, unit: 'EUR', planned: '1200.00',
  actual: null, difference: null, pending: 1, sources: ['source'] };
const file: ProjectFile = {
  project: { id: 'P', companyId: 'C', customerId: 'H', name: 'Hof', number: '1' },
  revision: 5, siteId: null, partial: false, closed: false, closure: null, leader: lead, sites: [],
  packages: [work], services: [], values: [], orders: [{ id: 'order', number: '1', title: 'Auftrag', responsible: lead }],
  analysis: { totals: [metric], packages: [] },
  rights: { edit: true, orders: true, time: true, costs: true, properties: true, approve: true, close: true, values: true, services: true }
};

test('schedules overlapping work across the daylight saving change with inclusive dates', () => {
  const view = timeline([work, { ...work, id: 'B', start: '2027-03-28', end: '2027-03-28' }]);
  expect(view?.bars.map(bar => [bar.left, bar.width])).toEqual([[0, 100], [50, 25]]);
  expect(timeline([])).toBeNull();
  expect(timeline([{ ...work, start: work.end }])?.bars[0].width).toBe(100);
});

test('formats exact values without coercing missing or large amounts to floating point', () => {
  expect(amount(metric, null)).toBe('Offen');
  expect(amount(metric, '0.00')).toBe('0,00 EUR');
  expect(amount(metric, '-12345678901234567.02')).toBe('-12.345.678.901.234.567,02 EUR');
  expect(amount({ ...metric, metric: 'time', unit: 'H' }, '12.125')).toBe('12,125 Std.');
  expect(amount({ ...metric, metric: 'material', unit: 'KG' }, '1.0001')).toBe('1,0001 KG');
});

test('distinguishes a missing source from an unapproved reading and an explicit zero', () => {
  expect(missing(file)).toEqual(['Ist-Werte durch eine zweite Person freigeben lassen']);
  const check = (actual: string | null) => missing({ ...file,
    analysis: { totals: [{ ...metric, pending: 0, actual }], packages: [] } });
  expect(check(null)).toEqual(['Soll und Ist je Arbeitspaket, Material und Einheit vervollständigen']);
  expect(check('0.00')).toEqual([]);
  expect(missing({ ...file, leader: null, packages: [] })).toContain('Projektleitung bestimmen');
});

test('adds a distinguishing reference only when two assignees have the same display name', () => {
  expect(actorLabel([lead], lead)).toBe('S. Peters');
  expect(actorLabel([lead, { ...lead, userId: 'second' }], lead)).toBe('S. Peters · 56789abc');
});
