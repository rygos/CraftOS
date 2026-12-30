import { calendarPath, dayInBerlin, shiftDay, type CalendarAccess, type CalendarEntry, type CalendarPage } from './calendar';

export type BoardAccess = CalendarAccess;
export type BoardPage = CalendarPage;
export type Scale = 'day' | 'week' | 'month';
export type Target = { day: string; at: string; employeeId: string | null; branchId: string | null; requiredQualificationId?: string };
export type BoardSlot = { entry: CalendarEntry; title: string; start: string; last: string; at: string;
  person: string; origin: string; destination: string; continuation: boolean };
export const scales: Record<Scale, string> = { day: 'Tag', week: 'Woche', month: 'Monat' };
const clock = new Intl.DateTimeFormat('de-DE', { timeZone: 'Europe/Berlin', hour: '2-digit', minute: '2-digit' });
const short = new Intl.DateTimeFormat('de-DE', { weekday: 'short', day: 'numeric', month: 'short', timeZone: 'UTC' });

export const smallDate = (day: string) => short.format(new Date(day + 'T12:00Z'));
export const inRange = (day: string) => day >= '2000-01-01' && day <= '2199-12-31';
export function span(day: string, scale: Scale) {
  const value = new Date(day + 'T12:00Z');
  const first = day.slice(0, 7) + '-01';
  if (scale === 'week') {
    const monday = shiftDay(day, -(value.getUTCDay() + 6) % 7);
    return { start: monday, days: 7 };
  }
  if (scale === 'month') {
    const last = new Date(Date.UTC(value.getUTCFullYear(), value.getUTCMonth() + 1, 0));
    return { start: first, days: last.getUTCDate() };
  }
  return { start: day, days: 1 };
}

export function neighboring(day: string, scale: Scale, step: -1 | 1) {
  if (scale !== 'month') return shiftDay(day, step * (scale === 'week' ? 7 : 1));
  const { start, days } = span(day, scale);
  const next = span(shiftDay(start, step === 1 ? days : -1), 'month');
  return shiftDay(next.start, Math.min(Number(day.slice(8)), next.days) - 1);
}

export function boardUrl(company: string, day = dayInBerlin(new Date()), scale: Scale = 'week') {
  const { start, days } = span(day, scale);
  const from = start < '2000-01-01' ? '2000-01-01' : start;
  const length = start < from ? Number(shiftDay(start, days - 1).slice(8)) : days;
  return calendarPath(company) + '?from=' + from + '&days=' + length;
}

const validDay = (day: string) => inRange(day) && /^\d{4}-\d{2}-\d{2}$/.test(day) &&
  Number.isFinite(Date.parse(day)) && shiftDay(day, 0) === day;

// Only the loaded period counts. An edited date takes effect with „Anzeigen“.
export function planningWindow(page: BoardPage, day: string, hour?: number) {
  if (!validDay(day) || !validDay(page.from) || !Number.isInteger(page.days) || page.days < 1 || page.days > 31 ||
      day < page.from || day >= shiftDay(page.from, page.days)) return;
  if (hour != null && (page.days !== 1 || !Number.isInteger(hour) || hour < 0 || hour > 23)) return;
  return { day, at: String(hour ?? 9).padStart(2, '0') + ':00', minutes: 60 };
}

export function planningBranch(branch: string, visible: BoardPage['branches'], current: BoardPage['branches']) {
  return branch && branch !== 'all' && visible.filter(b => b.id === branch).length === 1 &&
    current.filter(b => b.id === branch).length === 1 ? branch : '';
}

export function slots(page: BoardPage, branch: string, term: string) {
  const people = new Map(page.people.map(p => [p.id, p]));
  const sites = new Map(page.branches.map(b => [b.id, b.name]));
  const needle = term.trim().toLocaleLowerCase('de');
  const result: BoardSlot[] = [];
  for (const entry of page.entries) {
    if (entry.plan?.status === 'cancelled') continue;
    const person = people.get(entry.employeeId ?? '');
    const site = entry.plan?.branchId;
    if (branch && branch !== site && !(branch === 'all' && !site && entry.plan)) continue;
    const name = person?.name ?? 'Betrieb';
    const title = entry.plan?.title ?? 'Belegt';
    const origin = sites.get(person?.branchId ?? '') ?? (person ? 'Übergreifend' : 'Betrieb');
    const destination = entry.plan ? sites.get(site ?? '') ?? 'Alle Standorte' : 'Belegt';
    if (needle && ![title, name, origin, destination, person?.number ?? '']
        .some(value => value.toLocaleLowerCase('de').includes(needle))) continue;
    result.push({ entry, title, person: name, origin, destination,
      start: dayInBerlin(entry.startUtc), last: dayInBerlin(new Date(Date.parse(entry.endUtc) - 1)),
      at: clock.format(new Date(entry.startUtc)), continuation: false });
  }
  return result;
}

export function daySlots(items: BoardSlot[], day: string) {
  return items.filter(s => s.start <= day && s.last >= day)
    .map(s => s.start === day ? s : { ...s, continuation: true });
}

export function targetFor(slot: BoardSlot, day = slot.start, hour?: number): Target {
  return { day, at: hour == null ? slot.at : String(hour).padStart(2, '0') + ':' + slot.at.slice(3),
    employeeId: slot.entry.employeeId, branchId: slot.entry.plan?.branchId ?? null };
}
