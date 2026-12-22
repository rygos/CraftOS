import { expect, test } from 'vitest';
import { forbiddenLinks, layout, spanText, variance, type Deadline, type Scheduled } from './schedule';
import { actorLabel, amount, missing, orderTimes, timeline, type Measure, type ProjectFile, type Value, type WorkPackage } from './projects';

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
  schedule: { phases: [], items: [], delays: [], deadlines: [] },
  rights: { deadlines: true, reviewDeadlines: true, edit: true, orders: true, time: true, costs: true, properties: true, approve: true, close: true, values: true, services: true }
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

const activity: Scheduled = {
  task: { id: 'vorher', title: 'Ausbau', packageId: work.id, kind: 'task', earliest: work.start, days: 3,
    responsible: lead, phaseId: 'bau', predecessors: [], steps: [], done: false },
  start: work.start, end: '2027-03-28', delayDays: 0, contractDate: null, varianceDays: null
};
const handover: Scheduled = {
  task: { ...activity.task, id: 'danach', title: 'Übergabe', phaseId: 'ende', kind: 'milestone',
    days: 1, predecessors: ['vorher'] },
  start: work.end, end: work.end, delayDays: 0, contractDate: '2027-03-30', varianceDays: -1
};
const plan = { ...file.schedule, phases: [{ id: 'ende', title: 'Abnahme' }, { id: 'bau', title: 'Bau' }],
  items: [activity, handover] };

test('aligns arrows with their phase rows and the centre of each milestone across summer time', () => {
  const view = layout(plan)!;
  expect(view.duration).toBe(5);
  expect(view.labels).toEqual(['26.03.2027', '27.03.2027', '28.03.2027', '29.03.2027', '30.03.2027']);
  expect(view.lines[0].due).toBeCloseTo(.9);
  expect(view.links).toHaveLength(1);
  expect(view.links[0]).toMatchObject({ from: 1, to: 0 });
  expect(view.links[0].left).toBeCloseTo(.7);
  expect(view.links[0].right).toBeCloseTo(.6);
  expect(layout(file.schedule)).toBeNull();
  const day = layout({ ...plan, items: [{ ...handover, contractDate: null, varianceDays: null }] })!;
  expect(day.links).toEqual([]);
  expect(day.labels).toEqual(['29.03.2027']);
  expect(day.lines[0]).toMatchObject({ left: 0, right: 1, due: null });
});

test('excludes the selected task and every indirect successor when choosing predecessors', () => {
  const next = { ...activity, task: { ...activity.task, id: 'doku', predecessors: ['danach'] } };
  const rows = [...plan.items, next];
  expect([...forbiddenLinks(rows, 'vorher')]).toEqual(['vorher', 'danach', 'doku']);
  expect([...forbiddenLinks(rows, 'danach')]).toEqual(['danach', 'doku']);
});

test('describes contractual variance separately from a missing date and blocks an unfinished plan', () => {
  expect([null, -1, 0, 2].map(variance)).toEqual(['Ohne Vertragsfrist', '1 Tag früher', 'Im Termin', '2 Tage später']);
  expect(spanText(activity)).toBe('26.03.2027 – 28.03.2027');
  expect(spanText(handover)).toBe('29.03.2027');
  const pending: Deadline = { id: 'antrag', milestoneId: 'danach', actorId: lead.userId, date: work.end,
    reference: 'Pos. 4', reason: 'Frühere Abnahme', requestedAt: '2027-03-26T14:00:00Z',
    reviewedAt: null, reviewerId: null, note: null, status: 'pending' };
  const blockers = missing({ ...file, schedule: { ...plan, deadlines: [pending] } });
  expect(blockers).toContain('Offene Vorgänge im Terminplan abschließen');
  expect(blockers).toContain('Offene Friständerungen prüfen');
});

test('links only visible time measures and their own sources by order and package IDs', () => {
  const packages = [work, { ...work, id: 'B', orderId: 'other', siteId: 'office' }, { ...work, id: 'C' }];
  const time: Measure = { metric: 'time', unit: 'H', material: null, planned: '2', actual: '0',
    difference: '-2', pending: 0, sources: ['S1'] };
  const source: Value = { id: 'S1', packageId: 'W', source: 'Beleg', metric: 'time', stage: 'actual',
    amount: '0', unit: 'H', material: null, approvedBy: 'B', recordedBy: 'A', approvedAt: '2027-03-28',
    recordedAt: '2027-03-27', correction: null, calculationId: null, serviceId: null };
  const record: ProjectFile = { ...file, packages,
    orders: [...file.orders, { ...file.orders[0], id: 'other', number: '2' }],
    values: [source, { ...source, id: 'S2', packageId: 'B', source: 'Büro' },
      { ...source, id: 'S3', metric: 'cost', source: 'Rechnung' }],
    analysis: { totals: [], packages: [
      { packageId: 'B', measures: [{ ...time, sources: ['S2'] }] },
      { packageId: 'C', measures: [{ ...time, planned: null, actual: null, difference: null, sources: [] }] },
      { packageId: 'W', measures: [metric, { ...time, sources: ['S1', 'S2', 'S3'] }] }
    ] }
  };
  const [first, second] = orderTimes(record);
  expect(first.rows.map(r => r.work.id)).toEqual(['W', 'C']);
  expect(first.rows[0].sources).toEqual([source]);
  expect(first.rows.map(r => amount(r.time, r.time.actual))).toEqual(['0 Std.', 'Offen']);
  expect(second.rows.map(r => r.work.id)).toEqual(['B']);
  expect(second.rows[0].sources.map(v => v.source)).toEqual(['Büro']);
  expect(orderTimes({ ...record, partial: true, packages: [work] }).map(g => g.order.id)).toEqual(['order']);
  expect(orderTimes({ ...record, rights: { ...file.rights, time: false } })).toEqual([]);
  expect(orderTimes({ ...record, rights: { ...file.rights, orders: false } })).toEqual([]);
});
