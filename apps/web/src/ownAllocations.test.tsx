import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { AllocationEditor } from './AllocationEditor';
import { OwnAllocationPanel } from './OwnAllocationPanel';
import { allocationInput, allocationSuggestion, directRange, unchangedSheet, workSuggestions,
  type AllocationPage } from './ownAllocations';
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

const available: AllocationPage = {
  canAllocate: true, workTicks: sheet.totalsTicks.work, items: [], projects: [], orders: [], tasks: [],
  totalsTicks: { assigned: '0', billable: '0', nonBillable: '0' }
};
function allocated(...rows: [string, string, string][]): AllocationPage {
  const assigned = String(rows.reduce((sum, row) => sum + BigInt(row[2]), 0n));
  return { ...available, totalsTicks: { assigned, billable: '0', nonBillable: assigned },
    items: rows.map(([start, end, durationTicks], i) => ({
      id: String(i), timesheetId: sheet.id, start, end, durationTicks, billable: false, projectRevision: 1,
      projectId: 'p', customerId: 'c', projectNumber: '1', projectName: 'Test',
      activity: { taskId: 't', title: 'Test', packageId: 'a', package: 'A', orderId: 'o', orderNumber: '2',
        siteId: 's', site: 'Ort' }
    })) };
}

test('suggestions read only the selected company and sheet with visible work', async () => {
  const paths: string[] = [];
  const read = async (path: string) => { paths.push(path); return available; };
  for (const access of [false, undefined])
    expect(await allocationSuggestion('a', sheet, access, read)).toBeUndefined();
  expect(await allocationSuggestion('a', { ...sheet, totalsTicks: { ...sheet.totalsTicks, work: '0' } },
    true, read)).toBeUndefined();
  expect(paths).toEqual([]);
  expect(await allocationSuggestion('a', sheet, true, read)).toEqual({ start: first, end });
  const changed = { ...sheet, id: 'other' };
  const earlier = allocated([first, second, '36000000000']);
  expect(await allocationSuggestion('b', changed, true, async path => {
    paths.push(path);
    return earlier;
  })).toBeUndefined();
  expect(paths).toEqual(['/time-tracking/companies/a/me/timesheets/sheet/allocations',
    '/time-tracking/companies/b/me/timesheets/other/allocations']);
});

test('a late denial reaches the foreground caller even after the read has started', async () => {
  for (const status of [401, 403, 404]) {
    const response = Promise.withResolvers<AllocationPage>();
    const pending = allocationSuggestion('a', sheet, true, () => response.promise);
    await Promise.resolve();
    response.reject(status);
    await expect(pending).rejects.toBe(status);
  }
});

test('an interrupted suggestion leaves no range and does not fail the detail read', async () => {
  for (const failure of [503, new TypeError('offline')])
    expect(await allocationSuggestion('a', sheet, true, async () => { throw failure; })).toBeUndefined();
});

test('direct assignment preserves the only visible window down to a single autumn tick', () => {
  expect(directRange(sheet, available)).toEqual({ start: first, end });
  const page = allocated([first, second, '36000000000'], [tick, end, '17999999999']);
  expect(directRange(sheet, page)).toEqual({ start: second, end: tick });
  expect(berlinPoint(second).offset).toBe('+01:00');
  expect(berlinPoint(tick).clock).toBe('02:30:00,0000001');
});

test('a direct proposal crosses Berlin midnight without rounding or normalizing malformed dates', () => {
  const start = '2028-02-29T22:59:59.9999999Z';
  const end = '2028-02-29T23:00:00Z';
  const midnight: Sheet = { ...sheet, start, end, intervals: [{ kind: 'Work', start, end }],
    totalsTicks: { ...sheet.totalsTicks, work: '1' } };
  const page = { ...available, workTicks: '1' };
  expect(directRange(midnight, page)).toEqual({ start, end });
  expect(berlinPoint(end).day).toBe('2028-03-01');
  for (const invalid of ['2028-02-30T23:00:00Z', '2028-02-29T23:00:00.00000001Z'])
    expect(directRange({ ...midnight, end: invalid }, page)).toBeUndefined();
});

test('direct assignment requires current write permission and one remaining window', () => {
  expect(directRange(sheet, { ...available, canAllocate: false })).toBeUndefined();
  expect(directRange(sheet, { ...available, workTicks: '1' })).toBeUndefined();
  expect(directRange(sheet, allocated([first, end, '54000000000']))).toBeUndefined();
  expect(directRange(sheet, allocated([second, tick, '1']))).toBeUndefined();
  const pause = { ...sheet, intervals: [{ kind: 'Break' as const, start: first, end }],
    totalsTicks: { work: '0', travel: '0', break: '54000000000' } };
  expect(directRange(pause, { ...available, workTicks: '0' })).toBeUndefined();
});

test('a foreign assignment, overlapping rows, a gap or inconsistent duration cannot seed the editor', () => {
  const page = allocated([first, second, '36000000000']);
  expect(directRange({ ...sheet, id: 'other' }, page)).toBeUndefined();
  expect(directRange(sheet, allocated([first, tick, '36000000001'], [second, end, '18000000000']))).toBeUndefined();
  expect(directRange(sheet, allocated([first, second, '35999999999']))).toBeUndefined();
  expect(directRange(sheet, allocated([second, second, '0']))).toBeUndefined();
  const split = { ...sheet, intervals: [{ kind: 'Work' as const, start: first, end: second },
    { kind: 'Work' as const, start: tick, end }], totalsTicks: { ...sheet.totalsTicks, work: '53999999999' } };
  expect(directRange(split, { ...available, workTicks: '53999999999' })).toBeUndefined();
  expect(directRange(split, { ...allocated([first, tick, '36000000001']), workTicks: '53999999999' })).toBeUndefined();
});

test('recheck compares the selected sheet and every boundary even if total work stays equal', () => {
  expect(unchangedSheet(sheet, structuredClone(sheet))).toBe(true);
  expect(unchangedSheet(sheet, { ...sheet, id: 'other' })).toBe(false);
  expect(unchangedSheet(sheet, { ...sheet, intervals: [
    { ...sheet.intervals[0], start: tick }, { ...sheet.intervals[1], end: tick }
  ] })).toBe(false);
});

test('the existing editor keeps only the open project in scope and requires deliberate choices', () => {
  const company = { id: 'a', name: 'Firma' };
  const row = { id: 'open', companyId: 'a', name: 'Montage', number: '1', customerId: 'c', customer: 'Test',
    archived: false, completed: false, createdAt: first, fromQuote: false, canInspect: false, canReadContract: false };
  const projects = { companies: [company], projects: true, orders: true, listingOrders: false, next: null,
    edit: false, editOrders: false, manageNumbers: false, share: false, items: [row,
      { ...row, id: 'closed', completed: true }, { ...row, id: 'archived', archived: true },
      { ...row, id: 'foreign', companyId: 'b' }] };
  const html = renderToStaticMarkup(<AllocationEditor projects={projects} company={company}
    path="/test" ranges={[directRange(sheet, available)!]} busy={false} clear={() => {}} run={async () => {}}
    api={async () => { throw Error('Unexpected request'); }} back={() => {}} saved={() => {}} />);
  expect(html).toContain('value="open"');
  expect(html).not.toMatch(/value="(closed|archived|foreign)"/);
  expect(html).toContain('selected="">Projekt wählen');
  expect(html).toContain('selected="">Bitte festlegen');
  expect(html).toMatch(/<button [^>]*disabled[^>]*>Zuordnung speichern/);
});
