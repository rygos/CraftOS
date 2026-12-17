import type { Tone } from './design';
import type { CustomerKind } from './customers';
import type { QuoteRow } from './quotes';

export type QuoteOverview = {
  total: number; active: number; expiring: number;
  days: { date: string; count: number }[]; recent: QuoteRow[];
};
export type CustomerCount = { kind: CustomerKind; count: number };
export type Upcoming = {
  total: number; items: { id: string; customerId: string; customer: string; title: string; due: string }[];
};
export const periods = { week: '7 Tage', month: '30 Tage', half: '6 Monate' } as const;
export type Period = keyof typeof periods;
export type Bar = {
  label: string; period: string; previousPeriod: string; current: number; previous: number;
};
export const count = (value: number) => value.toLocaleString('de-DE');

function shift(value: string, days: number, months = 0) {
  const d = new Date(value + 'T00:00:00Z');
  if (months) d.setUTCMonth(d.getUTCMonth() + months);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

export const inSixDays = (value: string) => shift(value, 6);
export const formatDay = (value: string, options: Intl.DateTimeFormatOptions) =>
  new Date(value + 'T00:00:00Z').toLocaleDateString('de-DE', { timeZone: 'UTC', ...options });
const day = (value: string) => formatDay(value, { day: '2-digit', month: '2-digit' });
const month = (value: string) => formatDay(value, { month: 'short' }).replace('.', '');
const full = (value: string) => formatDay(value, { day: 'numeric', month: 'long', year: 'numeric' });

export function series(days: QuoteOverview['days'], through: string, period: Period): Bar[] {
  const half = period === 'half';
  const cells = period === 'week' ? 7 : 6;
  const span = period === 'month' ? 5 : 1;
  const first = through.slice(0, 7) + '-01';
  function bucket(offset: number) {
    const start = half ? shift(first, 0, offset) : shift(through, offset * span - span + 1);
    const end = half ? offset === 0 ? through : shift(start, -1, 1) : shift(start, span - 1);
    const value = days.reduce((sum, row) => row.date >= start && row.date <= end ? sum + row.count : sum, 0);
    const label = half ? month(start) : period === 'week'
      ? formatDay(start, { weekday: 'short' }).replace('.', '') : day(start);
    const name = start === end ? full(start) : day(start) + ' – ' + full(end);
    return { value, label, name };
  }
  return Array.from({ length: cells }, (_, index) => {
    const current = bucket(index - cells + 1);
    const previous = bucket(index - 2 * cells + 1);
    return { label: current.label, period: current.name, previousPeriod: previous.name,
      current: current.value, previous: previous.value };
  });
}

export function quoteState(row: QuoteRow, through: string): { tone: Tone; text: string } {
  if (row.acceptedRevision) return { tone: 'neutral', text: 'Interner Entwurf' };
  if (row.state === 'accepted') return { tone: 'success', text: 'Angenommen' };
  if (row.state === 'withdrawn') return { tone: 'neutral', text: 'Zurückgezogen' };
  if (row.issued > through) return { tone: 'neutral', text: 'Ab ' + day(row.issued) };
  if (row.validUntil < through) return { tone: 'neutral', text: 'Abgelaufen' };
  if (row.validUntil <= inSixDays(through)) return { tone: 'warning', text: row.validUntil === through ? 'Bis heute' : 'Endet bald' };
  return { tone: 'success', text: row.state === 'released' ? 'Freigegeben' : 'Gültig' };
}

export const quoteAvailability = (companyId: string) => '/sales/quotes/availability?companyId=' + companyId;
export const quoteActivationHint = 'Für Angebote muss die Unternehmenskonfiguration M36 in dieser Gesellschaft aktiv sein.';
