import { preview, type FileState, type Terms } from './billing';

export const stageNames = {
  advance: 'Anzahlungsrechnung', instalment: 'Abschlagsrechnung', partial: 'Teilrechnung', final: 'Schlussrechnung',
};
export type Stage = keyof typeof stageNames;
export type Mode = Stage | 'standard';
export type PriorItem = {
  id: string; kind: Stage; number: string; issuedOn: string; serviceDate: string; cumulativeNet: string;
  totals: Terms['totals']; paidNet: string; paidTax: string; paidGross: string; openGross: string; superseded: boolean;
};
export type Payment = {
  id: string; invoiceId: string; reference: string; paidOn: string; amount: string; actorId: string; occurredAt: string;
};
export type Account = {
  digest: string | null; items: PriorItem[]; payments: Payment[]; paidGross: string; openGross: string;
  closedNet: string; creditGross: string; separateOpenGross: string;
};
export type Settlement = {
  kind: Stage; description: string; cumulativeNet: string; closedNet: string; creditNet: string; creditTax: string;
  creditGross: string; paidGross: string; separateOpenGross: string; openGross: string;
  previous: PriorItem[]; balanceDigest: string | null;
};

const cents = (amount: string) => BigInt(amount.replace('.', ''));
const eurString = (value: bigint) => value / 100n + '.' + String(value % 100n).padStart(2, '0');

export function normalizedAmount(raw: string) {
  const match = /^(\d{1,17})(?:[,.](\d{1,2}))?$/.exec(raw.trim());
  if (!match) return null;
  const value = BigInt(match[1] + (match[2] ?? '').padEnd(2, '0'));
  return value > 0n ? eurString(value) : null;
}

export function previewStage(kind: Stage, order: string, value: string, rate: number, account?: Account | null) {
  const net = kind === 'final' ? order : normalizedAmount(value);
  if (!net) return { error: 'Netto in Euro mit höchstens zwei Nachkommastellen eingeben.' };
  const last = account?.items.at(-1);
  const closed = account?.closedNet ?? '0.00';
  const credit = account?.creditGross ?? '0.00';
  const delta = cents(net) - cents(closed);
  if (delta <= 0n || cents(net) > cents(order) || (kind === 'partial' && cents(net) === cents(order)))
    return { error: 'Der Stand muss über den getrennt abgerechneten Leistungen liegen. Für den Abschluss des ganzen Auftrags die Schlussrechnung wählen.' };
  if (last && last.kind !== 'advance' && (cents(net) < cents(last.cumulativeNet) ||
      (kind === 'instalment' && cents(net) === cents(last.cumulativeNet))))
    return { error: 'Der neue Stand darf nicht sinken. Ein weiterer Abschlag erfordert eine zusätzliche Leistung.' };
  if (last && last.kind !== 'partial' && last.totals.rate !== String(rate / 100))
    return { error: 'Der Steuersatz im offenen Abschnitt hat sich geändert. Bitte die Regel prüfen.' };
  const totals = preview(eurString(delta), rate);
  const payable = cents(totals.gross) - cents(credit);
  if (payable < 0n) return { error: 'Für diesen Stand wurde bereits mehr bezahlt. Bitte den Betrag prüfen.' };
  return { net, closed, credit, totals: { ...totals, payable: eurString(payable) } };
}

export const hasStaleBalance = (data: FileState) =>
  data.status !== 'issued' && Boolean(data.terms.settlement && data.terms.settlement.balanceDigest !== data.balance?.digest);
