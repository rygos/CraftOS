import { preview, type Order, type Rule, type Terms } from './billing';
import { field } from './sales';

export const taxModes = {
  regular: 'Steuersatz je Position',
  exempt: 'Steuerbefreiung',
  small: 'Kleinunternehmer · § 19 UStG',
  construction: 'Bauleistung · § 13b UStG',
  cleaning: 'Gebäudereinigung · § 13b UStG',
};
export type TaxMode = keyof typeof taxModes;
export const costLabels = { other: 'Nicht zugeordnet', labor: 'Arbeitskosten', material: 'Material' };
export type Cost = keyof typeof costLabels;
export type TaxWindow = {
  regime: 'regular' | 'small'; through: string; source: string; requireOrderReference: boolean;
  replacesRevision: number | null;
};
type Proof = { vatId: string; certificate: string; from: string; through: string; recipientChecked: boolean };
export type Classification = { position: number; basisPoints: number; cost: Cost };
export type Choice = { mode: TaxMode; lines: Classification[] };
export type TaxDraft = Choice & {
  reason: string; confirmed: boolean; exemption: string | null; reverse: Proof | null;
};
export type Split = {
  selection: Choice;
  groups: { category: 'S' | 'AE' | 'E'; rate: string; net: string; tax: string; legalText: string | null }[];
  labor: { net: string; tax: string; gross: string; positions: number[] } | null;
};
export type Assessment = Split & { selection: TaxDraft; checkedAt: string; checkedBy: string };

export const reverse = (mode: TaxMode) => mode === 'construction' || mode === 'cleaning';
export const zero = (mode: TaxMode) => mode !== 'regular';
export const rateLabel = (rule: Rule) =>
  rule.policy?.regime === 'small' ? taxModes.small : rule.taxBasisPoints / 100 + ' % Umsatzsteuer';

export function choiceFor(mode: TaxMode, rule: Pick<Rule, 'taxBasisPoints'>, count: number): Choice {
  return { mode, lines: Array.from({ length: count }, (_, i) => ({
    position: i + 1, cost: 'other', basisPoints: zero(mode) ? 0 : rule.taxBasisPoints,
  })) };
}

export function selection(form: FormData, choice: Choice | null): TaxDraft | null {
  if (!choice) return null;
  return { ...choice, confirmed: form.has('taxConfirmed'), reason: field(form, 'taxReason'),
    exemption: choice.mode === 'exempt' ? field(form, 'exemption') : null,
    reverse: !reverse(choice.mode) ? null : {
      vatId: field(form, 'buyerVatId'), certificate: field(form, 'certificate'),
      from: field(form, 'proofFrom'), through: field(form, 'proofThrough'), recipientChecked: form.has('recipientChecked'),
    } };
}

const cents = (value: string) => BigInt(value.replace('.', ''));
const amount = (n: bigint) => n / 100n + '.' + String(n % 100n).padStart(2, '0');

// The preview uses the same grouping as the issued invoice. Rounding each row would change the total.
export function previewTax(order: Order, choice: Choice): { totals: Terms['totals']; split: Split } {
  const sums = new Map<number, { net: bigint; labor: bigint }>();
  const positions: number[] = [];
  for (const { position, cost, basisPoints } of choice.lines) {
    const group = sums.get(basisPoints) ?? { net: 0n, labor: 0n };
    const net = cents(order.lines[position - 1].net);
    group.net += net;
    if (cost === 'labor') { group.labor += net; positions.push(position); }
    sums.set(basisPoints, group);
  }
  let laborNet = 0n, laborTax = 0n, tax = 0n;
  const groups: Split['groups'] = [...sums].sort(([a], [b]) => a - b).map(([bp, values]) => {
    const row = preview(amount(values.net), bp);
    tax += cents(row.tax);
    laborNet += values.labor;
    laborTax += cents(preview(amount(values.labor), bp).tax);
    return { category: choice.mode === 'regular' ? 'S' : reverse(choice.mode) ? 'AE' : 'E',
      net: row.net, rate: row.rate, tax: row.tax, legalText: null };
  });
  const gross = amount(cents(order.net) + tax);
  return {
    split: { selection: choice, groups, labor: positions.length ? {
      positions, net: amount(laborNet), tax: amount(laborTax), gross: amount(laborNet + laborTax),
    } : null },
    totals: { net: order.net, gross, payable: gross, tax: amount(tax), rate: groups.length === 1 ? groups[0].rate : 'mixed' },
  };
}

export function nextTotals(terms: Terms, rule: Rule, date: string) {
  const draft = terms.tax?.selection;
  if ((draft && !rule.policy) || (rule.policy?.regime === 'small') !== (draft?.mode === 'small') ||
    (rule.policy?.requireOrderReference && terms.route.kind !== 'b2c' && !terms.orderReference) ||
    (draft?.reverse && (date < draft.reverse.from || date > draft.reverse.through ||
      rule.seller.vatId === draft.reverse.vatId))) return null;
  return draft ? previewTax(terms.order, draft).totals : preview(terms.order.net, rule.taxBasisPoints);
}
