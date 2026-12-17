import { preview, type Order, type Terms } from './billing';
import { previewTax, type Split } from './invoiceTax';
import { normalizedAmount } from './progressBilling';

export const correctionNames = { standard: 'Rechnung', cancellation: 'Storno', replacement: 'Korrekturrechnung' };
type Reference = { id: string; number: string; issuedOn: string; digest: string };
export type Correction = {
  kind: 'cancellation' | 'replacement'; preparedRevision: number; source: Reference; cancellation: Reference | null; lines: Order['lines'];
};
export type CorrectionAccount = {
  net: string; tax: string; gross: string; activeId: string | null;
  entries: { invoiceId: string; number: string; issuedOn: string; kind: keyof typeof correctionNames;
    sourceNumber: string | null; net: string; tax: string; gross: string; runningGross: string }[];
};

export const signed = (terms: Terms, amount: string) =>
  terms.correction?.kind === 'cancellation' && amount !== '0.00' ? '-' + amount : amount;

export function documentAmounts(terms: Terms) {
  const change = terms.correction;
  if (!change) return { order: terms.order, totals: terms.totals, split: terms.tax };
  const display = (amount: string) => signed(terms, amount);
  const values = (amounts: { net: string; tax: string; gross: string }) =>
    ({ net: display(amounts.net), tax: display(amounts.tax), gross: display(amounts.gross) });
  const lines = change.lines.map(line => ({ ...line, net: display(line.net) }));
  const totals = { ...terms.totals, ...values(terms.totals), payable: display(terms.totals.payable) };
  const tax = terms.tax;
  const split: Split | undefined = tax && {
    selection: tax.selection,
    groups: tax.groups.map(group => ({ ...group, net: display(group.net), tax: display(group.tax) })),
    labor: tax.labor && { ...tax.labor, ...values(tax.labor) },
  };
  return { order: { ...terms.order, net: totals.net, lines }, totals, split };
}

export function previewCorrection(terms: Terms, raw: string[]) {
  const original = terms.correction?.lines ?? terms.order.lines;
  if (original.length !== raw.length || !raw.length) return null;
  const netAmounts: string[] = [];
  let sum = 0n;
  for (const input of raw) {
    const net = normalizedAmount(input);
    if (!net) return null;
    netAmounts.push(net);
    sum += BigInt(net.replace('.', ''));
  }
  if (sum > 999999999999999900n) return null;
  const net = sum / 100n + '.' + String(sum % 100n).padStart(2, '0');
  const lines = original.map((line, i) => ({ ...line, net: netAmounts[i] }));
  const totals = terms.tax ? previewTax({ ...terms.order, lines, net }, terms.tax.selection).totals :
    preview(net, terms.rule.taxBasisPoints);
  return { netAmounts, totals, changed: original.some((row, i) => normalizedAmount(row.net) !== netAmounts[i]) };
}
