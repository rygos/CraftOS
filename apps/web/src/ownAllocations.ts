import { berlinPoint, ownTimesPath, resolvePoint, type Sheet } from './ownTimes';

type Bounds = { start: string; end: string };
type Totals = { assigned: string; billable: string; nonBillable: string };
export type AllocationGroup = { id: string; label: string; totalsTicks: Totals };
type Activity = { taskId: string; title: string; packageId: string; package: string;
  orderId: string; orderNumber: string; siteId: string; site: string };
export type ActivityChoices = { projectRevision: number; items: Activity[] };
type Allocation = Bounds & { id: string; timesheetId: string; customerId: string; projectId: string;
  projectNumber: string; projectName: string; projectRevision: number; activity: Activity;
  billable: boolean; durationTicks: string };
export type AllocationPage = { canAllocate: boolean; workTicks: string; totalsTicks: Totals;
  projects: AllocationGroup[]; orders: AllocationGroup[]; tasks: AllocationGroup[]; items: Allocation[] };
type Draft = Bounds & { taskId: string; projectId: string; projectRevision: number; customerId: string; billable: boolean };
export type AllocationInput = Draft & { requestId: string };

export function allocationInput(next: Draft, previous?: AllocationInput): AllocationInput {
  if (previous && next.customerId === previous.customerId && next.projectId === previous.projectId &&
    next.projectRevision === previous.projectRevision && next.taskId === previous.taskId &&
    next.start === previous.start && next.end === previous.end && next.billable === previous.billable) return previous;
  return { ...next, requestId: crypto.randomUUID() };
}

// Canonical UTC from the host, padded to 100 ns for lexical comparison (including midnight).
function instant(utc: string) {
  return utc.slice(0, 19) + utc.slice(20, -1).padEnd(7, '0');
}

// Suggestions use only visible rows. The server checks all assignments when saving.
export function workSuggestions(intervals: Sheet['intervals'], assigned: Bounds[]) {
  const work: Bounds[] = [];
  for (const row of intervals.filter(i => i.kind === 'Work').sort((a, b) => instant(a.start).localeCompare(instant(b.start)))) {
    const last = work.at(-1);
    if (last && instant(last.end) === instant(row.start)) last.end = row.end;
    else work.push({ start: row.start, end: row.end });
  }
  const result: Bounds[] = [];
  const entries = assigned.toSorted((a, b) => instant(a.start).localeCompare(instant(b.start)));
  let index = 0;
  for (const row of work) {
    let cursor = row.start;
    while (index < entries.length && instant(entries[index].start) < instant(row.end)) {
      const entry = entries[index++];
      if (instant(cursor) < instant(entry.start)) result.push({ start: cursor, end: entry.start });
      cursor = entry.end;
    }
    if (instant(cursor) < instant(row.end)) result.push({ start: cursor, end: row.end });
  }
  return result;
}

// Await only inside the foreground action that opens an existing sheet.
// Only the suggestion is optional. Access failures belong to the caller's run.
export async function allocationSuggestion(companyId: string, sheet: Sheet, canView: boolean | undefined,
  read: (path: string) => Promise<AllocationPage>): Promise<Bounds | undefined> {
  if (canView !== true || !sheet.id || !/^[1-9]\d*$/.test(sheet.totalsTicks.work)) return;
  try {
    return directRange(sheet, await read(ownTimesPath(companyId) + '/' + sheet.id + '/allocations'));
  } catch (reason) {
    if (reason === 401 || reason === 403 || reason === 404) throw reason;
    return undefined;
  }
}

// Compare UTC at host precision, including a single tick on either side of a clock change.
function ticks(utc: string) {
  const match = /^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)(?:\.(\d{1,7}))?Z$/.exec(utc);
  if (!match) return;
  const ms = Date.parse(match[1] + 'Z');
  if (!Number.isFinite(ms) || new Date(ms).toISOString().slice(0, 19) !== match[1]) return;
  return BigInt(ms) * 10000n + BigInt((match[2] ?? '').padEnd(7, '0'));
}

// Only offer a shortcut for one unambiguous suggestion. Hidden assignments
// cannot be inferred from this read and remain protected by the server.
export function directRange(sheet: Sheet, page: AllocationPage): Bounds | undefined {
  if (page.canAllocate !== true || page.workTicks !== sheet.totalsTicks.work || !sheet.id) return;
  const start = ticks(sheet.start), end = ticks(sheet.end);
  if (start === undefined || end === undefined) return;
  let cursor = start, work = 0n;
  for (const row of sheet.intervals.toSorted((a, b) => instant(a.start).localeCompare(instant(b.start)))) {
    const from = ticks(row.start), to = ticks(row.end);
    if (from === undefined || to === undefined || from < cursor || to <= from || to > end) return;
    if (row.kind === 'Work') work += to - from;
    else if (row.kind !== 'Break' && row.kind !== 'Travel') return;
    cursor = to;
  }
  if (!work || String(work) !== page.workTicks) return;
  const windows = workSuggestions(sheet.intervals, []);
  // AllocationPage supplies the visible entries ordered by start.
  let index = 0, assigned = 0n;
  cursor = start;
  for (const item of page.items) {
    const from = ticks(item.start), to = ticks(item.end);
    if (item.timesheetId !== sheet.id || from === undefined || to === undefined || from < cursor ||
      to <= from || String(to - from) !== item.durationTicks) return;
    while (index < windows.length && instant(windows[index].end) <= instant(item.start)) index++;
    const window = windows[index];
    if (!window || instant(item.start) < instant(window.start) || instant(item.end) > instant(window.end)) return;
    assigned += to - from;
    cursor = to;
  }
  if (String(assigned) !== page.totalsTicks.assigned) return;
  const ranges = workSuggestions(sheet.intervals, page.items);
  if (ranges.length !== 1) return;
  const [range] = ranges;
  for (const utc of [range.start, range.end]) {
    const point = resolvePoint(berlinPoint(utc));
    if (typeof point === 'string' || point.ticks !== ticks(utc)) return;
  }
  return range;
}

export function unchangedSheet(sheet: Sheet, current: Sheet) {
  return current.id === sheet.id && current.start === sheet.start && current.end === sheet.end &&
    current.totalsTicks.work === sheet.totalsTicks.work && current.intervals.length === sheet.intervals.length &&
    current.intervals.every((row, i) => {
      const shown = sheet.intervals[i];
      return row.kind === shown.kind && row.start === shown.start && row.end === shown.end;
    });
}
