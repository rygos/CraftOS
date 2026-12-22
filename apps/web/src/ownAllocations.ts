import type { Sheet } from './ownTimes';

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
