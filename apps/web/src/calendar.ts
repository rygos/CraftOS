import type { Tone } from './design';

export type CalendarLabel = { id: string; name: string };
export type CalendarAccess = {
  companies: CalendarLabel[]; company: boolean; editCompany: boolean; personal: boolean;
  editPersonal: boolean; dispatch: boolean; editDispatch: boolean; notify: boolean; testCalendars?: boolean;
};
export type CalendarPerson = CalendarLabel & {
  number: string; branchId: string | null; active: boolean; self: boolean; canEdit: boolean;
};
export type CustomerChannel = { customerId: string; contactId: string; revision: number; enabled: boolean };
export type Appointment = {
  title: string; day: string; at: string; zone: string; minutes: number;
  branchId: string | null; employeeId: string | null; private: boolean;
  status: 'planned' | 'confirmed' | 'cancelled'; channel: CustomerChannel | null;
};
export type Receipt = {
  kind: 'confirmation' | 'change' | 'cancellation'; status: 'delivered' | 'disabled' | 'blocked' | 'failed';
  destination: string | null; message: string | null;
};
export type CalendarEntry = {
  id: string | null; revision: number | null; startUtc: string; endUtc: string; employeeId: string | null;
  plan: Appointment | null; seriesId: string | null; position: number | null; count: number | null;
  everyWeeks: number | null; originalDay: string | null; canEdit: boolean; customerEvent: boolean;
  receipt: Receipt | null;
  qualificationReview?: boolean; availabilityReview?: boolean; qualification?: { required: boolean; currentId: string | null };
};
export type CalendarPage = {
  from: string; days: number; branches: CalendarLabel[]; people: CalendarPerson[]; entries: CalendarEntry[];
  qualificationTypes?: CalendarLabel[];
};
export type Batch = { plan: Appointment; count: number; everyWeeks: number; requestId: string; requiredQualificationId?: string };
export const calendarPath = (company: string) => '/scheduling/companies/' + company + '/appointments';
export const statuses = { planned: 'Geplant', confirmed: 'Bestätigt', cancelled: 'Abgesagt' };
export const tones: Record<Appointment['status'], Tone> = { planned: 'neutral', confirmed: 'success', cancelled: 'warning' };
export const notices = { confirmation: 'Bestätigung', change: 'Änderung', cancellation: 'Absage' };
export const deliveries = { delivered: 'Im Testpostfach', disabled: 'Kanal deaktiviert',
  blocked: 'Empfänger nicht zugelassen', failed: 'Testzustellung fehlgeschlagen' };

const berlinDate = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Berlin', year: 'numeric', month: '2-digit', day: '2-digit' });
const clock = new Intl.DateTimeFormat('de-DE', { timeZone: 'Europe/Berlin', hour: '2-digit', minute: '2-digit' });
const label = new Intl.DateTimeFormat('de-DE', { timeZone: 'UTC', weekday: 'short', day: '2-digit', month: 'short', year: 'numeric' });
export const dayInBerlin = (value: string | Date) => berlinDate.format(new Date(value));
export const dateLabel = (day: string) => label.format(new Date(day + 'T12:00Z'));

export function shiftDay(day: string, delta: number) {
  const value = new Date(day + 'T12:00Z');
  value.setUTCDate(value.getUTCDate() + delta);
  return value.toISOString().slice(0, 10);
}

export function timeLabel(event: Pick<CalendarEntry, 'startUtc' | 'endUtc'>) {
  // Berliner Kalendertage unabhängig von ihrer tatsächlichen Länge (23–25 Stunden) zählen.
  const day = (instant: string) => Date.parse(dayInBerlin(instant) + 'T00:00:00Z') / 86400000;
  const days = day(event.endUtc) - day(event.startUtc);
  const suffix = days === 0 ? '' : days === 1 ? ' (+1 Tag)' : ` (+${days} Tage)`;
  return clock.format(new Date(event.startUtc)) + '–' + clock.format(new Date(event.endUtc)) + suffix;
}

export function byDay(entries: CalendarEntry[], filter: string) {
  const items = filter ? entries.filter(e => (e.employeeId ?? 'company') === filter) : entries;
  const days = new Map<string, CalendarEntry[]>();
  for (const entry of items) {
    const day = dayInBerlin(entry.startUtc);
    const group = days.get(day);
    if (group) group.push(entry);
    else days.set(day, [entry]);
  }
  return [...days];
}

export function defaultCalendar(access: CalendarAccess, page: CalendarPage, filter: string) {
  const people = page.people.filter(p => p.active && p.canEdit);
  return people.find(p => p.id === filter)?.id ?? (access.editCompany ? 'company' : people[0]?.id);
}
