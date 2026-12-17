import type { Person } from './projects';
import { date } from './sales';

export const taskTypes = { task: 'Aufgabe', checklist: 'Checkliste', milestone: 'Meilenstein' };
export type TaskType = keyof typeof taskTypes;
export type Phase = { id: string; title: string };
export type Step = { title: string; done: boolean };
export type Task = {
  id: string; phaseId: string; packageId: string; kind: TaskType; title: string; responsible: Person;
  earliest: string; days: number; predecessors: string[]; steps: Step[]; done: boolean;
};
export type Scheduled = {
  task: Task; start: string; end: string; delayDays: number; contractDate: string | null; varianceDays: number | null;
};
export type Delay = {
  taskId: string; on: string; days: number; cause: string; before: string; after: string; actorId: string; recordedAt: string;
};
export type Deadline = {
  id: string; milestoneId: string; date: string; reference: string; reason: string; actorId: string;
  requestedAt: string; status: 'pending' | 'approved' | 'rejected'; reviewerId: string | null;
  reviewedAt: string | null; note: string | null;
};
export type Schedule = { phases: Phase[]; items: Scheduled[]; delays: Delay[]; deadlines: Deadline[] };
export const spanText = (row: Scheduled) => row.start === row.end ? date(row.start) : date(row.start) + ' – ' + date(row.end);
export function variance(days: number | null) {
  if (days === null) return 'Ohne Vertragsfrist';
  if (!days) return 'Im Termin';
  return Math.abs(days) + (Math.abs(days) === 1 ? ' Tag ' : ' Tage ') + (days > 0 ? 'später' : 'früher');
}

export function forbiddenLinks(items: Scheduled[], id: string) {
  const followers = new Map<string, string[]>();
  for (const { task } of items) {
    for (const before of task.predecessors) {
      if (!followers.has(before)) followers.set(before, []);
      followers.get(before)!.push(task.id);
    }
  }
  const rejected = new Set([id]);
  for (const current of rejected) {
    for (const next of followers.get(current) ?? []) rejected.add(next);
  }
  return rejected;
}

const day = (input: string) => Date.parse(input + 'T00:00:00Z') / 86400000;
export function layout(schedule: Schedule) {
  const items = schedule.items;
  if (!items.length) return null;
  let start = day(items[0].start);
  let end = day(items[0].end);
  for (const row of items) {
    start = Math.min(start, day(row.start), day(row.contractDate ?? row.start));
    end = Math.max(end, day(row.end), day(row.contractDate ?? row.end));
  }
  const duration = end - start + 1;
  const offset = (value: string) => (day(value) - start) / duration;
  const groups = new Map(schedule.phases.map(p => [p.id, [] as Scheduled[]]));
  for (const row of items) groups.get(row.task.phaseId)?.push(row);
  const lines = schedule.phases.flatMap(phase => (groups.get(phase.id) ?? []).map(row => ({
    row, phase, left: offset(row.start), right: offset(row.end) + 1 / duration,
    due: row.contractDate ? offset(row.contractDate) + .5 / duration : null
  })));
  const locations = new Map(lines.map((line, index) => [line.row.task.id, { line, index }]));
  const links = lines.flatMap(({ row, left, right }, index) => row.task.predecessors.flatMap(id => {
    const source = locations.get(id);
    if (!source) return [];
    const line = source.line;
    return [{ key: id + '-' + row.task.id, from: source.index, to: index,
      right: line.row.task.kind === 'milestone' ? (line.left + line.right) / 2 : line.right,
      left: row.task.kind === 'milestone' ? (left + right) / 2 : left }];
  }));
  const count = Math.min(duration, 5);
  const labels = Array.from({ length: count }, (_, index) => {
    const delta = count === 1 ? 0 : Math.round((duration - 1) * index / (count - 1));
    return date(new Date((start + delta) * 86400000).toISOString().slice(0, 10));
  });
  return { lines, labels, links, duration };
}
