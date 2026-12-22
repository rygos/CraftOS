import { berlinPoint, resolvePoint, type LocalPoint, type Sheet } from './ownTimes';

export type Proposal = {
  id: string; baseVersion: number; start: string; previousEnd: string; proposedEnd: string;
  reason: string; requestedAt: string;
};
type Entry = {
  request: Proposal; decision: { approved: boolean; decidedAt: string } | null;
  withdrawnAt: string | null; canWithdraw: boolean;
};
export type CorrectionHistory = {
  original: Sheet; effective: Sheet; version: number; canRequest: boolean;
  workStart: string | null; workEnd: string | null; items: Entry[];
};
export type ReviewQueue = { canDecide: boolean; items: Proposal[]; next: string | null };
export type CorrectionInput = { baseVersion: number; end: string; reason: string; requestId: string };
export const reviewPath = (company: string) => '/time-tracking/companies/' + company + '/corrections';

export function correctionInput(history: CorrectionHistory, value: LocalPoint, text: string,
  previous?: CorrectionInput): CorrectionInput | string {
  if (!history.workStart || !history.workEnd || !history.canRequest) return 'Bitte den Stand neu laden.';
  const end = resolvePoint(value);
  if (typeof end === 'string') return end;
  const start = resolvePoint(berlinPoint(history.workStart));
  const current = resolvePoint(berlinPoint(history.workEnd));
  if (typeof start === 'string' || typeof current === 'string') return 'Bitte den Stand neu laden.';
  if (end.ticks <= start.ticks) return 'Das neue Ende muss nach dem Beginn des letzten Arbeitsabschnitts liegen.';
  if (end.ticks === current.ticks) return 'Bitte ein geändertes Arbeitsende angeben.';
  const reason = text.trim();
  if (!reason || reason.length > 240 || /\p{Cc}/u.test(text)) return 'Bitte eine kurze Begründung eingeben.';
  if (previous && previous.baseVersion === history.version && previous.end === end.value &&
    previous.reason === reason) return previous;
  return { baseVersion: history.version, end: end.value, reason, requestId: crypto.randomUUID() };
}
