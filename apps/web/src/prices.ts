export type PriceSetup = {
  variantId: string;
  unit: string | null;
  currency: string | null;
  packs: { code: string; factor: string }[];
  suppliers: { supplier: string; number: string }[];
  rights: { editUnits: boolean; readSale: boolean; editSale: boolean; readPurchase: boolean;
    editPurchase: boolean; importPurchase: boolean };
};
export type PriceKind = 'purchase' | 'sale';
export type PriceView = {
  id: string; variantId: string; kind: PriceKind; supplier: string | null; revision: number; validFrom: string;
  currency: string; unit: string; pack: string; factor: string; quantity: number; baseQuantity: string;
  amount: string; discount: string; netAmount: string; unitNet: string; rule: string; reason: string;
  importId: string | null; occurredAt: string;
};
export type PricePage = { items: PriceView[]; beforeRevision: number | null };
export type PriceComparison = { on: string; items: PriceView[] };
export type PriceSeries = { kind: PriceKind; supplier?: string; page: PricePage };
export const decimal = (input: string) => input.trim().replace(',', '.');
export const display = (amount: string) => amount.replace('.', ',');

export function unitPrice(value: string) {
  const [whole, fraction = ''] = value.split('.');
  return whole + ',' + fraction.padEnd(2, '0');
}

// Quote totals come from the API with two decimal places. Keep exact cents even above Number.MAX_SAFE_INTEGER.
export function netChange(before: string, after: string) {
  const delta = BigInt(after.replace('.', '')) - BigInt(before.replace('.', ''));
  const digits = (delta < 0n ? -delta : delta).toString().padStart(3, '0');
  return (delta < 0n ? '−' : delta > 0n ? '+' : '') + digits.slice(0, -2) + ',' + digits.slice(-2);
}

export function readQuotes(text: string, currency: string, validFrom: string) {
  const lines = text.trim().split(/\r?\n/);
  if (!text.trim() || lines.length > 50) throw 400;
  return lines.map(line => {
    const parts = line.split(/[|\t]/).map(s => s.trim());
    if (parts.length !== 6 || parts.some(s => !s)) throw 400;
    const [number, variantCode, pack, quantity, amount, discount] = parts;
    if (!/^[1-9][0-9]{0,6}$/.test(quantity) || Number(quantity) > 1000000) throw 400;
    return { number, variantCode, terms: { currency, validFrom, pack, quantity: Number(quantity),
      amount: decimal(amount), discount: decimal(discount) } };
  });
}
