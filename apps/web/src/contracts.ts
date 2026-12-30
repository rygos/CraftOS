import type { ProjectControls } from './projects';
import { decimal } from './prices';

export type Position = { name: string; quantity: string; unit: string; net: string };
export type Work = { lines: Position[]; currency: string; net: string; delivery: string };
export type ContractVersion = {
  id: string; number: number; previousId: string | null; reference: string; work: Work;
  occurredAt: string; actorId: string; changeId: string | null;
};
export type Sheet = {
  id: string; number: number; orderNumber: string; orderTitle: string; company: string; title: string; reason: string;
  baseNumber: number; previous: Work; proposed: Work; difference: string; days: number;
};
export type Answer = {
  changeId: string; digest: string; accepted: boolean; name: string; comment: string | null; answeredAt: string;
};
export const changeStates = {
  draft: 'Entwurf', pending: 'Antwort ausstehend', accepted: 'Angenommen', rejected: 'Abgelehnt', withdrawn: 'Zurückgezogen'
};
export type Notice = {
  sheet: Sheet; digest: string; sentAt: string | null; status: keyof typeof changeStates;
  answer: Answer | null; withdrawnAt: string | null;
};
export type ChangeRecord = Notice & {
  baseId: string; preparedBy: string; preparedAt: string; grantId: string | null; recipientId: string | null;
  sentBy: string | null; withdrawnBy: string | null; withdrawReason: string | null;
};
type Note = { actorId: string; recordedAt: string; reference: string };
type Period = { id: string; amount: string; from: string; until: string };
export type Retention = Period & {
  agreement: Note; guaranteeId: string | null; release: Note | null; payout: Note | null; paidOn: string | null;
};
export type Guarantee = Period & {
  recordedBy: string; recordedAt: string; holdId: string | null; returned: Note | null;
};
export type Deed = Omit<Guarantee, 'id' | 'holdId' | 'returned'> & {
  guaranteeId: string; certificate: string; issuer: string; custody: string; wording: string; currency: string; digest: string;
};
export type Balance = {
  today: string; net: string; retained: string; collected: string; payable: string; releasedUnpaid: string;
  retentions: Retention[]; guarantees: Guarantee[]; payments: { amount: string; on: string; receipt: Note }[];
};
export type ContractFile = {
  order: { id: string; title: string; number: string; customerId: string; companyId: string; fromQuote?: boolean }; revision: number;
  rights: { edit: boolean; send: boolean; securities: boolean; manage: boolean; deeds: boolean; release: boolean; pay: boolean };
  versions: ContractVersion[]; changes: ChangeRecord[]; balance: Balance | null;
};
export type AgreementControls = ProjectControls & {
  data: ContractFile; path: string; archived: boolean;
  save: (action: object, message: string, done?: () => void) => void;
};

export function money(value: string, currency: string) {
  const [whole, fraction] = value.split('.');
  return whole.replace(/\B(?=(\d{3})+(?!\d))/g, '.') + ',' + fraction + ' ' + currency;
}

export function lineTotal(values: string[]) {
  if (!values.length) return null;
  let cents = 0n;
  for (const raw of values) {
    const value = decimal(raw);
    if (!/^[0-9]{1,15}([.][0-9]{1,2})?$/.test(value)) return null;
    const [whole, fraction = ''] = value.split('.');
    const line = BigInt(whole + fraction.padEnd(2, '0'));
    if (line === 0n) return null;
    cents += line;
  }
  if (cents > 99999999999999900n) return null;
  const digits = cents.toString().padStart(3, '0');
  return digits.slice(0, -2) + '.' + digits.slice(-2);
}

export function covers(item: Guarantee, hold: Retention, today: string) {
  return !item.returned && !item.holdId && item.from <= today && item.until >= today && item.until >= hold.until &&
    BigInt(item.amount.replace('.', '')) >= BigInt(hold.amount.replace('.', ''));
}

export function shift(days: number) {
  if (days === 0) return 'Termin unverändert';
  const unit = Math.abs(days) === 1 ? ' Tag' : ' Tage';
  return Math.abs(days) + unit + (days > 0 ? ' später' : ' früher');
}

// Match equal lines first. A repeated service must not hide a second, changed or omitted occurrence.
export function compareLines(previous: Position[], proposed: Position[]) {
  const before = previous.map(() => 'Entfällt');
  const after = proposed.map(() => 'Neu');
  for (const exact of [true, false]) {
    proposed.forEach((next, i) => {
      if (after[i] !== 'Neu') return;
      const j = previous.findIndex((prior, index) => before[index] === 'Entfällt' &&
        prior.name === next.name && prior.unit === next.unit &&
        (!exact || prior.net === next.net && prior.quantity === next.quantity));
      if (j === -1) return;
      before[j] = after[i] = exact ? '' : 'Geändert';
    });
  }
  return { before, after };
}
