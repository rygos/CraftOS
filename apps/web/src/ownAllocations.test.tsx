import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { OwnAllocationPanel } from './OwnAllocationPanel';
import { allocationInput, workSuggestions } from './ownAllocations';
import { berlinPoint, timeDraft, type Sheet } from './ownTimes';

const first = '2027-10-31T00:30:00Z';
const second = '2027-10-31T01:30:00Z';
const tick = '2027-10-31T01:30:00.0000001Z';
const end = '2027-10-31T02:00:00Z';
const sheet: Sheet = { id: 'sheet', start: first, end, intervals: [
  { kind: 'Work', start: second, end }, { kind: 'Work', start: first, end: second }
], totalsTicks: { work: '54000000000', travel: '0', break: '0' } };

test('work suggestions preserve an exact tick and both sides of the repeated Berlin hour', () => {
  expect(workSuggestions(sheet.intervals, [])).toEqual([{ start: first, end }]);
  expect(workSuggestions(sheet.intervals, [{ start: first, end: second }, { start: tick, end }]))
    .toEqual([{ start: second, end: tick }]);
  expect(workSuggestions(sheet.intervals, [{ start: first, end }])).toEqual([]);
  expect(timeDraft([{ kind: 'Work', start: berlinPoint(first), end: berlinPoint(tick) }])).toMatchObject({
    start: '2027-10-31T02:30:00+02:00', end: '2027-10-31T02:30:00.0000001+01:00'
  });
});

test('a break, travel and gaps separate the proposed work windows', () => {
  const left = { kind: 'Work' as const, start: first, end: second };
  const right = { kind: 'Work' as const, start: tick, end };
  const expected = [{ start: first, end: second }, { start: tick, end }];
  expect(workSuggestions([left, right], [])).toEqual(expected);
  for (const kind of ['Break', 'Travel'] as const)
    expect(workSuggestions([left, { kind, start: second, end: tick }, right], [])).toEqual(expected);
});

test('only an unchanged submit may repeat its own request identifier', () => {
  const draft = { customerId: 'kunde', projectId: 'projekt', projectRevision: 5, taskId: 'montage',
    start: first, end: second, billable: false };
  const original = allocationInput(draft);
  expect(allocationInput({ ...draft }, original)).toEqual(original);
  for (const change of [{ taskId: 'teil' }, { projectId: 'weiter' }, { customerId: 'andere' },
    { projectRevision: 6 }, { billable: true }, { end: tick }, { start: second, end }])
    expect(allocationInput({ ...draft, ...change }, original).requestId).not.toBe(original.requestId);
});

test('a reader sees the separate unreviewed totals and no assignment form', () => {
  const controls = { busy: false, api: async () => { throw Error('Keine automatische Anfrage'); },
    clear: () => {}, run: async () => {} };
  const page = renderToStaticMarkup(<OwnAllocationPanel {...controls} sheet={sheet} back={() => {}}
    company={{ id: 'firma', name: 'Werk' }} first={{ canAllocate: false, workTicks: sheet.totalsTicks.work,
      totalsTicks: { assigned: '0', billable: '0', nonBillable: '0' }, projects: [], orders: [], tasks: [], items: [] }} />);
  expect(page).toContain('1 Std. 30 Min.');
  expect(page).toContain('Nicht abrechenbar');
  expect(page).toContain('Ungeprüft');
  expect(page).not.toContain('Arbeit zuordnen');
});
