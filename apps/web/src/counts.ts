import type { Page } from './catalog';
import type { Labels } from './material';
import { decimalText } from './stock';
import type { ArticleStock } from './warehouses';

export type CodeKind = 'barcode' | 'qr';
export type Scan = { placeId: string; kind: CodeKind; code: string };
type Article = Labels & { accountId: string; placeId: string; article: ArticleStock['article']; unit: string };
export type CountLabel = Article & {
  labelId: string; sequence: number; tracking: number; needsSerial: boolean; needsBatch: boolean;
};
export const countActions = { count: 'Gezählt', recount: 'Nachgezählt', approve: 'Gebucht', reject: 'Verworfen' };
type CountEvent = {
  revision: number; sequence: number; expected: string; counted: string; difference: string;
  action: keyof typeof countActions; reason: string; posting: number | null; actor: string; recordedAt: string;
};
export type CountRow = Article & { id: string; latest: CountEvent; closed: boolean };
export type CountPage = Page<CountRow> & { record: boolean; approve: boolean };
export type CountFile = {
  row: CountRow; currentSequence: number; stale: boolean; canRecount: boolean; canReview: boolean;
  participated: boolean; history: CountEvent[]; earlier: number | null;
};
export type CountAction = Exclude<keyof typeof countActions, 'count'>;

export function countStatus(row: CountRow) {
  if (!row.closed) return 'Offen';
  return row.latest.difference === '0' ? 'Stimmt überein' : countActions[row.latest.action];
}

export function difference(value: string) {
  return (value.startsWith('-') || value === '0' ? '' : '+') + decimalText(value);
}

export function previousCounts(current: CountFile, older: CountFile) {
  if (current.row.id !== older.row.id || current.row.latest.revision !== older.row.latest.revision ||
    current.currentSequence !== older.currentSequence || current.stale !== older.stale) throw 409;
  return { ...older, history: [...current.history, ...older.history] };
}

export function moreCounts(current: CountPage, more: CountPage) {
  const known = new Set(current.items.map(row => row.id));
  return { ...more, items: [...current.items, ...more.items.filter(row => !known.has(row.id))] };
}
