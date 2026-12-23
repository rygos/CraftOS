import { dayInBerlin } from './calendar';
import type { Page } from './catalog';

export const timeKinds = { Work: 'Arbeit', Travel: 'Fahrt', Break: 'Pause' };
export type TimeKind = keyof typeof timeKinds;
export type LocalPoint = { day: string; clock: string; offset?: string };
export type LocalInterval = { kind: TimeKind; start: LocalPoint; end: LocalPoint };
type Interval = { kind: TimeKind; start: string; end: string };
type Draft = { start: string; end: string; intervals: Interval[] };
export type Recording = Draft & { requestId: string };
export type Sheet = Draft & { id: string; totalsTicks: { work: string; travel: string; break: string } };
export type TimePage = Page<Pick<Sheet, 'id' | 'start' | 'end'>> & {
  canRecord: boolean; canViewAllocations?: boolean; canViewCorrections?: boolean; canReviewCorrections?: boolean;
  canEvaluateDay?: boolean; canReviewWarnings?: boolean; canSubmitPeriods?: boolean; canReviewPeriods?: boolean;
};
export const ownTimesPath = (company: string) => '/time-tracking/companies/' + company + '/me/timesheets';

const timeZone = 'Europe/Berlin';
const offsetFormat = new Intl.DateTimeFormat('en-GB', { timeZone, timeZoneName: 'longOffset' });
const dateFormat = new Intl.DateTimeFormat('de-DE', { timeZone, dateStyle: 'medium' });
const clockFormat = new Intl.DateTimeFormat('de-DE', { timeZone, hour: '2-digit', minute: '2-digit', second: '2-digit' });
const offsetAt = (ms: number) => offsetFormat.formatToParts(ms)
  .find(part => part.type === 'timeZoneName')!.value.replace(/^GMT/, '');

// Resolve both sides of a Berlin clock change. Never let the browser's own zone
// choose between two identical wall times or shift a missing hour forward.
export function berlinChoices({ day, clock }: LocalPoint) {
  const match = /^([01]\d|2[0-3]):([0-5]\d)(?::([0-5]\d)(?:[.,](\d{1,7}))?)?$/.exec(clock);
  if (!match || !/^\d{4}-\d{2}-\d{2}$/.test(day) || day.startsWith('0000')) return;
  const base = day + 'T' + match[1] + ':' + match[2] + ':' + (match[3] ?? '00');
  const fraction = match[4] ?? '';
  const nominal = Date.parse(base + 'Z');
  if (!Number.isFinite(nominal) || new Date(nominal).toISOString().slice(0, 19) !== base) return;
  const offsets = new Set([offsetAt(nominal - 86400000), offsetAt(nominal + 86400000)]);
  return [...offsets].flatMap(offset => {
    const ms = Date.parse(base + offset);
    if (!Number.isFinite(ms) || offsetAt(ms) !== offset) return [];
    const value = base + (fraction ? '.' + fraction : '') + offset;
    // Date works on full seconds here. Preserve all seven fractional digits separately.
    return [{ offset, value, ticks: BigInt(ms) * 10000n + BigInt(fraction.padEnd(7, '0')) }];
  });
}

export function resolvePoint(point: LocalPoint) {
  const choices = berlinChoices(point);
  if (!choices) return 'Datum und Uhrzeit im Format HH:MM prüfen.';
  if (!choices.length) return 'Diese Ortszeit gibt es in Berlin nicht.';
  if (choices.length === 1) return choices[0];
  return choices.find(c => c.offset === point.offset) ?? 'Für die doppelte Uhrzeit den UTC-Versatz wählen.';
}

export function timeDraft(rows: LocalInterval[]): Draft | string {
  const entries = [];
  for (const [index, row] of rows.entries()) {
    const start = resolvePoint(row.start);
    const end = resolvePoint(row.end);
    const label = 'Abschnitt ' + (index + 1);
    if (typeof start === 'string') return label + ', Beginn · ' + start;
    if (typeof end === 'string') return label + ', Ende · ' + end;
    if (start.ticks >= end.ticks) return label + ' muss nach dem Beginn enden. Bei Bedarf den Folgetag auswählen.';
    entries.push({ kind: row.kind, start, end });
  }
  if (!entries.length) return 'Mindestens einen Abschnitt angeben.';
  const ordered = entries.toSorted((a, b) => a.start.ticks < b.start.ticks ? -1 : a.start.ticks > b.start.ticks ? 1 : 0);
  if (ordered.some((item, i) => i > 0 && item.start.ticks < ordered[i - 1].end.ticks))
    return 'Die Abschnitte dürfen sich nicht überschneiden.';
  return {
    start: ordered[0].start.value, end: ordered.at(-1)!.end.value,
    intervals: entries.map(item => ({ kind: item.kind, start: item.start.value, end: item.end.value }))
  };
}

export function recording(draft: Draft, previous?: Recording): Recording {
  if (previous && previous.start === draft.start && previous.end === draft.end &&
      previous.intervals.length === draft.intervals.length && draft.intervals.every((row, i) => {
        const other = previous.intervals[i];
        return row.kind === other.kind && row.start === other.start && row.end === other.end;
      })) return previous;
  return { ...draft, requestId: crypto.randomUUID() };
}

export function berlinPoint(utc: string): LocalPoint {
  const fraction = utc.match(/\.(\d+)Z$/)?.[1];
  const ms = Date.parse(utc.replace(/\.\d+Z$/, 'Z'));
  const at = clockFormat.format(ms);
  const clock = fraction ? at + ',' + fraction : at.replace(/:00$/, '');
  return { day: dayInBerlin(new Date(ms)), clock, offset: offsetAt(ms) };
}

export function berlinLabel(utc: string) {
  const { clock, offset } = berlinPoint(utc);
  return dateFormat.format(Date.parse(utc.slice(0, 19) + 'Z')) + ' · ' + clock + ' UTC' + offset;
}

export function durationLabel(ticks: string) {
  const amount = BigInt(ticks);
  const hours = amount / 36000000000n;
  const minutes = amount / 600000000n % 60n;
  const seconds = amount / 10000000n % 60n;
  const fraction = (amount % 10000000n).toString().padStart(7, '0').replace(/0+$/, '');
  const parts = [];
  if (hours) parts.push(hours + ' Std.');
  if (minutes) parts.push(minutes + ' Min.');
  if (seconds || fraction) parts.push(seconds + (fraction ? ',' + fraction : '') + ' Sek.');
  return parts.join(' ') || '0 Min.';
}
