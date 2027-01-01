import { dayInBerlin } from './calendar';
import type { TimeKind } from './ownTimes';

export type PeriodReport = {
  totalsTicks: { work: string; travel: string; break: string; gaps: string };
  intervals: { kind: TimeKind | 'Gap'; start: string; end: string }[];
};
export type SubmittedPeriod = {
  id: string; month: string; version: number; previousId: string | null;
  submittedAt: string; report: PeriodReport; stale: boolean;
};
export type PeriodEntry = {
  submission: SubmittedPeriod;
  decision: { approved: boolean; decidedAt: string } | null;
  withdrawnAt: string | null; canWithdraw: boolean;
};
export const blockReasons = {
  Empty: 'Für diesen Monat liegen keine Aufzeichnungen vor.',
  Pending: 'Für diesen Monat ist bereits ein Antrag offen.',
  Stamp: 'Eine Stempelung ist noch ungeklärt. Das Laden bestätigt die Stempelung nicht. ' +
    'Eine Monatsfreigabe ist erst nach der Klärung möglich. ' +
    'Wählen Sie dann erneut „Monatsstand laden“ und prüfen Sie die Zeiten.',
  Correction: 'Eine offene Zeitkorrektur betrifft diesen Monat. Warten Sie auf die Entscheidung oder nehmen Sie mit dem Antragsrecht Ihren eigenen offenen Antrag unter „Zeitkorrekturen“ zurück.',
  Unchanged: 'Dieser Stand ist bereits genehmigt.'
};
export type OwnPeriod = {
  month: string; current: PeriodReport; blocked: keyof typeof blockReasons | null;
  preview: string | null; items: PeriodEntry[];
};
export type PeriodQueue = { items: SubmittedPeriod[]; next: string | null; canDecide: boolean };
export const periodPath = (company: string, month?: string) =>
  '/time-tracking/companies/' + company + (month ? '/me/periods/' + month : '/periods');

export const withdrawalPath = (company: string, id: string) =>
  '/time-tracking/companies/' + company + '/me/periods/' + id + '/withdraw';

export function lastClosedMonth(now: Date) {
  const day = dayInBerlin(now);
  const start = new Date(day.slice(0, 7) + '-01T00:00:00Z');
  start.setUTCMonth(start.getUTCMonth() - 1);
  return start.toISOString().slice(0, 7);
}
